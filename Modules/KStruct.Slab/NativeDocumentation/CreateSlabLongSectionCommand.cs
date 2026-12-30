using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Section;
using KL.SlabRebar.Core.Units;
using KL.SlabRebar.UI.Themes;
using ComboBox = System.Windows.Controls.ComboBox;
using Grid = Autodesk.Revit.DB.Grid;
using TextBox = System.Windows.Controls.TextBox;
using Transform = Autodesk.Revit.DB.Transform;
using WpfGrid = System.Windows.Controls.Grid;

namespace SDK_HD.KStruct.NativeDocumentation
{
    public sealed class SlabLongSectionExecutionOptions
    {
        public List<ElementId> TargetFloorIds { get; set; } = new List<ElementId>();
        public ElementId DetailViewFamilyTypeId { get; set; } = ElementId.InvalidElementId;
        public ElementId ViewTemplateId { get; set; } = ElementId.InvalidElementId;
        public int ViewScale { get; set; } = 50;
        public string DesiredViewName { get; set; } = "MẶT CẮT THÉP SÀN";
        public bool FlipDirection { get; set; }
        public double PerpendicularOffsetMm { get; set; }
        public double CutDepthMm { get; set; } = 300.0;

        public bool CreateGridDimensions { get; set; } = true;
        public bool GridDimensionsBothTopAndBottom { get; set; } = true;
        public bool CreateStepDimensions { get; set; } = true;
        public ElementId LinearDimensionTypeId { get; set; } = ElementId.InvalidElementId;

        public bool CreateSpotElevations { get; set; } = true;
        public ElementId SpotElevationTypeId { get; set; } = ElementId.InvalidElementId;

        public bool CreateRebarTags { get; set; } = true;
        public ElementId LeftRebarTagTypeId { get; set; } = ElementId.InvalidElementId;
        public ElementId RightRebarTagTypeId { get; set; } = ElementId.InvalidElementId;

        public bool OpenViewWhenDone { get; set; } = true;
    }

    public sealed class SlabLongSectionExecutionResult
    {
        public ViewSection CreatedView { get; set; }
        public int GridDimensionCount { get; set; }
        public int StepDimensionCount { get; set; }
        public int SpotElevationCount { get; set; }
        public int RebarTagCount { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();
    }

    /// <summary>
    /// Creates a longitudinal slab section using ViewFamily.Detail (ViewSection.CreateDetail),
    /// applies the selected View Template, creates 2-tier span + overall Grid dimensions,
    /// dimensions every slab elevation/thickness step change ("Dim giật cấp sàn"),
    /// places top-surface Spot Elevations, and tags slab reinforcement using the exact
    /// longitudinal beam 90-degree L-leader tagging rule.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class CreateSlabLongSectionCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (commandData?.Application?.ActiveUIDocument == null)
            {
                message = "Không có tài liệu Revit đang mở.";
                return Result.Failed;
            }

            UIDocument uiDoc = commandData.Application.ActiveUIDocument;
            Document doc = uiDoc.Document;

            try
            {
                var rawFloors = new FilteredElementCollector(doc)
                    .OfClass(typeof(Floor))
                    .WhereElementIsNotElementType()
                    .Cast<Floor>()
                    .ToList();
                var allFloors = SlabLongSectionBuilder.FilterStructuralOrRebarFloors(doc, rawFloors);

                if (allFloors.Count == 0)
                {
                    TaskDialog.Show("KStruct - Mặt cắt sàn theo cạnh dài", "Mô hình hiện chưa có cấu kiện Sàn (Floor) nào.");
                    return Result.Cancelled;
                }

                var detailTypes = SlabLongSectionBuilder.GetDetailViewTypes(doc);
                if (detailTypes.Count == 0)
                {
                    TaskDialog.Show("KStruct - Mặt cắt sàn theo cạnh dài", "Dự án không có ViewFamilyType thuộc nhóm Detail (ViewFamily.Detail).");
                    return Result.Failed;
                }

                var preselectedFloorIds = uiDoc.Selection.GetElementIds()
                    .Select(id => doc.GetElement(id) as Floor)
                    .Where(f => f != null)
                    .Select(f => f.Id)
                    .ToList();

                SlabLongSectionExecutionOptions chosenOptions = null;
                while (true)
                {
                    var dialog = new SlabLongSectionWindow(doc, allFloors, preselectedFloorIds, detailTypes);
                    bool? ok = dialog.ShowDialog();
                    if (ok == true && dialog.RequestPickFloorsInModel)
                    {
                        try
                        {
                            var pickedRefs = uiDoc.Selection.PickObjects(
                                ObjectType.Element,
                                new FloorSelectionFilter(),
                                "Chọn một hoặc nhiều Sàn (Floor) để tạo mặt cắt theo cạnh dài, sau đó bấm Finish trên thanh Options Bar");
                            if (pickedRefs != null && pickedRefs.Count > 0)
                            {
                                preselectedFloorIds = pickedRefs.Select(r => r.ElementId).Distinct().ToList();
                            }
                        }
                        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                        {
                            // Return to dialog with previous selection intact.
                        }
                        continue;
                    }

                    if (ok != true || dialog.ConfirmedOptions == null)
                        return Result.Cancelled;

                    chosenOptions = dialog.ConfirmedOptions;
                    break;
                }

                SlabLongSectionExecutionResult execResult;
                using (var tx = new Transaction(doc, "KStruct - Tạo mặt cắt sàn theo cạnh dài"))
                {
                    tx.Start();
                    execResult = SlabLongSectionBuilder.CreateSectionAndAnnotate(doc, chosenOptions);
                    tx.Commit();
                }

                if (execResult.CreatedView != null && chosenOptions.OpenViewWhenDone)
                {
                    try { uiDoc.ActiveView = execResult.CreatedView; } catch { }
                }

                string summary =
                    $"Đã tạo mặt cắt Detail: {execResult.CreatedView?.Name}\n" +
                    $"• Dim trục 2 lớp: +{execResult.GridDimensionCount}\n" +
                    $"• Dim giật cấp & chiều dày sàn: +{execResult.StepDimensionCount}\n" +
                    $"• Cao độ sàn (Spot Elevation): +{execResult.SpotElevationCount}\n" +
                    $"• Tag thép (L-leader 90°): +{execResult.RebarTagCount}";
                if (execResult.Warnings.Count > 0)
                {
                    summary += "\n\nLưu ý:\n- " + string.Join("\n- ", execResult.Warnings.Take(8));
                }

                TaskDialog.Show("KStruct - Mặt cắt sàn theo cạnh dài", summary);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("KStruct - Lỗi tạo mặt cắt sàn", ex.ToString());
                return Result.Failed;
            }
        }

        private sealed class FloorSelectionFilter : ISelectionFilter
        {
            public bool AllowElement(Element elem) => elem is Floor;
            public bool AllowReference(Reference reference, XYZ position) => false;
        }
    }

    public static class SlabLongSectionBuilder
    {
        public static List<Floor> FilterStructuralOrRebarFloors(Document doc, IReadOnlyList<Floor> floors)
        {
            if (floors == null || floors.Count == 0) return new List<Floor>();
            var rebarHostIds = new HashSet<long>(
                new FilteredElementCollector(doc)
                    .OfClass(typeof(Rebar))
                    .WhereElementIsNotElementType()
                    .Cast<Rebar>()
                    .Select(r => r.GetHostId().Value));

            var structural = floors.Where(f =>
            {
                if (f == null) return false;
                if (rebarHostIds.Contains(f.Id.Value)) return true;
                Parameter p = f.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
                return p != null && p.AsInteger() == 1;
            }).ToList();

            return structural.Count > 0 ? structural : floors.Where(f => f != null).ToList();
        }

        public static List<Floor> CollectFloorsForLevelIncludingAdjacentSteps(
            Document doc,
            IReadOnlyList<Floor> structuralFloors,
            Level targetLevel)
        {
            if (structuralFloors == null || targetLevel == null) return new List<Floor>();
            var onLevel = structuralFloors.Where(f => f.LevelId == targetLevel.Id).ToList();
            if (onLevel.Count == 0) return onLevel;

            // Include stepped structural slabs on intermediate sub-levels (within +-900 mm vertically, e.g. garage/porch drop slabs)
            // that physically adjoin the selected level's slabs in plan!
            double minZ = double.MaxValue, maxZ = double.MinValue;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var f in onLevel)
            {
                var bb = f.get_BoundingBox(null);
                if (bb == null) continue;
                minZ = Math.Min(minZ, bb.Min.Z); maxZ = Math.Max(maxZ, bb.Max.Z);
                minX = Math.Min(minX, bb.Min.X); minY = Math.Min(minY, bb.Min.Y);
                maxX = Math.Max(maxX, bb.Max.X); maxY = Math.Max(maxY, bb.Max.Y);
            }
            if (minZ >= maxZ) return onLevel;

            double zTol = UnitConverter.MmToFeet(900.0);
            double xyPad = UnitConverter.MmToFeet(500.0);
            var result = new List<Floor>(onLevel);
            var seen = new HashSet<long>(onLevel.Select(f => f.Id.Value));

            foreach (var other in structuralFloors)
            {
                if (other == null || seen.Contains(other.Id.Value)) continue;
                var bb = other.get_BoundingBox(null);
                if (bb == null) continue;
                if (bb.Max.Z < minZ - zTol || bb.Min.Z > maxZ + zTol) continue;
                if (bb.Max.X < minX - xyPad || bb.Min.X > maxX + xyPad ||
                    bb.Max.Y < minY - xyPad || bb.Min.Y > maxY + xyPad)
                    continue;
                result.Add(other);
                seen.Add(other.Id.Value);
            }
            return result;
        }

        public static List<ViewFamilyType> GetDetailViewTypes(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .Where(t => t.ViewFamily == ViewFamily.Detail)
                .OrderByDescending(t => ScoreSlabSectionName(t.Name))
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static List<View> GetDetailAndSectionTemplates(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.IsTemplate && (v.ViewType == ViewType.Detail || v.ViewType == ViewType.Section))
                .OrderByDescending(v => v.ViewType == ViewType.Detail ? 1 : 0)
                .ThenByDescending(v => ScoreSlabSectionName(v.Name))
                .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static List<DimensionType> GetLinearDimensionTypes(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(DimensionType))
                .Cast<DimensionType>()
                .Where(t => t.StyleType == DimensionStyleType.Linear && !string.IsNullOrWhiteSpace(t.Name))
                .OrderByDescending(t => t.Name.IndexOf("BS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        t.Name.IndexOf("IR", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0)
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static List<SpotDimensionType> GetSpotElevationTypes(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(SpotDimensionType))
                .Cast<SpotDimensionType>()
                .Where(t => t.StyleType == DimensionStyleType.SpotElevation && !string.IsNullOrWhiteSpace(t.Name))
                .OrderByDescending(t => t.Name.IndexOf("mặt đứng", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        t.Name.IndexOf("mat dung", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        t.Name.IndexOf("section", StringComparison.OrdinalIgnoreCase) >= 0 ? 2 :
                                       (t.Name.IndexOf("BS", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0))
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static List<FamilySymbol> GetRebarTagSymbols(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .OrderByDescending(s => (s.FamilyName + " " + s.Name).IndexOf("SL&DK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        (s.FamilyName + " " + s.Name).IndexOf("RT", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0)
                .ThenBy(s => s.FamilyName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static SlabLongSectionMasterPlan BuildPreviewPlanFromModel(
            Document doc,
            IReadOnlyList<Floor> floors,
            SlabLongSectionPlanOptions planOptions)
        {
            if (doc == null || floors == null || floors.Count == 0)
                return null;

            var floorInputs = floors.Select(f => ReadFloorInput(doc, f)).Where(x => x != null).ToList();
            if (floorInputs.Count == 0)
                return null;

            var gridInputs = ReadGridInputs(doc);
            var axis = SlabLongSectionPlanner.ComputeLongAxis(
                floorInputs,
                gridInputs,
                planOptions.FlipDirection,
                planOptions.PerpendicularOffsetMm,
                planOptions.CutDepthMm);

            var supports = ReadIntersectingSupports(doc, floors, axis);
            var rebarCandidates = ReadPreviewRebarsForFloors(doc, floors, axis);
            return SlabLongSectionPlanner.BuildMasterPlan(floorInputs, gridInputs, supports, rebarCandidates, planOptions);
        }

        public static SlabLongSectionExecutionResult CreateSectionAndAnnotate(
            Document doc,
            SlabLongSectionExecutionOptions options)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (options == null) throw new ArgumentNullException(nameof(options));

            var res = new SlabLongSectionExecutionResult();
            var floors = options.TargetFloorIds
                .Select(id => doc.GetElement(id) as Floor)
                .Where(f => f != null)
                .ToList();
            if (floors.Count == 0)
                throw new InvalidOperationException("Không có cấu kiện Sàn hợp lệ để tạo mặt cắt.");

            var detailVft = doc.GetElement(options.DetailViewFamilyTypeId) as ViewFamilyType
                ?? GetDetailViewTypes(doc).FirstOrDefault();
            if (detailVft == null || detailVft.ViewFamily != ViewFamily.Detail)
                throw new InvalidOperationException("Không tìm thấy ViewFamilyType nhóm Detail hợp lệ.");

            var planOpts = new SlabLongSectionPlanOptions
            {
                ViewScale = Math.Max(1, options.ViewScale),
                FlipDirection = options.FlipDirection,
                PerpendicularOffsetMm = options.PerpendicularOffsetMm,
                CutDepthMm = Math.Max(100.0, options.CutDepthMm),
                CreateGridDimensions = options.CreateGridDimensions,
                GridDimensionsBothTopAndBottom = options.GridDimensionsBothTopAndBottom,
                CreateStepDimensions = options.CreateStepDimensions,
                CreateSpotElevations = options.CreateSpotElevations,
                CreateRebarTags = options.CreateRebarTags
            };

            var floorInputs = floors.Select(f => ReadFloorInput(doc, f)).Where(x => x != null).ToList();
            var gridInputs = ReadGridInputs(doc);
            var axis = SlabLongSectionPlanner.ComputeLongAxis(
                floorInputs, gridInputs, planOpts.FlipDirection, planOpts.PerpendicularOffsetMm, planOpts.CutDepthMm);
            var supports = ReadIntersectingSupports(doc, floors, axis);
            var initialRebars = ReadPreviewRebarsForFloors(doc, floors, axis);
            var plan = SlabLongSectionPlanner.BuildMasterPlan(floorInputs, gridInputs, supports, initialRebars, planOpts);

            // 1. Build orthonormal right-handed section BoundingBoxXYZ and create ViewFamily.Detail section!
            BoundingBoxXYZ sectionBox = BuildDetailSectionBox(plan);
            ViewSection view = ViewSection.CreateDetail(doc, detailVft.Id, sectionBox);
            if (view == null)
                throw new InvalidOperationException("Revit không tạo được ViewSection.CreateDetail.");

            view.Name = EnsureUniqueViewName(doc, options.DesiredViewName);

            if (options.ViewTemplateId != null && options.ViewTemplateId != ElementId.InvalidElementId)
            {
                var tpl = doc.GetElement(options.ViewTemplateId) as View;
                if (tpl != null && tpl.IsTemplate)
                {
                    if (view.IsValidViewTemplate(tpl.Id))
                        view.ViewTemplateId = tpl.Id;
                    else
                        res.Warnings.Add($"View Template '{tpl.Name}' không tương thích với view Detail '{view.Name}'.");
                }
            }

            try { view.Scale = Math.Max(1, options.ViewScale); } catch { }
            try { view.DetailLevel = ViewDetailLevel.Fine; } catch { }
            view.CropBoxActive = true;
            view.CropBoxVisible = false;
            try { view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE)?.Set(0); } catch { }

            doc.Regenerate();

            // Recompute master plan with actual view scale (in case template locked scale) and actual visible rebars in view!
            planOpts.ViewScale = Math.Max(1, view.Scale);
            var floorIdSet = new HashSet<long>(floors.Select(f => f.Id.Value));
            var visibleRebars = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Rebar))
                .Cast<Rebar>()
                .Where(r => floorIdSet.Contains(r.GetHostId().Value))
                .ToList();

            foreach (var rb in visibleRebars)
            {
                try { rb.SetUnobscuredInView(view, true); } catch { }
            }

            var liveRebarCandidates = ReadSectionRebarCandidatesFromView(doc, view, visibleRebars, plan.Axis);
            plan = SlabLongSectionPlanner.BuildMasterPlan(floorInputs, gridInputs, supports, liveRebarCandidates, planOpts);

            // Update crop bounds to match final plan cleanly
            UpdateSectionCropBounds(view, plan);
            doc.Regenerate();

            DimensionType linearDimType = options.LinearDimensionTypeId != null && options.LinearDimensionTypeId != ElementId.InvalidElementId
                ? doc.GetElement(options.LinearDimensionTypeId) as DimensionType
                : null;
            SpotDimensionType spotType = options.SpotElevationTypeId != null && options.SpotElevationTypeId != ElementId.InvalidElementId
                ? doc.GetElement(options.SpotElevationTypeId) as SpotDimensionType
                : GetSpotElevationTypes(doc).FirstOrDefault();

            // 2. Create 2-tier Grid dimensions & snap Grid 2D datum curves cleanly outside outer dimension tier.
            if (options.CreateGridDimensions)
            {
                res.GridDimensionCount = CreateSectionGridDimensions(doc, view, plan, linearDimType, res.Warnings);
                SnapSectionGridExtents(doc, view, plan);
            }

            // 3. Create vertical Step-change & Slab Thickness dimensions ("Dim giật cấp sàn thay đổi").
            if (options.CreateStepDimensions && plan.StepDims.Count > 0)
            {
                res.StepDimensionCount = CreateStepAndThicknessDimensions(doc, view, floors, plan, linearDimType, res.Warnings);
            }

            // 4. Place top-surface Spot Elevations ("Có cao độ") on each distinct slab top level.
            if (options.CreateSpotElevations && plan.SpotElevations.Count > 0)
            {
                res.SpotElevationCount = PlaceSectionSpotElevations(doc, view, floors, plan, spotType, res.Warnings);
            }

            // 5. Tag slab reinforcement following the longitudinal beam 90-degree L-leader rule.
            if (options.CreateRebarTags && plan.RebarTags.Count > 0 && visibleRebars.Count > 0)
            {
                var allTagSymbols = GetRebarTagSymbols(doc);
                FamilySymbol leftSym = options.LeftRebarTagTypeId != null && options.LeftRebarTagTypeId != ElementId.InvalidElementId
                    ? doc.GetElement(options.LeftRebarTagTypeId) as FamilySymbol
                    : null;
                FamilySymbol rightSym = options.RightRebarTagTypeId != null && options.RightRebarTagTypeId != ElementId.InvalidElementId
                    ? doc.GetElement(options.RightRebarTagTypeId) as FamilySymbol
                    : null;

                res.RebarTagCount = PlaceLongitudinalStyleSlabRebarTags(
                    doc, view, visibleRebars, plan, allTagSymbols, leftSym, rightSym, res.Warnings);
            }

            doc.Regenerate();
            res.CreatedView = view;
            return res;
        }

        private static BoundingBoxXYZ BuildDetailSectionBox(SlabLongSectionMasterPlan plan)
        {
            var axis = plan.Axis;
            XYZ right = new XYZ(axis.RightDirXY.X, axis.RightDirXY.Y, 0.0).Normalize();
            XYZ up = XYZ.BasisZ;
            XYZ viewDir = right.CrossProduct(up).Normalize();

            Transform tr = Transform.Identity;
            tr.Origin = new XYZ(
                UnitConverter.MmToFeet(axis.OriginXYMm.X),
                UnitConverter.MmToFeet(axis.OriginXYMm.Y),
                0.0);
            tr.BasisX = right;
            tr.BasisY = up;
            tr.BasisZ = viewDir;

            var box = new BoundingBoxXYZ
            {
                Transform = tr,
                Min = new XYZ(
                    UnitConverter.MmToFeet(plan.RecommendedCropMinUMm),
                    UnitConverter.MmToFeet(plan.RecommendedCropMinVMm),
                    -UnitConverter.MmToFeet(Math.Max(100.0, axis.CutDepthMm))),
                Max = new XYZ(
                    UnitConverter.MmToFeet(plan.RecommendedCropMaxUMm),
                    UnitConverter.MmToFeet(plan.RecommendedCropMaxVMm),
                    0.0)
            };
            return box;
        }

        private static void UpdateSectionCropBounds(ViewSection view, SlabLongSectionMasterPlan plan)
        {
            try
            {
                var cb = view.CropBox;
                Transform inv = cb.Transform.Inverse;
                XYZ wMin = AxisUVToWorld(plan.Axis, plan.RecommendedCropMinUMm, plan.RecommendedCropMinVMm, -Math.Max(100.0, plan.Axis.CutDepthMm));
                XYZ wMax = AxisUVToWorld(plan.Axis, plan.RecommendedCropMaxUMm, plan.RecommendedCropMaxVMm, 0.0);
                XYZ l0 = inv.OfPoint(wMin);
                XYZ l1 = inv.OfPoint(wMax);
                cb.Min = new XYZ(Math.Min(l0.X, l1.X), Math.Min(l0.Y, l1.Y), Math.Min(l0.Z, l1.Z));
                cb.Max = new XYZ(Math.Max(l0.X, l1.X), Math.Max(l0.Y, l1.Y), Math.Max(l0.Z, l1.Z));
                view.CropBox = cb;
            }
            catch { }
        }

        private static XYZ AxisUVToWorld(SlabLongSectionAxis axis, double uMm, double vMm, double depthAlongViewDirMm = 0.0)
        {
            Point2D xy = axis.ToWorldXY(uMm, depthAlongViewDirMm);
            return new XYZ(
                UnitConverter.MmToFeet(xy.X),
                UnitConverter.MmToFeet(xy.Y),
                UnitConverter.MmToFeet(vMm));
        }

        private static void WorldToAxisUVD(SlabLongSectionAxis axis, XYZ worldPt, out double uMm, out double vMm, out double depthMm)
        {
            var ptXY = new Point2D(UnitConverter.FeetToMm(worldPt.X), UnitConverter.FeetToMm(worldPt.Y));
            uMm = axis.ProjectU(ptXY);
            depthMm = axis.ProjectDepth(ptXY);
            vMm = UnitConverter.FeetToMm(worldPt.Z);
        }

        private static int CreateSectionGridDimensions(
            Document doc,
            ViewSection view,
            SlabLongSectionMasterPlan plan,
            DimensionType dimType,
            List<string> warnings)
        {
            if (plan.GridDimChains == null || plan.GridDimChains.Count == 0)
            {
                warnings.Add($"Không tìm thấy ≥2 trục lưới vuông góc với cạnh dài sàn trong '{view.Name}'; bỏ qua dim trục.");
                return 0;
            }

            var gridById = new FilteredElementCollector(doc)
                .OfClass(typeof(Grid))
                .Cast<Grid>()
                .ToDictionary(g => g.Id.Value.ToString(CultureInfo.InvariantCulture), g => g, StringComparer.Ordinal);

            int created = 0;
            foreach (var chain in plan.GridDimChains)
            {
                var arr = new ReferenceArray();
                foreach (string gid in chain.GridIds)
                {
                    if (gridById.TryGetValue(gid, out Grid g))
                        arr.Append(new Reference(g));
                }
                if (arr.Size < 2) continue;

                XYZ p0 = AxisUVToWorld(plan.Axis, chain.StartUMm, chain.LineVMm);
                XYZ p1 = AxisUVToWorld(plan.Axis, chain.EndUMm, chain.LineVMm);
                if (p0.DistanceTo(p1) <= doc.Application.ShortCurveTolerance)
                    continue;

                try
                {
                    Line dimLine = Line.CreateBound(p0, p1);
                    Dimension d = dimType != null
                        ? doc.Create.NewDimension(view, dimLine, arr, dimType)
                        : doc.Create.NewDimension(view, dimLine, arr);
                    if (d != null) created++;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Dim trục ({(chain.IsTop ? "Trên" : "Dưới")} lớp {chain.Tier}): {ex.Message}");
                }
            }
            return created;
        }

        private static void SnapSectionGridExtents(Document doc, ViewSection view, SlabLongSectionMasterPlan plan)
        {
            try
            {
                int scale = Math.Max(1, view.Scale);
                double bubbleExtFt = UnitConverter.MmToFeet(12.0 * scale);
                double plainExtFt = UnitConverter.MmToFeet(5.0 * scale);
                var cb = view.CropBox;
                Transform tr = cb.Transform;
                Transform inv = tr.Inverse;
                double minVFt = cb.Min.Y;
                double maxVFt = cb.Max.Y;

                foreach (Grid grid in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Grid)).Cast<Grid>())
                {
                    try
                    {
                        var curves = grid.GetCurvesInView(DatumExtentType.ViewSpecific, view);
                        if (curves == null || curves.Count == 0)
                            curves = grid.GetCurvesInView(DatumExtentType.Model, view);
                        if (curves == null || curves.Count == 0) continue;

                        Curve c = curves[0];
                        XYZ p0 = inv.OfPoint(c.GetEndPoint(0));
                        XYZ p1 = inv.OfPoint(c.GetEndPoint(1));
                        if (Math.Abs(p1.Y - p0.Y) < Math.Abs(p1.X - p0.X) * 2.0) continue;

                        bool b0 = false, b1 = false;
                        try { b0 = grid.IsBubbleVisibleInView(DatumEnds.End0, view); } catch { }
                        try { b1 = grid.IsBubbleVisibleInView(DatumEnds.End1, view); } catch { }

                        double ext0 = b0 ? bubbleExtFt : plainExtFt;
                        double ext1 = b1 ? bubbleExtFt : plainExtFt;
                        double xLoc = (p0.X + p1.X) * 0.5;
                        double zLoc = (p0.Z + p1.Z) * 0.5;
                        bool p0Bottom = p0.Y <= p1.Y;
                        double y0 = p0Bottom ? (minVFt - ext0) : (maxVFt + ext0);
                        double y1 = p0Bottom ? (maxVFt + ext1) : (minVFt - ext1);

                        grid.SetDatumExtentType(DatumEnds.End0, view, DatumExtentType.ViewSpecific);
                        grid.SetDatumExtentType(DatumEnds.End1, view, DatumExtentType.ViewSpecific);
                        grid.SetCurveInView(DatumExtentType.ViewSpecific, view,
                            Line.CreateBound(tr.OfPoint(new XYZ(xLoc, y0, zLoc)), tr.OfPoint(new XYZ(xLoc, y1, zLoc))));
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static int CreateStepAndThicknessDimensions(
            Document doc,
            ViewSection view,
            IReadOnlyList<Floor> floors,
            SlabLongSectionMasterPlan plan,
            DimensionType dimType,
            List<string> warnings)
        {
            var floorById = floors.ToDictionary(f => f.Id.Value.ToString(CultureInfo.InvariantCulture), f => f, StringComparer.Ordinal);

            // Extract horizontal planar face references for each floor and each intersecting beam support
            var floorFaces = new Dictionary<string, List<Tuple<double, Reference>>>(StringComparer.Ordinal);
            foreach (var kv in floorById)
            {
                floorFaces[kv.Key] = CollectHorizontalFaceReferences(doc, view, kv.Value);
            }

            var beamFaces = new List<Tuple<SlabSectionSupportInterval, List<Tuple<double, Reference>>>>();
            if (plan.Supports != null)
            {
                foreach (var sup in plan.Supports.Where(s => s.IsBeam))
                {
                    if (long.TryParse(sup.ElementId, NumberStyles.Integer, CultureInfo.InvariantCulture, out long bid))
                    {
                        Element beamEl = doc.GetElement(new ElementId(bid));
                        if (beamEl != null)
                            beamFaces.Add(Tuple.Create(sup, CollectHorizontalFaceReferences(doc, view, beamEl)));
                    }
                }
            }

            int created = 0;
            foreach (var sd in plan.StepDims)
            {
                var candidates = new List<Tuple<double, Reference>>();
                if (floorFaces.TryGetValue(sd.LeftFloorId, out var lf))
                    candidates.AddRange(lf);
                if (sd.IsStepTransition && !string.Equals(sd.RightFloorId, sd.LeftFloorId, StringComparison.Ordinal) &&
                    floorFaces.TryGetValue(sd.RightFloorId, out var rf))
                {
                    candidates.AddRange(rf);
                }

                // Include drop-beam soffit face at this transition if present
                foreach (var bf in beamFaces)
                {
                    if (bf.Item1.MinUMm <= sd.TransitionUMm + 350.0 && bf.Item1.MaxUMm >= sd.TransitionUMm - 350.0)
                    {
                        var soffit = bf.Item2.OrderBy(x => x.Item1).FirstOrDefault();
                        if (soffit != null) candidates.Add(soffit);
                    }
                }

                // Sort ascending by elevation (mm) and deduplicate coplanar faces within 2 mm
                var unique = new List<Tuple<double, Reference>>();
                foreach (var item in candidates.Where(c => c.Item2 != null).OrderBy(c => c.Item1))
                {
                    if (unique.Count == 0 || Math.Abs(item.Item1 - unique[unique.Count - 1].Item1) > 2.0)
                        unique.Add(item);
                }

                if (unique.Count < 2) continue;

                var arr = new ReferenceArray();
                foreach (var u in unique) arr.Append(u.Item2);

                double vLo = unique.First().Item1 - 60.0;
                double vHi = unique.Last().Item1 + 60.0;
                XYZ p0 = AxisUVToWorld(plan.Axis, sd.DimLineUMm, vLo);
                XYZ p1 = AxisUVToWorld(plan.Axis, sd.DimLineUMm, vHi);

                try
                {
                    Dimension dim = dimType != null
                        ? doc.Create.NewDimension(view, Line.CreateBound(p0, p1), arr, dimType)
                        : doc.Create.NewDimension(view, Line.CreateBound(p0, p1), arr);
                    if (dim != null) created++;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Dim {(sd.IsStepTransition ? "giật cấp sàn" : "chiều dày sàn")} tại U={sd.TransitionUMm:0}mm: {ex.Message}");
                }
            }

            return created;
        }

        private static List<Tuple<double, PlanarFace, Reference>> CollectHorizontalFaceReferencesWithFaces(
            Document doc, ViewSection view, Element elem)
        {
            var result = new List<Tuple<double, PlanarFace, Reference>>();
            if (elem == null) return result;

            void Scan(GeometryElement ge, Transform tr)
            {
                if (ge == null) return;
                foreach (GeometryObject obj in ge)
                {
                    if (obj is GeometryInstance gi)
                        Scan(gi.GetSymbolGeometry(), tr.Multiply(gi.Transform));
                    else if (obj is Solid sol && !sol.Faces.IsEmpty)
                    {
                        foreach (Face f in sol.Faces)
                        {
                            if (f is PlanarFace pf && pf.Reference != null)
                            {
                                XYZ n = tr.OfVector(pf.FaceNormal).Normalize();
                                if (Math.Abs(n.Z) > 0.95)
                                {
                                    XYZ pt = tr.OfPoint(pf.Origin);
                                    result.Add(Tuple.Create(UnitConverter.FeetToMm(pt.Z), pf, pf.Reference));
                                }
                            }
                        }
                    }
                }
            }

            try
            {
                Scan(elem.get_Geometry(new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view }), Transform.Identity);
                if (result.Count == 0)
                    Scan(elem.get_Geometry(new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine }), Transform.Identity);
            }
            catch { }
            return result;
        }

        private static bool TryFindInteriorFacePointInSection(
            SlabLongSectionAxis axis,
            PlanarFace topFace,
            double desiredUMm,
            SlabSectionSegmentDto seg,
            out XYZ validWorldOrigin)
        {
            validWorldOrigin = null;
            if (topFace == null || axis == null) return false;

            double faceZMm = UnitConverter.FeetToMm(topFace.Origin.Z);
            double cutDepthMm = Math.Max(100.0, axis.CutDepthMm);
            double minUMm = seg != null ? seg.MinUMm + 50.0 : desiredUMm - 1500.0;
            double maxUMm = seg != null ? seg.MaxUMm - 50.0 : desiredUMm + 1500.0;

            double[] depthFracs = { 0.0, -0.10, -0.25, -0.45, -0.70, -0.90 };
            foreach (double df in depthFracs)
            {
                double depthMm = df * cutDepthMm;
                XYZ directWorld = AxisUVToWorld(axis, desiredUMm, faceZMm, depthMm);
                IntersectionResult p0 = topFace.Project(directWorld);
                if (p0?.XYZPoint != null && topFace.IsInside(p0.UVPoint))
                {
                    validWorldOrigin = p0.XYZPoint;
                    return true;
                }

                if (maxUMm > minUMm)
                {
                    for (int step = 1; step <= 11; step++)
                    {
                        double candUMm = minUMm + (maxUMm - minUMm) * (step / 12.0);
                        XYZ candWorld = AxisUVToWorld(axis, candUMm, faceZMm, depthMm);
                        IntersectionResult pr = topFace.Project(candWorld);
                        if (pr?.XYZPoint != null && topFace.IsInside(pr.UVPoint))
                        {
                            validWorldOrigin = pr.XYZPoint;
                            return true;
                        }
                    }
                }
            }

            try
            {
                Mesh mesh = topFace.Triangulate();
                if (mesh != null && mesh.NumTriangles > 0)
                {
                    double bestScore = double.MaxValue;
                    for (int i = 0; i < mesh.NumTriangles; i++)
                    {
                        MeshTriangle tri = mesh.get_Triangle(i);
                        XYZ centroid = (tri.get_Vertex(0) + tri.get_Vertex(1) + tri.get_Vertex(2)) / 3.0;
                        WorldToAxisUVD(axis, centroid, out double uMm, out _, out double dMm);
                        if (dMm < -cutDepthMm - 20.0 || dMm > 20.0)
                            continue;
                        double score = Math.Abs(uMm - desiredUMm) + Math.Abs(dMm) * 2.0;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            validWorldOrigin = centroid;
                        }
                    }
                    if (validWorldOrigin != null) return true;
                }
            }
            catch { }

            return false;
        }

        private static List<Tuple<double, Reference>> CollectHorizontalFaceReferences(Document doc, ViewSection view, Element elem)
        {
            var result = new List<Tuple<double, Reference>>();
            if (elem == null) return result;

            // 1. Prefer HostObjectUtils top/bottom faces for Floors (most reliable stable references in Revit)
            if (elem is Floor floor)
            {
                try
                {
                    foreach (Reference r in HostObjectUtils.GetTopFaces(floor))
                    {
                        if (floor.GetGeometryObjectFromReference(r) is PlanarFace pf && Math.Abs(pf.FaceNormal.Z) > 0.95)
                            result.Add(Tuple.Create(UnitConverter.FeetToMm(pf.Origin.Z), r));
                    }
                    foreach (Reference r in HostObjectUtils.GetBottomFaces(floor))
                    {
                        if (floor.GetGeometryObjectFromReference(r) is PlanarFace pf && Math.Abs(pf.FaceNormal.Z) > 0.95)
                            result.Add(Tuple.Create(UnitConverter.FeetToMm(pf.Origin.Z), r));
                    }
                }
                catch { }
                if (result.Count >= 2) return result;
            }

            // 2. Solid PlanarFace scan (with view options first, then Fine detail fallback)
            void ScanGeometry(GeometryElement ge, Transform tr)
            {
                if (ge == null) return;
                foreach (GeometryObject obj in ge)
                {
                    if (obj is GeometryInstance gi)
                    {
                        ScanGeometry(gi.GetSymbolGeometry(), tr.Multiply(gi.Transform));
                    }
                    else if (obj is Solid sol && !sol.Faces.IsEmpty)
                    {
                        foreach (Face f in sol.Faces)
                        {
                            if (f is PlanarFace pf && pf.Reference != null)
                            {
                                XYZ n = tr.OfVector(pf.FaceNormal).Normalize();
                                if (Math.Abs(n.Z) > 0.95)
                                {
                                    XYZ pt = tr.OfPoint(pf.Origin);
                                    result.Add(Tuple.Create(UnitConverter.FeetToMm(pt.Z), pf.Reference));
                                }
                            }
                        }
                    }
                }
            }

            try
            {
                ScanGeometry(elem.get_Geometry(new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view }), Transform.Identity);
                if (result.Count < 2)
                    ScanGeometry(elem.get_Geometry(new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine }), Transform.Identity);
            }
            catch { }

            return result;
        }

        private static int PlaceSectionSpotElevations(
            Document doc,
            ViewSection view,
            IReadOnlyList<Floor> floors,
            SlabLongSectionMasterPlan plan,
            SpotDimensionType spotType,
            List<string> warnings)
        {
            var floorById = floors.ToDictionary(f => f.Id.Value.ToString(CultureInfo.InvariantCulture), f => f, StringComparer.Ordinal);
            int created = 0;
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();

            foreach (var sp in plan.SpotElevations)
            {
                if (!floorById.TryGetValue(sp.FloorId, out Floor floor))
                    continue;

                // Gather all candidate top PlanarFaces (from view-specific solid first, then HostObjectUtils)
                var candidateTopFaces = new List<Tuple<PlanarFace, Reference>>();
                foreach (var vf in CollectHorizontalFaceReferencesWithFaces(doc, view, floor)
                    .Where(x => Math.Abs(x.Item1 - sp.TopVMm) <= 30.0)
                    .OrderByDescending(x => x.Item1))
                {
                    if (vf.Item2 != null && vf.Item3 != null)
                        candidateTopFaces.Add(Tuple.Create(vf.Item2, vf.Item3));
                }
                try
                {
                    var topRefs = HostObjectUtils.GetTopFaces(floor);
                    if (topRefs != null)
                    {
                        foreach (Reference r in topRefs)
                        {
                            if (floor.GetGeometryObjectFromReference(r) is PlanarFace pf)
                                candidateTopFaces.Add(Tuple.Create(pf, r));
                        }
                    }
                }
                catch { }

                double deltaBendU = UnitConverter.MmToFeet(sp.BendUMm - sp.AtUMm);
                double deltaBendV = UnitConverter.MmToFeet(sp.BendVMm - sp.TopVMm);
                double deltaEndU = UnitConverter.MmToFeet(sp.EndUMm - sp.AtUMm);

                bool placedForSpot = false;
                Exception lastEx = null;
                var seg = plan.Segments.FirstOrDefault(s => s.FloorId == sp.FloorId);

                foreach (var pair in candidateTopFaces)
                {
                    if (!TryFindInteriorFacePointInSection(
                            plan.Axis, pair.Item1, sp.AtUMm, seg, out XYZ origin))
                        continue;

                    using (var sub = new SubTransaction(doc))
                    {
                        sub.Start();
                        try
                        {
                            XYZ bend = origin + right * deltaBendU + up * deltaBendV;
                            XYZ end = origin + right * deltaEndU + up * deltaBendV;
                            SpotDimension sd = doc.Create.NewSpotElevation(view, pair.Item2, origin, bend, end, origin, hasLeader: true);
                            if (sd != null && spotType != null)
                                sd.ChangeTypeId(spotType.Id);

                            if (sub.Commit() == TransactionStatus.Committed && sd != null)
                            {
                                created++;
                                placedForSpot = true;
                                break;
                            }
                        }
                        catch (Exception ex)
                        {
                            lastEx = ex;
                            if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                        }
                    }
                }

                if (!placedForSpot && lastEx != null && warnings.Count < 8)
                    warnings.Add($"Cao độ sàn ({floor.Name}): {lastEx.Message}");
            }
            return created;
        }

        private static int PlaceLongitudinalStyleSlabRebarTags(
            Document doc,
            ViewSection view,
            IReadOnlyList<Rebar> visibleRebars,
            SlabLongSectionMasterPlan plan,
            IList<FamilySymbol> catalogSymbols,
            FamilySymbol preferredLeft,
            FamilySymbol preferredRight,
            List<string> warnings)
        {
            var rebarById = visibleRebars.ToDictionary(r => r.Id.Value.ToString(CultureInfo.InvariantCulture), r => r, StringComparer.Ordinal);
            FamilySymbol fallback = preferredRight ?? preferredLeft ?? catalogSymbols.FirstOrDefault();
            if (fallback == null)
            {
                warnings.Add("Dự án chưa nạp Family Rebar Tag (OST_RebarTags); bỏ qua gắn tag thép.");
                return 0;
            }

            FamilySymbol leftSym = PickSideTagSymbol(catalogSymbols, preferredLeft, preferredRight, fallback, -1);
            FamilySymbol rightSym = PickSideTagSymbol(catalogSymbols, preferredRight, preferredLeft, fallback, 1);
            if (leftSym != null && !leftSym.IsActive) { leftSym.Activate(); doc.Regenerate(); }
            if (rightSym != null && !rightSym.IsActive) { rightSym.Activate(); doc.Regenerate(); }

            Transform inv = view.CropBox.Transform.Inverse;
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            int scale = Math.Max(1, view.Scale);
            double onePaperMmFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 1.0);

            var placed = new List<Tuple<IndependentTag, SlabSectionRebarTagPlan>>();
            int created = 0;

            foreach (var tp in plan.RebarTags)
            {
                if (!rebarById.TryGetValue(tp.TargetRebarId, out Rebar rb))
                    continue;

                int desiredSide = tp.Side < 0 ? -1 : 1;
                FamilySymbol sym = desiredSide < 0 ? (leftSym ?? rightSym) : (rightSym ?? leftSym);
                if (sym == null) continue;

                int actualSide = global::KStruct.Core.RebarTagPlacement.ResolveSide(sym.FamilyName, sym.Name, desiredSide);

                // Snap Anchor to the nearest actual visible bar centerline/dot in the Rebar set so the 90° L-leader
                // touches a real bar dot or bar segment rather than empty concrete between two transverse bars!
                double snappedAnchorUMm = tp.AnchorUMm;
                double snappedAnchorVMm = tp.AnchorVMm;
                Reference preferredSubRef = FindNearestVisibleBarReferenceAndUV(
                    rb, view, plan.Axis, tp.AnchorUMm, tp.AnchorVMm, ref snappedAnchorUMm, ref snappedAnchorVMm);

                double headUMm = global::KStruct.Core.BeamLongitudinalTagPolicy.StandardLeaderHeadU(
                    snappedAnchorUMm, actualSide, scale);
                XYZ anchorWorld = AxisUVToWorld(plan.Axis, snappedAnchorUMm, snappedAnchorVMm);
                XYZ headWorld = AxisUVToWorld(plan.Axis, headUMm, tp.HeadVMm);

                IndependentTag tag = TryCreateSectionRebarTag(doc, view, rb, preferredSubRef, sym, anchorWorld, headWorld, warnings);
                if (tag != null)
                {
                    created++;
                    placed.Add(Tuple.Create(tag, tp));
                }
            }

            // Post-Regenerate head-only collision refinement (at most 1 secondary rail of 5.5mm paper)
            if (placed.Count > 1)
            {
                doc.Regenerate();
                double halfWFt = onePaperMmFt * 9.0;
                double halfHFt = onePaperMmFt * 2.4;
                double stepFt = onePaperMmFt * 5.5;
                var occupied = new List<BoundingBox2D>();

                foreach (var entry in placed.OrderBy(p => p.Item2.RailIndex).ThenBy(p => p.Item2.HeadUMm))
                {
                    var tag = entry.Item1;
                    if (tag == null || !tag.IsValidObject) continue;
                    XYZ hProj = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, tag.TagHeadPosition);
                    double hu = hProj.DotProduct(right);
                    double hv = hProj.DotProduct(up);
                    var box = new BoundingBox2D(hu - halfWFt, hv - halfHFt, hu + halfWFt, hv + halfHFt);

                    if (occupied.Any(o => o.Intersects(box, onePaperMmFt * 1.2)))
                    {
                        double sign = entry.Item2.PlaceAbove ? 1.0 : -1.0;
                        XYZ delta = up * (sign * stepFt);
                        try
                        {
                            tag.TagHeadPosition = tag.TagHeadPosition + delta;
                            var refs = tag.GetTaggedReferences();
                            if (refs != null && refs.Count > 0 && tag.HasLeaderElbow(refs[0]))
                                tag.SetLeaderElbow(refs[0], tag.GetLeaderElbow(refs[0]) + delta);
                            hv += sign * stepFt;
                            box = new BoundingBox2D(hu - halfWFt, hv - halfHFt, hu + halfWFt, hv + halfHFt);
                        }
                        catch { }
                    }
                    occupied.Add(box);
                }
            }

            return created;
        }

        private static Reference FindNearestVisibleBarReferenceAndUV(
            Rebar rb,
            ViewSection view,
            SlabLongSectionAxis axis,
            double desiredUMm,
            double desiredVMm,
            ref double outUMm,
            ref double outVMm)
        {
            Reference bestRef = null;
            double bestDist = double.MaxValue;
            try
            {
                var subs = rb.GetSubelements();
                int count = rb.NumberOfBarPositions;
                for (int i = 0; i < count; i++)
                {
                    if (!rb.DoesBarExistAtPosition(i) || rb.IsBarHidden(view, i))
                        continue;

                    var curves = rb.GetCenterlineCurves(false, true, true, MultiplanarOption.IncludeOnlyPlanarCurves, i);
                    if (curves == null || curves.Count == 0) continue;

                    Curve mainCurve = curves.OrderByDescending(c => c != null ? c.Length : 0.0).FirstOrDefault();
                    if (mainCurve == null) continue;

                    WorldToAxisUVD(axis, mainCurve.GetEndPoint(0), out double u0, out double v0, out _);
                    WorldToAxisUVD(axis, mainCurve.GetEndPoint(1), out double u1, out double v1, out _);

                    double candU, candV;
                    if (Math.Abs(u1 - u0) > 150.0)
                    {
                        // Longitudinal bar in view -> clamp desiredU onto segment and interpolate V
                        double lo = Math.Min(u0, u1);
                        double hi = Math.Max(u0, u1);
                        candU = Math.Max(lo, Math.Min(hi, desiredUMm));
                        double t = Math.Abs(u1 - u0) > 1e-6 ? (candU - u0) / (u1 - u0) : 0.5;
                        candV = v0 + (v1 - v0) * Math.Max(0.0, Math.Min(1.0, t));
                    }
                    else
                    {
                        // Transverse dot bar in view -> exact bar center (U_i, V_i)
                        candU = 0.5 * (u0 + u1);
                        candV = 0.5 * (v0 + v1);
                    }

                    double dist = Math.Abs(candU - desiredUMm) + Math.Abs(candV - desiredVMm) * 0.25;
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        outUMm = candU;
                        outVMm = candV;
                        if (subs != null && i < subs.Count)
                            bestRef = subs[i].GetReference();
                    }
                }
            }
            catch { }
            return bestRef;
        }

        private static IndependentTag TryCreateSectionRebarTag(
            Document doc,
            ViewSection view,
            Rebar rebar,
            Reference preferredRef,
            FamilySymbol symbol,
            XYZ anchor,
            XYZ head,
            List<string> warnings)
        {
            var candidates = new List<Reference>();
            if (preferredRef != null) candidates.Add(preferredRef);
            try
            {
                foreach (var sub in rebar.GetSubelements())
                {
                    var r = sub.GetReference();
                    if (r != null) candidates.Add(r);
                    if (candidates.Count >= 6) break;
                }
            }
            catch { }
            candidates.Add(new Reference(rebar));

            Exception lastEx = null;
            foreach (Reference cand in candidates)
            {
                using (var subTx = new SubTransaction(doc))
                {
                    subTx.Start();
                    try
                    {
                        IndependentTag tag = IndependentTag.Create(
                            doc, symbol.Id, view.Id, cand, true, TagOrientation.Horizontal, anchor);
                        if (tag == null)
                            throw new InvalidOperationException("IndependentTag.Create trả về null.");

                        Reference taggedRef = tag.GetTaggedReferences().FirstOrDefault() ?? cand;
                        if (tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                        {
                            global::KStruct.Core.RebarTagPlacement.ApplyHorizontalFreeEnd(doc, view, tag, taggedRef, anchor, head);
                        }
                        else
                        {
                            tag.HasLeader = true;
                            tag.TagHeadPosition = head;
                        }

                        if (subTx.Commit() == TransactionStatus.Committed)
                            return tag;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        if (subTx.GetStatus() == TransactionStatus.Started)
                            subTx.RollBack();
                    }
                }
            }

            if (lastEx != null && warnings.Count < 8)
                warnings.Add($"Tag Rebar #{rebar.Id.Value}: {lastEx.Message}");
            return null;
        }

        private static FamilySymbol PickSideTagSymbol(
            IList<FamilySymbol> catalogSymbols,
            FamilySymbol preferred,
            FamilySymbol opposite,
            FamilySymbol fallback,
            int desiredSide)
        {
            int want = desiredSide < 0 ? -1 : 1;
            if (preferred != null &&
                global::KStruct.Core.RebarTagPlacement.ResolveSide(preferred.FamilyName, preferred.Name, want) == want)
                return preferred;
            if (opposite != null &&
                global::KStruct.Core.RebarTagPlacement.ResolveSide(opposite.FamilyName, opposite.Name, -want) == want)
                return opposite;

            FamilySymbol basis = preferred ?? opposite ?? fallback;
            if (basis != null && catalogSymbols != null)
            {
                string mirrored = MirrorSideToken(basis.Name, want);
                if (!string.IsNullOrEmpty(mirrored))
                {
                    FamilySymbol exact = catalogSymbols.FirstOrDefault(s =>
                        s != null &&
                        string.Equals(s.FamilyName, basis.FamilyName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(s.Name, mirrored, StringComparison.OrdinalIgnoreCase));
                    if (exact != null) return exact;
                }
                FamilySymbol sameFamily = catalogSymbols.FirstOrDefault(s =>
                    s != null &&
                    string.Equals(s.FamilyName, basis.FamilyName, StringComparison.OrdinalIgnoreCase) &&
                    global::KStruct.Core.RebarTagPlacement.ResolveSide(s.FamilyName, s.Name, -want) == want);
                if (sameFamily != null) return sameFamily;
            }
            return preferred ?? fallback ?? opposite;
        }

        private static string MirrorSideToken(string typeName, int desiredSide)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return null;
            string from = desiredSide < 0 ? "P" : "T";
            string to = desiredSide < 0 ? "T" : "P";
            return Regex.Replace(typeName, @"(?<![\p{L}\p{N}])" + from + @"(?![\p{L}\p{N}])", to, RegexOptions.IgnoreCase);
        }

        private static SlabSectionFloorInput ReadFloorInput(Document doc, Floor floor)
        {
            BoundingBoxXYZ bb = floor?.get_BoundingBox(null);
            if (bb == null) return null;

            string lvlName = string.Empty;
            if (floor.LevelId != null && floor.LevelId != ElementId.InvalidElementId)
                lvlName = (doc.GetElement(floor.LevelId) as Level)?.Name ?? string.Empty;

            var vertices = new List<Point2D>();
            try
            {
                var topRefs = HostObjectUtils.GetTopFaces(floor);
                if (topRefs != null && topRefs.Count > 0 &&
                    floor.GetGeometryObjectFromReference(topRefs[0]) is PlanarFace pf)
                {
                    var loops = pf.GetEdgesAsCurveLoops();
                    CurveLoop outer = loops.OrderByDescending(l => l.GetExactLength()).FirstOrDefault();
                    if (outer != null)
                    {
                        foreach (Curve c in outer)
                        {
                            XYZ p = c.GetEndPoint(0);
                            vertices.Add(new Point2D(UnitConverter.FeetToMm(p.X), UnitConverter.FeetToMm(p.Y)));
                        }
                    }
                }
            }
            catch { }

            return new SlabSectionFloorInput
            {
                FloorId = floor.Id.Value.ToString(CultureInfo.InvariantCulture),
                Name = floor.Name ?? string.Empty,
                LevelName = lvlName,
                PlanBoundsMm = new BoundingBox2D(
                    UnitConverter.FeetToMm(bb.Min.X),
                    UnitConverter.FeetToMm(bb.Min.Y),
                    UnitConverter.FeetToMm(bb.Max.X),
                    UnitConverter.FeetToMm(bb.Max.Y)),
                PolygonVerticesMm = vertices,
                BottomZMm = UnitConverter.FeetToMm(bb.Min.Z),
                TopZMm = UnitConverter.FeetToMm(bb.Max.Z)
            };
        }

        private static List<SlabSectionGridInput> ReadGridInputs(Document doc)
        {
            var list = new List<SlabSectionGridInput>();
            foreach (Grid g in new FilteredElementCollector(doc).OfClass(typeof(Grid)).Cast<Grid>())
            {
                if (g.IsCurved) continue;
                if (!(g.Curve is Line ln) || !ln.IsBound) continue;
                XYZ p0 = ln.GetEndPoint(0);
                XYZ p1 = ln.GetEndPoint(1);
                list.Add(new SlabSectionGridInput
                {
                    Id = g.Id.Value.ToString(CultureInfo.InvariantCulture),
                    Name = g.Name ?? string.Empty,
                    StartXYMm = new Point2D(UnitConverter.FeetToMm(p0.X), UnitConverter.FeetToMm(p0.Y)),
                    EndXYMm = new Point2D(UnitConverter.FeetToMm(p1.X), UnitConverter.FeetToMm(p1.Y))
                });
            }
            return list;
        }

        private static List<SlabSectionSupportInterval> ReadIntersectingSupports(
            Document doc,
            IReadOnlyList<Floor> floors,
            SlabLongSectionAxis axis)
        {
            var result = new List<SlabSectionSupportInterval>();
            if (floors == null || floors.Count == 0 || axis == null) return result;

            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (var f in floors)
            {
                var bb = f.get_BoundingBox(null);
                if (bb == null) continue;
                minX = Math.Min(minX, bb.Min.X); minY = Math.Min(minY, bb.Min.Y); minZ = Math.Min(minZ, bb.Min.Z);
                maxX = Math.Max(maxX, bb.Max.X); maxY = Math.Max(maxY, bb.Max.Y); maxZ = Math.Max(maxZ, bb.Max.Z);
            }
            if (minX >= maxX) return result;

            double pad = UnitConverter.MmToFeet(600.0);
            var outline = new Outline(new XYZ(minX - pad, minY - pad, minZ - pad), new XYZ(maxX + pad, maxY + pad, maxZ + pad));
            var filter = new BoundingBoxIntersectsFilter(outline);
            var catFilter = new ElementMulticategoryFilter(new[]
            {
                BuiltInCategory.OST_StructuralFraming,
                BuiltInCategory.OST_StructuralColumns
            });

            double halfDepth = Math.Max(80.0, axis.CutDepthMm * 0.5);
            foreach (Element el in new FilteredElementCollector(doc).WherePasses(catFilter).WherePasses(filter).WhereElementIsNotElementType())
            {
                var bb = el.get_BoundingBox(null);
                if (bb == null) continue;
                var corners = new[]
                {
                    new Point2D(UnitConverter.FeetToMm(bb.Min.X), UnitConverter.FeetToMm(bb.Min.Y)),
                    new Point2D(UnitConverter.FeetToMm(bb.Max.X), UnitConverter.FeetToMm(bb.Min.Y)),
                    new Point2D(UnitConverter.FeetToMm(bb.Max.X), UnitConverter.FeetToMm(bb.Max.Y)),
                    new Point2D(UnitConverter.FeetToMm(bb.Min.X), UnitConverter.FeetToMm(bb.Max.Y))
                };
                double dMin = corners.Min(c => axis.ProjectDepth(c));
                double dMax = corners.Max(c => axis.ProjectDepth(c));
                if (dMax < -halfDepth || dMin > halfDepth) continue;

                double uMin = corners.Min(c => axis.ProjectU(c));
                double uMax = corners.Max(c => axis.ProjectU(c));
                // Skip longitudinal beams running along the entire cut (only keep cross beams / columns)
                bool isBeam = el.Category != null && el.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;
                if (isBeam && (uMax - uMin) > 1200.0)
                    continue;

                result.Add(new SlabSectionSupportInterval
                {
                    ElementId = el.Id.Value.ToString(CultureInfo.InvariantCulture),
                    MinUMm = uMin,
                    MaxUMm = uMax,
                    BottomVMm = UnitConverter.FeetToMm(bb.Min.Z),
                    TopVMm = UnitConverter.FeetToMm(bb.Max.Z),
                    IsBeam = isBeam
                });
            }
            return result;
        }

        private static List<SlabSectionRebarCandidate> ReadPreviewRebarsForFloors(
            Document doc,
            IReadOnlyList<Floor> floors,
            SlabLongSectionAxis axis)
        {
            var floorIds = new HashSet<long>(floors.Select(f => f.Id.Value));
            var rebars = new FilteredElementCollector(doc)
                .OfClass(typeof(Rebar))
                .Cast<Rebar>()
                .Where(r => floorIds.Contains(r.GetHostId().Value))
                .ToList();

            double halfDepth = Math.Max(150.0, axis.CutDepthMm * 0.6);
            var list = new List<SlabSectionRebarCandidate>();
            foreach (var rb in rebars)
            {
                var bb = rb.get_BoundingBox(null);
                if (bb == null) continue;
                var corners = new[]
                {
                    new Point2D(UnitConverter.FeetToMm(bb.Min.X), UnitConverter.FeetToMm(bb.Min.Y)),
                    new Point2D(UnitConverter.FeetToMm(bb.Max.X), UnitConverter.FeetToMm(bb.Min.Y)),
                    new Point2D(UnitConverter.FeetToMm(bb.Max.X), UnitConverter.FeetToMm(bb.Max.Y)),
                    new Point2D(UnitConverter.FeetToMm(bb.Min.X), UnitConverter.FeetToMm(bb.Max.Y))
                };
                if (corners.Max(c => axis.ProjectDepth(c)) < -halfDepth ||
                    corners.Min(c => axis.ProjectDepth(c)) > halfDepth)
                    continue;

                list.Add(BuildRebarCandidate(doc, rb, axis,
                    corners.Min(c => axis.ProjectU(c)),
                    corners.Max(c => axis.ProjectU(c)),
                    UnitConverter.FeetToMm(bb.Min.Z),
                    UnitConverter.FeetToMm(bb.Max.Z)));
            }
            return list;
        }

        private static List<SlabSectionRebarCandidate> ReadSectionRebarCandidatesFromView(
            Document doc,
            ViewSection view,
            IReadOnlyList<Rebar> visibleRebars,
            SlabLongSectionAxis axis)
        {
            var list = new List<SlabSectionRebarCandidate>();
            foreach (var rb in visibleRebars)
            {
                var bb = rb.get_BoundingBox(view) ?? rb.get_BoundingBox(null);
                if (bb == null) continue;
                var corners = new[]
                {
                    new XYZ(bb.Min.X, bb.Min.Y, bb.Min.Z),
                    new XYZ(bb.Max.X, bb.Min.Y, bb.Min.Z),
                    new XYZ(bb.Min.X, bb.Max.Y, bb.Min.Z),
                    new XYZ(bb.Max.X, bb.Max.Y, bb.Min.Z),
                    new XYZ(bb.Min.X, bb.Min.Y, bb.Max.Z),
                    new XYZ(bb.Max.X, bb.Min.Y, bb.Max.Z),
                    new XYZ(bb.Min.X, bb.Max.Y, bb.Max.Z),
                    new XYZ(bb.Max.X, bb.Max.Y, bb.Max.Z)
                }.Select(p => bb.Transform.OfPoint(p)).ToList();

                double minU = double.MaxValue, maxU = double.MinValue;
                double minV = double.MaxValue, maxV = double.MinValue;
                foreach (var w in corners)
                {
                    WorldToAxisUVD(axis, w, out double u, out double v, out _);
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                }

                list.Add(BuildRebarCandidate(doc, rb, axis, minU, maxU, minV, maxV));
            }
            return list;
        }

        private static SlabSectionRebarCandidate BuildRebarCandidate(
            Document doc,
            Rebar rb,
            SlabLongSectionAxis axis,
            double minUMm,
            double maxUMm,
            double minVMm,
            double maxVMm)
        {
            bool isLong = true;
            try
            {
                var curves = rb.GetCenterlineCurves(false, true, true, MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                Curve longest = curves?.OrderByDescending(c => c != null ? c.Length : 0.0).FirstOrDefault();
                if (longest != null && longest.Length > 1e-4)
                {
                    XYZ d = (longest.GetEndPoint(1) - longest.GetEndPoint(0)).Normalize();
                    double dotRight = Math.Abs(d.X * axis.RightDirXY.X + d.Y * axis.RightDirXY.Y);
                    isLong = dotRight >= 0.60;
                }
            }
            catch { }

            double diaMm = 10.0;
            try
            {
                if (doc.GetElement(rb.GetTypeId()) is RebarBarType bt)
                {
                    double ft = bt.BarNominalDiameter > 0 ? bt.BarNominalDiameter : bt.BarModelDiameter;
                    if (ft > 0) diaMm = UnitConverter.FeetToMm(ft);
                }
            }
            catch { }

            double? spacingMm = null;
            try
            {
                Parameter sp = rb.get_Parameter(BuiltInParameter.REBAR_ELEM_BAR_SPACING);
                if (sp != null && sp.HasValue && sp.AsDouble() > 1e-6)
                    spacingMm = UnitConverter.FeetToMm(sp.AsDouble());
                else if (rb.MaxSpacing > 1e-6)
                    spacingMm = UnitConverter.FeetToMm(rb.MaxSpacing);
            }
            catch { }

            string shapeName = (doc.GetElement(rb.GetShapeId()) as RebarShape)?.Name ?? string.Empty;
            bool isHat = shapeName.IndexOf("17", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         shapeName.IndexOf("hat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         shapeName.IndexOf("mũ", StringComparison.OrdinalIgnoreCase) >= 0;

            string layerTxt = rb.LookupParameter("KStruct_Layer")?.AsString()
                ?? rb.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString()
                ?? string.Empty;

            string rbNum = rb.LookupParameter("Rebar Number")?.AsString()
                ?? rb.LookupParameter("Số hiệu")?.AsString()
                ?? string.Empty;

            return new SlabSectionRebarCandidate
            {
                RebarId = rb.Id.Value.ToString(CultureInfo.InvariantCulture),
                HostFloorId = rb.GetHostId().Value.ToString(CultureInfo.InvariantCulture),
                IsLongitudinalInView = isLong,
                IsHatOrTopExtra = isHat,
                ExplicitLayerText = layerTxt,
                DiameterMm = diaMm,
                SpacingMm = spacingMm,
                Quantity = Math.Max(1, rb.Quantity),
                RebarNumber = rbNum,
                MinUMm = minUMm,
                MaxUMm = maxUMm,
                MinVMm = minVMm,
                MaxVMm = maxVMm
            };
        }

        private static string EnsureUniqueViewName(Document doc, string baseName)
        {
            string clean = string.IsNullOrWhiteSpace(baseName) ? "MẶT CẮT THÉP SÀN" : baseName.Trim();
            var existing = new HashSet<string>(
                new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name ?? string.Empty),
                StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(clean)) return clean;
            for (int i = 2; i < 999; i++)
            {
                string cand = $"{clean} ({i})";
                if (!existing.Contains(cand)) return cand;
            }
            return clean + "_" + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        private static int ScoreSlabSectionName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return 0;
            string s = name.ToLowerInvariant();
            int score = 0;
            if (s.Contains("thép sàn") || s.Contains("thep san")) score += 50;
            if (s.Contains("sàn") || s.Contains("san") || s.Contains("slab")) score += 20;
            if (s.Contains("mc") || s.Contains("mặt cắt") || s.Contains("detail")) score += 10;
            return score;
        }
    }

    internal sealed class SlabLongSectionWindow : Window
    {
        private readonly Document _doc;
        private readonly List<Floor> _allFloors;
        private readonly List<ElementId> _pickedFloorIds;
        private readonly List<Level> _levelsWithFloors;
        private readonly List<ViewFamilyType> _detailTypes;
        private readonly List<View> _templates;
        private readonly List<DimensionType> _dimTypes;
        private readonly List<SpotDimensionType> _spotTypes;
        private readonly List<FamilySymbol> _rebarTags;

        private RadioButton _rbUsePicked;
        private RadioButton _rbUseLevel;
        private ComboBox _cbLevel;
        private ComboBox _cbDetailType;
        private ComboBox _cbTemplate;
        private ComboBox _cbScale;
        private TextBox _tbViewName;
        private TextBox _tbOffsetMm;
        private CheckBox _chkFlipDir;
        private CheckBox _chkGridDims;
        private CheckBox _chkGridBothSides;
        private ComboBox _cbDimType;
        private CheckBox _chkStepDims;
        private CheckBox _chkSpots;
        private ComboBox _cbSpotType;
        private CheckBox _chkRebarTags;
        private ComboBox _cbLeftTag;
        private ComboBox _cbRightTag;
        private CheckBox _chkOpenView;
        private ComboBox _cbTheme;
        private CheckBox _chkDarkPreview;
        private TextBlock _txtSummary;
        private Canvas _previewCanvas;
        private bool _isDark = true;
        private bool _suppressRefresh = true;

        public bool RequestPickFloorsInModel { get; private set; }
        public SlabLongSectionExecutionOptions ConfirmedOptions { get; private set; }

        public SlabLongSectionWindow(
            Document doc,
            List<Floor> allFloors,
            List<ElementId> preselectedFloorIds,
            List<ViewFamilyType> detailTypes)
        {
            _doc = doc;
            _allFloors = allFloors;
            _pickedFloorIds = preselectedFloorIds ?? new List<ElementId>();
            _detailTypes = detailTypes;
            _templates = SlabLongSectionBuilder.GetDetailAndSectionTemplates(doc);
            _dimTypes = SlabLongSectionBuilder.GetLinearDimensionTypes(doc);
            _spotTypes = SlabLongSectionBuilder.GetSpotElevationTypes(doc);
            _rebarTags = SlabLongSectionBuilder.GetRebarTagSymbols(doc);

            var floorLevelIds = new HashSet<long>(allFloors
                .Where(f => f.LevelId != null && f.LevelId != ElementId.InvalidElementId)
                .Select(f => f.LevelId.Value));
            _levelsWithFloors = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .Where(l => floorLevelIds.Contains(l.Id.Value))
                .OrderBy(l => l.Elevation)
                .ToList();

            Title = "KStruct — Tạo mặt cắt sàn theo cạnh dài (Detail Section)";
            Width = 1160;
            Height = 760;
            MinWidth = 980;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI");

            _isDark = SlabModernTheme.LoadIsDark();
            SlabModernTheme.Apply(this, _isDark);

            BuildLayout();
            PopulateDefaults();
            _suppressRefresh = false;
            RefreshPreview();
        }

        private void BuildLayout()
        {
            var root = new WpfGrid { Margin = new Thickness(14) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(438) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Modern Header Banner with Negative/Dark Theme Switcher
            var headerBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            headerBorder.SetResourceReference(Border.BackgroundProperty, "SlabHeaderBg");
            headerBorder.SetResourceReference(Border.BorderBrushProperty, "SlabHeaderBorder");

            var headerDock = new DockPanel();
            _cbTheme = new ComboBox { Width = 158, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            _cbTheme.Items.Add("Giao diện Âm bản");
            _cbTheme.Items.Add("Giao diện Sáng");
            _cbTheme.SelectedIndex = _isDark ? 0 : 1;
            _cbTheme.SelectionChanged += OnThemeSelectionChanged;
            DockPanel.SetDock(_cbTheme, Dock.Right);
            headerDock.Children.Add(_cbTheme);

            var titleStack = new StackPanel();
            var titleBlock = new TextBlock
            {
                Text = "KSTRUCT — MẶT CẮT SÀN THEO CẠNH DÀI (DETAIL SECTION)",
                FontSize = 15,
                FontWeight = FontWeights.Bold
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "SlabHeaderTitle");
            var subBlock = new TextBlock
            {
                Text = "ViewFamily.Detail • View Template • Dim trục 2 lớp • Dim giật cấp sàn • Cao độ mặt sàn • Tag thép L-leader 90°",
                FontSize = 11.2,
                Margin = new Thickness(0, 2, 0, 0)
            };
            subBlock.SetResourceReference(TextBlock.ForegroundProperty, "SlabHeaderSub");
            titleStack.Children.Add(titleBlock);
            titleStack.Children.Add(subBlock);
            headerDock.Children.Add(titleStack);
            headerBorder.Child = headerDock;
            WpfGrid.SetRow(headerBorder, 0);
            WpfGrid.SetColumnSpan(headerBorder, 3);
            root.Children.Add(headerBorder);

            // Left settings scroll pane
            var leftScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(0, 0, 4, 0)
            };
            var leftStack = new StackPanel();

            // Group 1: Floor Scope & Long-Edge Axis
            var grpScope = MakeGroup("1. Phạm vi sàn & Tuyến cắt cạnh dài");
            var scopeStack = new StackPanel();
            var pickRow = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            var btnPick = new Button
            {
                Content = "Chọn sàn trên mô hình...",
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(8, 0, 0, 0)
            };
            btnPick.Click += (_, __) => { RequestPickFloorsInModel = true; DialogResult = true; Close(); };
            DockPanel.SetDock(btnPick, Dock.Right);
            _rbUsePicked = new RadioButton
            {
                Content = $"Sàn đã chọn ({_pickedFloorIds.Count} sàn)",
                VerticalAlignment = VerticalAlignment.Center,
                IsEnabled = _pickedFloorIds.Count > 0
            };
            _rbUsePicked.Checked += OnAnyOptionChanged;
            pickRow.Children.Add(btnPick);
            pickRow.Children.Add(_rbUsePicked);
            scopeStack.Children.Add(pickRow);

            var lvlRow = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
            _rbUseLevel = new RadioButton
            {
                Content = "Tất cả sàn theo Tầng:",
                VerticalAlignment = VerticalAlignment.Center,
                Width = 148
            };
            _rbUseLevel.Checked += OnLeagueOrLevelChanged;
            _cbLevel = new ComboBox { Margin = new Thickness(4, 0, 0, 0), DisplayMemberPath = "Name" };
            _cbLevel.SelectionChanged += OnLeagueOrLevelChanged;
            lvlRow.Children.Add(_rbUseLevel);
            lvlRow.Children.Add(_cbLevel);
            scopeStack.Children.Add(lvlRow);

            var axisRow = new WpfGrid { Margin = new Thickness(0, 2, 0, 2) };
            axisRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            axisRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            axisRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            axisRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            axisRow.Children.Add(MakeLabel("Dịch tuyến cắt (mm):", 0));
            _tbOffsetMm = new TextBox { Text = "0", VerticalContentAlignment = VerticalAlignment.Center };
            _tbOffsetMm.TextChanged += OnAnyOptionChanged;
            WpfGrid.SetColumn(_tbOffsetMm, 1);
            axisRow.Children.Add(_tbOffsetMm);
            _chkFlipDir = new CheckBox { Content = "Đảo chiều nhìn mặt cắt", VerticalAlignment = VerticalAlignment.Center };
            _chkFlipDir.Checked += OnAnyOptionChanged;
            _chkFlipDir.Unchecked += OnAnyOptionChanged;
            WpfGrid.SetColumn(_chkFlipDir, 3);
            axisRow.Children.Add(_chkFlipDir);
            scopeStack.Children.Add(axisRow);
            grpScope.Content = scopeStack;
            leftStack.Children.Add(grpScope);

            // Group 2: ViewType (Detail) & View Template
            var grpView = MakeGroup("2. View Type (Detail) & View Template");
            var viewGrid = MakeTwoColFormGrid(4);
            AddFormRow(viewGrid, 0, "View Type (Detail):", _cbDetailType = new ComboBox { DisplayMemberPath = "Name" });
            _cbDetailType.SelectionChanged += OnAnyOptionChanged;

            AddFormRow(viewGrid, 1, "View Template:", _cbTemplate = new ComboBox());
            _cbTemplate.SelectionChanged += OnTemplateChanged;

            _cbScale = new ComboBox();
            foreach (int sc in new[] { 20, 25, 30, 50, 60, 75, 100 })
                _cbScale.Items.Add(sc);
            _cbScale.SelectionChanged += OnAnyOptionChanged;
            AddFormRow(viewGrid, 2, "Tỷ lệ (1:N):", _cbScale);

            _tbViewName = new TextBox { VerticalContentAlignment = VerticalAlignment.Center };
            _tbViewName.TextChanged += OnAnyOptionChanged;
            AddFormRow(viewGrid, 3, "Tên mặt cắt:", _tbViewName);
            grpView.Content = viewGrid;
            leftStack.Children.Add(grpView);

            // Group 3: Grid Dimensions & Step-Change Dimensions
            var grpDim = MakeGroup("3. Dim trục 2 lớp & Dim giật cấp sàn");
            var dimStack = new StackPanel();
            _chkGridDims = new CheckBox { Content = "Tạo Dim trục 2 lớp (trục qua trục + trục tổng)", IsChecked = true, Margin = new Thickness(0, 2, 0, 4) };
            _chkGridDims.Checked += OnAnyOptionChanged;
            _chkGridDims.Unchecked += OnAnyOptionChanged;
            dimStack.Children.Add(_chkGridDims);

            _chkGridBothSides = new CheckBox { Content = "Đặt Dim trục cả phía Trên và phía Dưới", IsChecked = true, Margin = new Thickness(18, 0, 0, 4) };
            _chkGridBothSides.Checked += OnAnyOptionChanged;
            _chkGridBothSides.Unchecked += OnAnyOptionChanged;
            dimStack.Children.Add(_chkGridBothSides);

            _chkStepDims = new CheckBox { Content = "Tạo Dim giật cấp sàn thay đổi & chiều dày sàn", IsChecked = true, Margin = new Thickness(0, 2, 0, 6) };
            _chkStepDims.Checked += OnAnyOptionChanged;
            _chkStepDims.Unchecked += OnAnyOptionChanged;
            dimStack.Children.Add(_chkStepDims);

            var dimTypeGrid = MakeTwoColFormGrid(1);
            AddFormRow(dimTypeGrid, 0, "Kiểu Dimension:", _cbDimType = new ComboBox { DisplayMemberPath = "Name" });
            dimStack.Children.Add(dimTypeGrid);
            grpDim.Content = dimStack;
            leftStack.Children.Add(grpDim);

            // Group 4: Spot Elevations & Beam-Longitudinal-Style Rebar Tags
            var grpTag = MakeGroup("4. Cao độ mặt sàn & Tag thép (chuẩn mặt cắt dọc dầm)");
            var tagStack = new StackPanel();
            _chkSpots = new CheckBox { Content = "Đặt cao độ mặt sàn (Spot Elevation cho từng cốt giật cấp)", IsChecked = true, Margin = new Thickness(0, 2, 0, 4) };
            _chkSpots.Checked += OnAnyOptionChanged;
            _chkSpots.Unchecked += OnAnyOptionChanged;
            tagStack.Children.Add(_chkSpots);

            var spotGrid = MakeTwoColFormGrid(1);
            AddFormRow(spotGrid, 0, "Kiểu Cao độ:", _cbSpotType = new ComboBox { DisplayMemberPath = "Name" });
            tagStack.Children.Add(spotGrid);

            _chkRebarTags = new CheckBox { Content = "Tag thép tự động (L-leader 90°, chân ngang 10×Scale, né trục/gối)", IsChecked = true, Margin = new Thickness(0, 6, 0, 4) };
            _chkRebarTags.Checked += OnAnyOptionChanged;
            _chkRebarTags.Unchecked += OnAnyOptionChanged;
            tagStack.Children.Add(_chkRebarTags);

            var tagTypeGrid = MakeTwoColFormGrid(2);
            AddFormRow(tagTypeGrid, 0, "Tag bên Phải (_P):", _cbRightTag = new ComboBox());
            AddFormRow(tagTypeGrid, 1, "Tag bên Trái (_T):", _cbLeftTag = new ComboBox());
            tagStack.Children.Add(tagTypeGrid);
            grpTag.Content = tagStack;
            leftStack.Children.Add(grpTag);

            leftScroll.Content = leftStack;
            WpfGrid.SetColumn(leftScroll, 0);
            WpfGrid.SetRow(leftScroll, 1);
            root.Children.Add(leftScroll);

            // Right Pane: Interactive Revit Simulation Preview ("Review mô phỏng Revit")
            var rightGroup = new GroupBox
            {
                Header = "Review mô phỏng Revit (cập nhật trực tiếp theo mô hình thật)",
                Padding = new Thickness(10),
                FontWeight = FontWeights.SemiBold
            };
            var rightGrid = new WpfGrid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _chkDarkPreview = new CheckBox
            {
                Content = "Canvas Âm bản",
                IsChecked = _isDark,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            _chkDarkPreview.Checked += OnAnyOptionChanged;
            _chkDarkPreview.Unchecked += OnAnyOptionChanged;
            DockPanel.SetDock(_chkDarkPreview, Dock.Right);

            _txtSummary = new TextBlock
            {
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _txtSummary.SetResourceReference(TextBlock.ForegroundProperty, "SlabTextMuted");
            toolbar.Children.Add(_chkDarkPreview);
            toolbar.Children.Add(_txtSummary);
            WpfGrid.SetRow(toolbar, 0);
            rightGrid.Children.Add(toolbar);

            var canvasBorder = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true
            };
            canvasBorder.SetResourceReference(Border.BorderBrushProperty, "SlabCardBorder");
            canvasBorder.SetResourceReference(Border.BackgroundProperty, "SlabCanvasBg");
            _previewCanvas = new Canvas();
            _previewCanvas.SizeChanged += (_, __) => { if (!_suppressRefresh) RefreshPreview(); };
            canvasBorder.Child = _previewCanvas;
            WpfGrid.SetRow(canvasBorder, 1);
            rightGrid.Children.Add(canvasBorder);

            rightGroup.Content = rightGrid;
            WpfGrid.SetColumn(rightGroup, 2);
            WpfGrid.SetRow(rightGroup, 1);
            root.Children.Add(rightGroup);

            // Bottom Action Bar
            var bottomBar = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            _chkOpenView = new CheckBox
            {
                Content = "Mở view mặt cắt ngay sau khi tạo",
                IsChecked = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(btnPanel, Dock.Right);
            var btnCancel = new Button { Content = "Hủy", Width = 96, Height = 34, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            var btnCreate = new Button
            {
                Content = "Tạo mặt cắt Detail",
                Width = 172,
                Height = 34,
                IsDefault = true
            };
            SlabModernTheme.StylePrimaryButton(btnCreate);
            btnCreate.Click += OnCreateClicked;
            btnPanel.Children.Add(btnCancel);
            btnPanel.Children.Add(btnCreate);
            bottomBar.Children.Add(btnPanel);
            bottomBar.Children.Add(_chkOpenView);

            WpfGrid.SetRow(bottomBar, 2);
            WpfGrid.SetColumnSpan(bottomBar, 3);
            root.Children.Add(bottomBar);

            Content = root;
        }

        private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressRefresh) return;
            _isDark = _cbTheme.SelectedIndex == 0;
            SlabModernTheme.ApplyPalette(Resources, _isDark);
            SlabModernTheme.SaveIsDark(_isDark);
            _suppressRefresh = true;
            _chkDarkPreview.IsChecked = _isDark;
            _suppressRefresh = false;
            RefreshPreview();
        }

        private void PopulateDefaults()
        {
            foreach (var lvl in _levelsWithFloors)
                _cbLevel.Items.Add(lvl);

            // Default level: active view's GenLevel if it has floors, otherwise level with most slab rebars or first level
            Level activeGen = _doc.ActiveView?.GenLevel;
            Level defLevel = activeGen != null ? _levelsWithFloors.FirstOrDefault(l => l.Id == activeGen.Id) : null;
            if (defLevel == null && _levelsWithFloors.Count > 0)
                defLevel = _levelsWithFloors[0];
            _cbLevel.SelectedItem = defLevel;

            if (_pickedFloorIds.Count > 0)
                _rbUsePicked.IsChecked = true;
            else
                _rbUseLevel.IsChecked = true;

            foreach (var dt in _detailTypes)
                _cbDetailType.Items.Add(dt);
            _cbDetailType.SelectedIndex = 0;

            _cbTemplate.Items.Add("<Không dùng View Template>");
            foreach (var tpl in _templates)
                _cbTemplate.Items.Add(tpl.Name);

            int bestTplIdx = _templates.FindIndex(t =>
                t.Name.IndexOf("Thép Sàn", StringComparison.OrdinalIgnoreCase) >= 0 ||
                t.Name.IndexOf("Thep San", StringComparison.OrdinalIgnoreCase) >= 0);
            _cbTemplate.SelectedIndex = bestTplIdx >= 0 ? (bestTplIdx + 1) : 0;

            _cbScale.SelectedItem = 50;
            if (bestTplIdx >= 0 && _templates[bestTplIdx].Scale > 0 && _cbScale.Items.Contains(_templates[bestTplIdx].Scale))
                _cbScale.SelectedItem = _templates[bestTplIdx].Scale;

            foreach (var dt in _dimTypes)
                _cbDimType.Items.Add(dt);
            if (_cbDimType.Items.Count > 0) _cbDimType.SelectedIndex = 0;

            foreach (var st in _spotTypes)
                _cbSpotType.Items.Add(st);
            if (_cbSpotType.Items.Count > 0) _cbSpotType.SelectedIndex = 0;

            foreach (var rt in _rebarTags)
            {
                string label = rt.FamilyName + " : " + rt.Name;
                _cbLeftTag.Items.Add(new TagSymbolItem { Symbol = rt, Label = label });
                _cbRightTag.Items.Add(new TagSymbolItem { Symbol = rt, Label = label });
            }
            _cbLeftTag.DisplayMemberPath = "Label";
            _cbRightTag.DisplayMemberPath = "Label";

            int rightIdx = _rebarTags.FindIndex(s => global::KStruct.Core.RebarTagPlacement.ResolveSide(s.FamilyName, s.Name, 0) > 0);
            int leftIdx = _rebarTags.FindIndex(s => global::KStruct.Core.RebarTagPlacement.ResolveSide(s.FamilyName, s.Name, 0) < 0);
            if (_cbRightTag.Items.Count > 0) _cbRightTag.SelectedIndex = rightIdx >= 0 ? rightIdx : 0;
            if (_cbLeftTag.Items.Count > 0) _cbLeftTag.SelectedIndex = leftIdx >= 0 ? leftIdx : 0;

            UpdateSuggestedViewName();
        }

        private List<Floor> GetSelectedFloors()
        {
            if (_rbUsePicked.IsChecked == true && _pickedFloorIds.Count > 0)
            {
                var set = new HashSet<long>(_pickedFloorIds.Select(i => i.Value));
                return _allFloors.Where(f => set.Contains(f.Id.Value)).ToList();
            }
            if (_cbLevel.SelectedItem is Level lvl)
            {
                return SlabLongSectionBuilder.CollectFloorsForLevelIncludingAdjacentSteps(_doc, _allFloors, lvl);
            }
            return new List<Floor>();
        }

        private void UpdateSuggestedViewName()
        {
            var floors = GetSelectedFloors();
            string suffix = string.Empty;
            if (_rbUseLevel.IsChecked == true && _cbLevel.SelectedItem is Level lvl)
                suffix = " " + lvl.Name.ToUpperInvariant();
            else if (floors.Count > 0 && floors[0].LevelId != ElementId.InvalidElementId)
                suffix = " " + ((_doc.GetElement(floors[0].LevelId) as Level)?.Name?.ToUpperInvariant() ?? "");

            _tbViewName.Text = "MẶT CẮT THÉP SÀN" + suffix;
        }

        private void OnLeagueOrLevelChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressRefresh) return;
            _suppressRefresh = true;
            UpdateSuggestedViewName();
            _suppressRefresh = false;
            RefreshPreview();
        }

        private void OnTemplateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressRefresh) return;
            if (_cbTemplate.SelectedIndex > 0 && _cbTemplate.SelectedIndex - 1 < _templates.Count)
            {
                var tpl = _templates[_cbTemplate.SelectedIndex - 1];
                if (tpl.Scale > 0 && _cbScale.Items.Contains(tpl.Scale))
                {
                    _suppressRefresh = true;
                    _cbScale.SelectedItem = tpl.Scale;
                    _suppressRefresh = false;
                }
            }
            RefreshPreview();
        }

        private void OnAnyOptionChanged(object sender, RoutedEventArgs e)
        {
            if (!_suppressRefresh) RefreshPreview();
        }

        private void RefreshPreview()
        {
            var floors = GetSelectedFloors();
            int scale = _cbScale.SelectedItem is int sc ? sc : 50;
            double.TryParse(_tbOffsetMm.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double offMm);

            var planOpts = new SlabLongSectionPlanOptions
            {
                ViewScale = scale,
                FlipDirection = _chkFlipDir.IsChecked == true,
                PerpendicularOffsetMm = offMm,
                CreateGridDimensions = _chkGridDims.IsChecked == true,
                GridDimensionsBothTopAndBottom = _chkGridBothSides.IsChecked == true,
                CreateStepDimensions = _chkStepDims.IsChecked == true,
                CreateSpotElevations = _chkSpots.IsChecked == true,
                CreateRebarTags = _chkRebarTags.IsChecked == true
            };

            var plan = SlabLongSectionBuilder.BuildPreviewPlanFromModel(_doc, floors, planOpts);
            if (plan != null && plan.Segments.Count > 0)
            {
                double lenM = (plan.Segments.Max(s => s.MaxUMm) - plan.Segments.Min(s => s.MinUMm)) / 1000.0;
                int stepCount = plan.StepDims.Count(d => d.IsStepTransition);
                string dirLabel = Math.Abs(plan.Axis.RightDirXY.X) >= Math.Abs(plan.Axis.RightDirXY.Y) ? "Phương X" : "Phương Y";
                _txtSummary.Text =
                    $"Cắt {plan.Segments.Count}/{floors.Count} sàn · Cạnh dài {dirLabel} ({lenM:0.00} m) · " +
                    $"{plan.Grids.Count} trục · {stepCount} vị trí giật cấp · {plan.SpotElevations.Count} cao độ · {plan.RebarTags.Count} tag thép";
            }
            else
            {
                _txtSummary.Text = "Không có sàn nào cắt qua tuyến mặt cắt hiện tại.";
            }

            SlabLongSectionPreviewRenderer.Render(_previewCanvas, new SlabLongSectionPreviewInput
            {
                ViewTitle = _tbViewName.Text,
                DetailViewTypeName = (_cbDetailType.SelectedItem as ViewFamilyType)?.Name ?? "Detail",
                ViewTemplateName = _cbTemplate.SelectedIndex > 0 ? (_cbTemplate.SelectedItem as string) : "",
                ViewScale = scale,
                IsDark = _chkDarkPreview.IsChecked == true,
                Plan = plan
            });
        }

        private void OnCreateClicked(object sender, RoutedEventArgs e)
        {
            var floors = GetSelectedFloors();
            if (floors.Count == 0)
            {
                MessageBox.Show(this, "Vui lòng chọn Tầng có sàn hoặc chọn trực tiếp sàn trên mô hình.", "KStruct", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int scale = _cbScale.SelectedItem is int sc ? sc : 50;
            double.TryParse(_tbOffsetMm.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double offMm);

            ElementId tplId = (_cbTemplate.SelectedIndex > 0 && _cbTemplate.SelectedIndex - 1 < _templates.Count)
                ? _templates[_cbTemplate.SelectedIndex - 1].Id
                : ElementId.InvalidElementId;

            ConfirmedOptions = new SlabLongSectionExecutionOptions
            {
                TargetFloorIds = floors.Select(f => f.Id).ToList(),
                DetailViewFamilyTypeId = (_cbDetailType.SelectedItem as ViewFamilyType)?.Id ?? ElementId.InvalidElementId,
                ViewTemplateId = tplId,
                ViewScale = scale,
                DesiredViewName = _tbViewName.Text,
                FlipDirection = _chkFlipDir.IsChecked == true,
                PerpendicularOffsetMm = offMm,
                CreateGridDimensions = _chkGridDims.IsChecked == true,
                GridDimensionsBothTopAndBottom = _chkGridBothSides.IsChecked == true,
                CreateStepDimensions = _chkStepDims.IsChecked == true,
                LinearDimensionTypeId = (_cbDimType.SelectedItem as DimensionType)?.Id ?? ElementId.InvalidElementId,
                CreateSpotElevations = _chkSpots.IsChecked == true,
                SpotElevationTypeId = (_cbSpotType.SelectedItem as SpotDimensionType)?.Id ?? ElementId.InvalidElementId,
                CreateRebarTags = _chkRebarTags.IsChecked == true,
                LeftRebarTagTypeId = (_cbLeftTag.SelectedItem as TagSymbolItem)?.Symbol?.Id ?? ElementId.InvalidElementId,
                RightRebarTagTypeId = (_cbRightTag.SelectedItem as TagSymbolItem)?.Symbol?.Id ?? ElementId.InvalidElementId,
                OpenViewWhenDone = _chkOpenView.IsChecked == true
            };

            DialogResult = true;
            Close();
        }

        private static GroupBox MakeGroup(string header) => new GroupBox
        {
            Header = header,
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 8),
            FontWeight = FontWeights.SemiBold
        };

        private static WpfGrid MakeTwoColFormGrid(int rows)
        {
            var g = new WpfGrid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < rows; i++)
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            return g;
        }

        private static void AddFormRow(WpfGrid grid, int row, string label, FrameworkElement control)
        {
            var lbl = MakeLabel(label, 0);
            WpfGrid.SetRow(lbl, row);
            control.Margin = new Thickness(0, 2, 0, 2);
            if (control is System.Windows.Controls.Control ctrl) ctrl.FontWeight = FontWeights.Normal;
            WpfGrid.SetRow(control, row);
            WpfGrid.SetColumn(control, 1);
            grid.Children.Add(lbl);
            grid.Children.Add(control);
        }

        private static TextBlock MakeLabel(string text, int col)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 6, 2)
            };
            WpfGrid.SetColumn(tb, col);
            return tb;
        }

        private sealed class TagSymbolItem
        {
            public FamilySymbol Symbol { get; set; }
            public string Label { get; set; }
        }
    }
}
