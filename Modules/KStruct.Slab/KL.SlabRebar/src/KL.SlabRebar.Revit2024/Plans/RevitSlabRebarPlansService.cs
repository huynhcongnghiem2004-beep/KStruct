using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.DB.Structure;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Plans;
using KL.SlabRebar.Core.Units;
using KL.SlabRebar.Revit2024.Geometry;
using KL.SlabRebar.Revit2024.Rebar;

namespace KL.SlabRebar.Revit2024.Plans
{
    public sealed class RevitSlabRebarPlansService
    {
        private readonly Document _doc;
        private static readonly Guid RebarOwnershipGuid = new Guid(OwnershipMetadata.SchemaGuid);
        private static readonly Guid DrawingOwnershipGuid = new Guid("9A3C7E21-5B4D-4F18-8E92-1C6A4D7F5002");

        public RevitSlabRebarPlansService(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
        }

        private const string DistributionFamilyBot = "BS_TSLD-Solid Line";
        private const string DistributionFamilyBotFallback = "BS_TSLD-Nét Liền";
        private const string DistributionFamilyTop = "BS_Symbol Top Bar Solid Line";
        private const string DistributionFamilyTopFallback = "BS_TSLD-Dashed Line";

        private FamilySymbol FindDistributionSymbol(IReadOnlyList<FamilySymbol> detailSymbols, bool isTopOrHat, out string expectedName)
        {
            expectedName = isTopOrHat ? DistributionFamilyTop : DistributionFamilyBot;
            string fallbackName = isTopOrHat ? DistributionFamilyTopFallback : DistributionFamilyBotFallback;
            return detailSymbols
                .Where(s => string.Equals(s.FamilyName, isTopOrHat ? DistributionFamilyTop : DistributionFamilyBot, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => string.Equals(s.Name, isTopOrHat ? DistributionFamilyTop : DistributionFamilyBot, StringComparison.OrdinalIgnoreCase))
                .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()
                ?? detailSymbols
                    .Where(s => string.Equals(s.FamilyName, fallbackName, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(s => string.Equals(s.Name, fallbackName, StringComparison.OrdinalIgnoreCase))
                    .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
        }

        private IEnumerable<ViewFamilyType> GetPlanViewTypes()
        {
            return new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .Where(t => t.ViewFamily == ViewFamily.StructuralPlan || t.ViewFamily == ViewFamily.FloorPlan)
                .OrderBy(t => t.ViewFamily == ViewFamily.StructuralPlan ? 0 : 1)
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase);
        }

        private static string PlanViewTypeLabel(ViewFamilyType type) => type.ViewFamily + " : " + type.Name;

        public List<string> GetPlanViewTypeNames() => GetPlanViewTypes().Select(PlanViewTypeLabel).ToList();

        public List<string> GetViewTemplateNames()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(v => v.IsTemplate)
                .Select(v => v.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetRebarTagTypeNames()
        {
            return new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Select(s => s.FamilyName + " : " + s.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetMraTypeNames()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(MultiReferenceAnnotationType))
                .Cast<MultiReferenceAnnotationType>()
                .Select(t => t.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetDimensionTypeNames()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(DimensionType))
                .Cast<DimensionType>()
                .Where(t => t.StyleType == DimensionStyleType.Linear)
                .Select(t => t.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetTitleBlockNames()
        {
            return new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Select(s => s.FamilyName + " : " + s.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<(string LevelUniqueId, string LevelName, int RebarSetCount)> GetLevelsWithSlabRebar()
        {
            var items = ScanExistingSlabRebar();
            return items
                .GroupBy(i => new { i.LevelUniqueId, i.LevelName })
                .Select(g => (g.Key.LevelUniqueId, g.Key.LevelName, g.Count()))
                .OrderBy(x => x.LevelName)
                .ToList();
        }

        public (List<SlabOpeningRectDto> Openings, List<SlabElevationSpotDto> Spots) ScanOpeningsAndSpots()
        {
            var openings = new List<SlabOpeningRectDto>();
            var spots = new List<SlabElevationSpotDto>();
            var reader = new RevitSlabGeometryReader(_doc);

            var hostIds = new FilteredElementCollector(_doc)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                .Select(r => r.GetHostId())
                .Distinct()
                .ToList();

            foreach (var hid in hostIds)
            {
                var floor = _doc.GetElement(hid) as Floor;
                if (floor == null) continue;
                var level = _doc.GetElement(floor.LevelId) as Level;
                string lvlUid = level != null ? level.UniqueId : string.Empty;

                var dto = reader.ReadSlab(floor.UniqueId);
                foreach (var hole in dto.InnerLoops ?? new List<PolygonLoop>())
                {
                    if (hole.Vertices == null || hole.Vertices.Count < 3) continue;
                    var b = Polygon2DMath.GetBounds(hole.Vertices);
                    openings.Add(new SlabOpeningRectDto
                    {
                        HostUniqueId = floor.UniqueId,
                        LevelUniqueId = lvlUid,
                        MinXYMm = new Point2D(b.MinX, b.MinY),
                        MaxXYMm = new Point2D(b.MaxX, b.MaxY)
                    });
                }

                if (dto.OuterLoops != null && dto.OuterLoops.Count > 0)
                {
                    var centroid = Polygon2DMath.Centroid(dto.OuterLoops[0].Vertices);
                    double topZMm = dto.LocalFrame.Origin.Z + dto.ThicknessMm;
                    var fBb = floor.get_BoundingBox(null);
                    if (fBb != null) topZMm = UnitConverter.FeetToMm(fBb.Max.Z);

                    spots.Add(new SlabElevationSpotDto
                    {
                        HostUniqueId = floor.UniqueId,
                        LevelUniqueId = lvlUid,
                        SpotPointXYMm = centroid,
                        TopZMm = topZMm
                    });
                }
            }

            return (openings, spots);
        }

        public List<ExistingSlabRebarItem> ScanExistingSlabRebar()
        {
            var items = new List<ExistingSlabRebarItem>();
            var rebarSchema = Schema.Lookup(RebarOwnershipGuid);
            var detectedShapes = ProjectRebarShapeScanner.Scan(_doc);

            var rebars = new FilteredElementCollector(_doc)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                .ToList();

            foreach (var rb in rebars)
            {
                var host = _doc.GetElement(rb.GetHostId()) as Floor;
                if (host == null) continue;

                var level = _doc.GetElement(host.LevelId) as Level;
                var thickParam = host.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM);
                double thickMm = thickParam != null ? UnitConverter.FeetToMm(thickParam.AsDouble()) : 0;

                double slabBottomZMm = level != null ? UnitConverter.FeetToMm(level.Elevation) - thickMm : 0;
                double slabMaxSpanMm = 0;
                var hostBb = host.get_BoundingBox(null);
                if (hostBb != null)
                {
                    slabBottomZMm = UnitConverter.FeetToMm(hostBb.Min.Z);
                    slabMaxSpanMm = Math.Max(
                        UnitConverter.FeetToMm(hostBb.Max.X - hostBb.Min.X),
                        UnitConverter.FeetToMm(hostBb.Max.Y - hostBb.Min.Y));
                }

                var rbBb = rb.get_BoundingBox(null);
                double centerZMm = rbBb != null ? UnitConverter.FeetToMm((rbBb.Min.Z + rbBb.Max.Z) * 0.5) : slabBottomZMm + thickMm * 0.5;
                var midPt = rbBb != null
                    ? new Point2D(UnitConverter.FeetToMm((rbBb.Min.X + rbBb.Max.X) * 0.5), UnitConverter.FeetToMm((rbBb.Min.Y + rbBb.Max.Y) * 0.5))
                    : new Point2D(0, 0);

                var barType = _doc.GetElement(rb.GetTypeId()) as RebarBarType;
                double diaMm = barType != null ? UnitConverter.FeetToMm(barType.BarNominalDiameter) : 10.0;
                double spacingMm = rb.Quantity > 1 && rb.MaxSpacing > 0 ? UnitConverter.FeetToMm(rb.MaxSpacing) : 0;

                var shapeElem = _doc.GetElement(rb.GetShapeId()) as RebarShape;
                string shapeName = shapeElem != null ? shapeElem.Name : string.Empty;
                bool isHatShape = !string.IsNullOrEmpty(shapeName) &&
                                  (string.Equals(shapeName, detectedShapes.HatTwoLegs90, StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(shapeName, detectedShapes.HatOneLeg90, StringComparison.OrdinalIgnoreCase));
                bool isHook180 = !string.IsNullOrEmpty(shapeName) &&
                                 string.Equals(shapeName, detectedShapes.StraightHook180Both, StringComparison.OrdinalIgnoreCase);

                string rebarNum = rb.get_Parameter(BuiltInParameter.REBAR_NUMBER)?.AsString() ?? string.Empty;
                string layerParam = rb.LookupParameter("KStruct_Layer")?.AsString()
                                    ?? rb.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString()
                                    ?? string.Empty;

                // Extract exact representative bar curve and distribution span
                var barDirXY = new Vector2D(1, 0);
                Point2D repStart = midPt, repEnd = midPt, repMid = midPt;
                Point2D distStart = midPt, distEnd = midPt;
                double mainLenMm = 0;
                bool hasVertLeg = false;

                try
                {
                    if (!rb.IsRebarFreeForm())
                    {
                        var baseCurves = rb.GetCenterlineCurves(false, false, false, MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                        if (baseCurves != null && baseCurves.Count > 0)
                        {
                            double minCz = baseCurves.Min(c => Math.Min(c.GetEndPoint(0).Z, c.GetEndPoint(1).Z));
                            double maxCz = baseCurves.Max(c => Math.Max(c.GetEndPoint(0).Z, c.GetEndPoint(1).Z));
                            if (UnitConverter.FeetToMm(maxCz - minCz) > 18.0)
                                hasVertLeg = true;

                            Curve mainCurve = baseCurves
                                .OrderByDescending(c =>
                                {
                                    var d = c.GetEndPoint(1) - c.GetEndPoint(0);
                                    return Math.Sqrt(d.X * d.X + d.Y * d.Y);
                                })
                                .FirstOrDefault();

                            if (mainCurve != null)
                            {
                                mainLenMm = UnitConverter.FeetToMm(mainCurve.Length);
                                int count = Math.Max(1, rb.NumberOfBarPositions);
                                int midIdx = (count - 1) / 2;
                                var accessor = rb.GetShapeDrivenAccessor();

                                Transform midTf = (accessor != null && count > 1) ? accessor.GetBarPositionTransform(midIdx) : Transform.Identity;
                                Curve midCurve = mainCurve.CreateTransformed(midTf);
                                XYZ sPt = midCurve.GetEndPoint(0);
                                XYZ ePt = midCurve.GetEndPoint(1);
                                XYZ mPt = midCurve.Evaluate(0.5, true);

                                repStart = new Point2D(UnitConverter.FeetToMm(sPt.X), UnitConverter.FeetToMm(sPt.Y));
                                repEnd = new Point2D(UnitConverter.FeetToMm(ePt.X), UnitConverter.FeetToMm(ePt.Y));
                                repMid = new Point2D(UnitConverter.FeetToMm(mPt.X), UnitConverter.FeetToMm(mPt.Y));

                                var rawDir = repEnd - repStart;
                                if (rawDir.Length > 1e-3) barDirXY = rawDir.Normalize();

                                if (accessor != null && count > 1)
                                {
                                    XYZ firstMid = mainCurve.CreateTransformed(accessor.GetBarPositionTransform(0)).Evaluate(0.5, true);
                                    XYZ lastMid = mainCurve.CreateTransformed(accessor.GetBarPositionTransform(count - 1)).Evaluate(0.5, true);
                                    distStart = new Point2D(UnitConverter.FeetToMm(firstMid.X), UnitConverter.FeetToMm(firstMid.Y));
                                    distEnd = new Point2D(UnitConverter.FeetToMm(lastMid.X), UnitConverter.FeetToMm(lastMid.Y));
                                }
                            }
                        }
                    }
                }
                catch { /* fallback to bounding box centers */ }

                LayerRole? managedRole = null;
                if (rebarSchema != null)
                {
                    var entity = rb.GetEntity(rebarSchema);
                    if (entity != null && entity.IsValid() && entity.Get<bool>("PluginManaged"))
                    {
                        if (Enum.TryParse(entity.Get<string>("Role"), out LayerRole parsed))
                            managedRole = parsed;
                    }
                }

                string markSuffix = !string.IsNullOrWhiteSpace(rebarNum) ? $" ({rebarNum})" : string.Empty;
                string label = spacingMm > 0
                    ? $"Ø{diaMm:0}a{spacingMm:0}{markSuffix}"
                    : $"Ø{diaMm:0}{markSuffix}";

                items.Add(new ExistingSlabRebarItem
                {
                    ElementUniqueId = rb.UniqueId,
                    HostUniqueId = host.UniqueId,
                    LevelUniqueId = level != null ? level.UniqueId : string.Empty,
                    LevelName = level != null ? level.Name : "Unknown",
                    SlabBottomZMm = slabBottomZMm,
                    SlabThicknessMm = thickMm,
                    BarCenterZMm = centerZMm,
                    BarLengthMm = mainLenMm,
                    SlabMaxSpanMm = slabMaxSpanMm,
                    DiameterMm = diaMm,
                    SpacingMm = spacingMm,
                    Quantity = rb.Quantity,
                    RebarNumber = rebarNum,
                    RebarShapeName = shapeName,
                    LayerParamText = layerParam,
                    HasVerticalLegDown = hasVertLeg,
                    IsHatShape = isHatShape,
                    HasEndHook180 = isHook180,
                    ManagedRole = managedRole,
                    BarDirectionXY = barDirXY,
                    RepresentativeStartXYMm = repStart,
                    RepresentativeEndXYMm = repEnd,
                    RepresentativeMidXYMm = repMid,
                    DistributionStartXYMm = distStart,
                    DistributionEndXYMm = distEnd,
                    MidPointXYMm = repMid,
                    LabelText = label
                });
            }

            return items;
        }

        public HashSet<string> GetExistingManagedViewKeys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null) return keys;

            var views = new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v => !v.IsTemplate);
            foreach (var v in views)
            {
                var entity = v.GetEntity(schema);
                if (entity != null && entity.IsValid() && entity.Get<bool>("PluginManaged"))
                {
                    string key = entity.Get<string>("OwnershipKey");
                    if (!string.IsNullOrEmpty(key)) keys.Add(key);
                }
            }
            return keys;
        }

        /// <summary>
        /// Resolves target managed view OwnershipKeys for 1-click update:
        /// - If activeView is a managed slab rebar ViewPlan => returns just that view's key.
        /// - If activeView is a ViewSheet containing managed slab rebar ViewPlans => returns those views' keys.
        /// - Otherwise => returns all existing managed slab rebar ViewPlan keys in the document.
        /// </summary>
        public HashSet<string> ResolveTargetManagedViewKeysForUpdate(View activeView, out string scopeDescription)
        {
            var allKeys = GetExistingManagedViewKeys();
            scopeDescription = "toàn bộ dự án";
            if (allKeys.Count == 0 || activeView == null)
                return allKeys;

            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null)
                return allKeys;

            if (activeView is ViewPlan activePlan && !activePlan.IsTemplate)
            {
                var ent = activePlan.GetEntity(schema);
                if (ent != null && ent.IsValid() && ent.Get<bool>("PluginManaged"))
                {
                    string key = ent.Get<string>("OwnershipKey");
                    if (!string.IsNullOrEmpty(key) && allKeys.Contains(key))
                    {
                        scopeDescription = $"view đang mở '{activePlan.Name}'";
                        return new HashSet<string>(StringComparer.Ordinal) { key };
                    }
                }
            }
            else if (activeView is ViewSheet activeSheet)
            {
                var sheetKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var vpId in activeSheet.GetAllViewports())
                {
                    var vp = _doc.GetElement(vpId) as Viewport;
                    var vpView = vp != null ? _doc.GetElement(vp.ViewId) as ViewPlan : null;
                    if (vpView == null || vpView.IsTemplate) continue;
                    var ent = vpView.GetEntity(schema);
                    if (ent != null && ent.IsValid() && ent.Get<bool>("PluginManaged"))
                    {
                        string key = ent.Get<string>("OwnershipKey");
                        if (!string.IsNullOrEmpty(key) && allKeys.Contains(key))
                            sheetKeys.Add(key);
                    }
                }
                if (sheetKeys.Count > 0)
                {
                    scopeDescription = $"sheet đang mở '{activeSheet.SheetNumber} - {activeSheet.Name}' ({sheetKeys.Count} view)";
                    return sheetKeys;
                }
            }

            return allKeys;
        }

        public SlabRebarPlansExecutionReport Execute(
            SlabRebarPlansPreview preview,
            SlabRebarPlansOptions options,
            Action<double, string> onProgress = null,
            CancellationToken cancelToken = default)
        {
            var report = new SlabRebarPlansExecutionReport();
            if (preview == null || preview.Views.Count == 0)
            {
                report.Warnings.Add("Không có mặt bằng nào để tạo.");
                report.Success = true;
                return report;
            }

            bool hasSelectedViewType = !string.IsNullOrWhiteSpace(options.PlanViewTypeName);
            var structuralPlanType = GetPlanViewTypes().FirstOrDefault(t =>
                !hasSelectedViewType || PlanViewTypeLabel(t) == options.PlanViewTypeName);
            var detailComponentSymbols = options.DrawDistributionArrowsAndDot && !options.UseMultiReferenceAnnotation
                ? new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_DetailComponents)
                    .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>().ToList()
                : new List<FamilySymbol>();
            bool warnedBotFallback = false;
            bool warnedTopFallback = false;

            if (structuralPlanType == null)
            {
                report.Errors.Add(hasSelectedViewType
                    ? $"Không tìm thấy View Type '{options.PlanViewTypeName}' trong dự án."
                    : "Dự án chưa có ViewFamilyType Structural Plan / Floor Plan.");
                return report;
            }

            var viewTemplate = string.IsNullOrWhiteSpace(options.ViewTemplateName)
                ? null
                : new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .FirstOrDefault(v => v.IsTemplate && v.Name == options.ViewTemplateName);

            var allRebarTagSymbols = new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .ToList();
            FamilySymbol tagSymbol = null;
            if (string.IsNullOrWhiteSpace(options.TagTypeName))
            {
                tagSymbol = allRebarTagSymbols.FirstOrDefault();
            }
            else
            {
                string targetTag = options.TagTypeName.Trim();
                tagSymbol = allRebarTagSymbols.FirstOrDefault(s =>
                    string.Equals((s.FamilyName + " : " + s.Name).Trim(), targetTag, StringComparison.OrdinalIgnoreCase))
                    ?? allRebarTagSymbols.FirstOrDefault(s =>
                        string.Equals((s.Name ?? string.Empty).Trim(), targetTag, StringComparison.OrdinalIgnoreCase));
                if (tagSymbol == null)
                {
                    report.Warnings.Add($"Không tìm thấy Rebar Tag Type '{options.TagTypeName}' trong dự án; dùng tag mặc định.");
                    tagSymbol = allRebarTagSymbols.FirstOrDefault();
                }
            }

            var mraType = string.IsNullOrWhiteSpace(options.MraTypeName)
                ? null
                : new FilteredElementCollector(_doc).OfClass(typeof(MultiReferenceAnnotationType)).Cast<MultiReferenceAnnotationType>()
                    .FirstOrDefault(t => t.Name == options.MraTypeName);

            var dimType = string.IsNullOrWhiteSpace(options.DimensionTypeName)
                ? null
                : new FilteredElementCollector(_doc).OfClass(typeof(DimensionType)).Cast<DimensionType>()
                    .FirstOrDefault(t => t.StyleType == DimensionStyleType.Linear && t.Name == options.DimensionTypeName);

            var gridDimSettings = new GridDimensionSettings
            {
                FirstOffsetPaperMm = options.GridDimFirstOffsetPaperMm,
                TierGapPaperMm = options.GridDimTierGapPaperMm,
                AllFourSides = options.DimensionAllFourSides
            };

            var titleBlock = string.IsNullOrWhiteSpace(options.TitleBlockName)
                ? new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>().FirstOrDefault()
                : new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                    .FirstOrDefault(s => (s.FamilyName + " : " + s.Name) == options.TitleBlockName);

            ElementId dashedPatternId = FindDashedLinePatternId();
            ElementId solidBlackFillId = FindSolidBlackFillRegionTypeId();

            var allModelRebarIds = new FilteredElementCollector(_doc)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .WhereElementIsNotElementType()
                .ToElementIds()
                .ToList();

            using (var tg = new TransactionGroup(_doc, "KL Slab Rebar Plans"))
            {
                tg.Start();
                try
                {
                    int total = preview.Views.Count;
                    int idx = 0;
                    var createdViewsByKey = new Dictionary<string, ViewPlan>(StringComparer.Ordinal);

                    using (var tx = new Transaction(_doc, "Create/Update Slab Rebar Plans"))
                    {
                        tx.Start();
                        if (tagSymbol != null && !tagSymbol.IsActive) tagSymbol.Activate();
                        if (titleBlock != null && !titleBlock.IsActive) titleBlock.Activate();

                        foreach (var pv in preview.Views)
                        {
                            if (cancelToken.IsCancellationRequested)
                            {
                                tx.RollBack();
                                tg.RollBack();
                                report.Cancelled = true;
                                return report;
                            }

                            idx++;
                            onProgress?.Invoke(idx * 85.0 / total, $"Đang dựng: {pv.ViewName}");

                            var level = _doc.GetElement(pv.LevelUniqueId) as Level;
                            if (level == null)
                            {
                                report.Warnings.Add($"Không tìm thấy tầng cho '{pv.ViewName}'.");
                                continue;
                            }

                            // 1. Find existing managed view or create new Structural Plan (idempotent).
                            ViewPlan planView = FindManagedViewByKey(pv.OwnershipKey, level, pv.ViewName);
                            bool isNew = planView == null;
                            if (isNew)
                            {
                                if (options.UpdateExistingOnly)
                                    continue;

                                planView = ViewPlan.Create(_doc, structuralPlanType.Id, level.Id);
                                planView.Name = EnsureUniqueViewName(pv.ViewName);
                                TagManagedElement(planView, pv.OwnershipKey);
                                report.CreatedViews++;
                            }
                            else
                            {
                                if (hasSelectedViewType && planView.GetTypeId() != structuralPlanType.Id)
                                {
                                    if (!planView.IsValidType(structuralPlanType.Id))
                                        throw new InvalidOperationException($"Không thể áp dụng View Type '{options.PlanViewTypeName}' cho '{planView.Name}'.");
                                    var replacementId = planView.ChangeTypeId(structuralPlanType.Id);
                                    if (replacementId != ElementId.InvalidElementId)
                                    {
                                        planView = (ViewPlan)_doc.GetElement(replacementId);
                                        TagManagedElement(planView, pv.OwnershipKey);
                                    }
                                }
                                var activeTagTargetUids = new HashSet<string>(
                                    pv.TagPlacements.Select(t => t.TargetElementId).Where(id => !string.IsNullOrEmpty(id)),
                                    StringComparer.Ordinal);
                                DeleteManaged2DHelpersInView(
                                    planView,
                                    pv.OwnershipKey,
                                    deleteManagedTagsToo: options.RebuildManagedTags || !options.PreserveManualAnnotations,
                                    validTagTargetRebarUids: activeTagTargetUids);
                                report.UpdatedViews++;
                            }
                            createdViewsByKey[pv.OwnershipKey] = planView;

                            // 2. Apply View Template, Scale, DetailLevel, Crop Region, View Range.
                            if (viewTemplate != null)
                            {
                                if (planView.IsValidViewTemplate(viewTemplate.Id))
                                    planView.ViewTemplateId = viewTemplate.Id;
                                else
                                    report.Warnings.Add($"Template '{viewTemplate.Name}' không tương thích với '{planView.Name}'.");
                            }
                            try { planView.Scale = options.ViewScale; } catch { }
                            try { planView.DetailLevel = ViewDetailLevel.Medium; } catch { }

                            double cropMarginMm = options.CreateDimensions
                                ? Math.Max(options.CropMarginMm, GridDimensionPlanner.RequiredCropMarginMm(options.ViewScale, gridDimSettings))
                                : options.CropMarginMm;
                            var slabBoundsMm = ApplyCropAndViewRange(planView, pv, cropMarginMm);

                            // 3. STRICT LAYER ISOLATION + Graphic Overrides (Magenta Dashed for TOP, Solid Blue for BOT).
                            var barStyleOgs = IsolateAndStyleLayerRebars(
                                planView,
                                pv,
                                allModelRebarIds,
                                dashedPatternId,
                                options.TopLayerDashedMagenta);

                            // 4. Rebar Set presentation mode (Middle = 1 representative bar, display-only!).
                            ApplyRebarPresentationMode(planView, pv.RebarItems, options.DisplayMode);

                            // 5. 2D Distribution Arrow + Intersection Dot (•) + 2D End Folds + Opening Crosses + Grid Dims + Spot Elevations.
                            Action<Element> markHelper = el => TagManagedElement(el, pv.OwnershipKey + "|2DHELPER");

                            if (options.DrawDistributionArrowsAndDot && !options.UseMultiReferenceAnnotation)
                            {
                                bool isTopOrHat = pv.Layer == SlabPlanLayer.Top || pv.Layer == SlabPlanLayer.Hat;
                                string expectedFamily;
                                var distributionSymbol = FindDistributionSymbol(detailComponentSymbols, isTopOrHat, out expectedFamily);

                                foreach (var rbItem in pv.RebarItems)
                                {
                                    if (rbItem.Quantity > 1)
                                    {
                                        string placementError = null;
                                        bool placed = distributionSymbol != null &&
                                            SlabPlan2DAnnotator.TryPlaceDistributionFamily(
                                                _doc, planView, rbItem, distributionSymbol, markHelper, out placementError);
                                        if (placed)
                                            report.CreatedDistributionSymbols++;
                                        else
                                        {
                                            bool alreadyWarned = isTopOrHat ? warnedTopFallback : warnedBotFallback;
                                            if (!alreadyWarned)
                                            {
                                                report.Warnings.Add(distributionSymbol == null
                                                    ? $"Chưa nạp family '{expectedFamily}'; bỏ qua vẽ Detail Line thay thế."
                                                    : $"Không đặt được family '{expectedFamily}': {placementError} Bỏ qua vẽ Detail Line thay thế.");
                                                if (isTopOrHat) warnedTopFallback = true;
                                                else warnedBotFallback = true;
                                            }
                                        }
                                    }
                                }
                            }

                            if (options.DrawOpeningCrossLines && pv.OpeningRects.Count > 0)
                            {
                                report.CreatedOpeningCrosses += SlabPlan2DAnnotator.DrawOpeningCrossLines(
                                    _doc, planView, pv.OpeningRects, dashedPatternId, markHelper);
                            }

                            if (options.CreateDimensions)
                            {
                                _doc.Regenerate();
                                report.CreatedDimensions += SlabPlan2DAnnotator.CreateGridDimensions(
                                    _doc, planView, slabBoundsMm, dimType, gridDimSettings, markHelper, report.Warnings);
                            }

                            if (options.PlaceSlabSpotElevations && pv.ElevationSpots.Count > 0)
                            {
                                report.CreatedSpotElevations += SlabPlan2DAnnotator.PlaceFloorSpotElevations(
                                    _doc, planView, pv.ElevationSpots, markHelper);
                            }

                            // 6. Rebar Tags (oriented parallel to rebar, tucked into 4-quadrant bar × distribution cross, no leader).
                            if (options.CreateTags)
                            {
                                var alreadyTaggedIds = GetAlreadyTaggedRebarIdsInView(planView);
                                if (!isNew && options.PreserveManualAnnotations && !options.RebuildManagedTags)
                                    report.PreservedManualTags += alreadyTaggedIds.Count;

                                var newlyCreatedTags = new List<(IndependentTag Tag, ExistingSlabRebarItem Item, bool IsVertical)>();

                                foreach (var tp in pv.TagPlacements)
                                {
                                    var rb = _doc.GetElement(tp.TargetElementId) as Autodesk.Revit.DB.Structure.Rebar;
                                    if (rb == null) continue;
                                    if (alreadyTaggedIds.Contains(rb.Id))
                                    {
                                        // Keep existing tag position, but sync tag type if the user picked a new one in settings.
                                        if (tagSymbol != null)
                                            SyncManagedTagTypeInView(planView, rb.Id, tagSymbol.Id, pv.OwnershipKey);
                                        continue;
                                    }

                                    if (options.UseMultiReferenceAnnotation && mraType != null && rb.Quantity > 1)
                                    {
                                        try
                                        {
                                            var distVec = pv.RebarItems.FirstOrDefault(x => x.ElementUniqueId == rb.UniqueId);
                                            XYZ dimDir = (distVec != null && Math.Abs(distVec.BarDirectionXY.X) > Math.Abs(distVec.BarDirectionXY.Y))
                                                ? XYZ.BasisY
                                                : XYZ.BasisX;
                                            var pt = new XYZ(UnitConverter.MmToFeet(tp.PlacedViewMm.X), UnitConverter.MmToFeet(tp.PlacedViewMm.Y), level.Elevation);
                                            var mraOpts = new MultiReferenceAnnotationOptions(mraType)
                                            {
                                                DimensionLineOrigin = pt,
                                                DimensionLineDirection = dimDir,
                                                DimensionPlaneNormal = XYZ.BasisZ,
                                                TagHeadPosition = pt
                                            };
                                            mraOpts.SetElementsToDimension(new List<ElementId> { rb.Id });
                                            var mra = MultiReferenceAnnotation.Create(_doc, planView.Id, mraOpts);
                                            if (mra != null)
                                            {
                                                TagManagedElement(mra, pv.OwnershipKey + "|TAG|" + rb.UniqueId);
                                                report.CreatedTags++;
                                                continue;
                                            }
                                        }
                                        catch (Exception ex)
                                        {
                                            report.Warnings.Add($"MRA fallback về IndependentTag cho {rb.Id.Value}: {ex.Message}");
                                        }
                                    }

                                    try
                                    {
                                        var tagPt = new XYZ(UnitConverter.MmToFeet(tp.PlacedViewMm.X), UnitConverter.MmToFeet(tp.PlacedViewMm.Y), level.Elevation);
                                        var orientation = tp.IsVertical ? TagOrientation.Vertical : TagOrientation.Horizontal;
                                        var tagRef = GetTaggableRebarReference(planView, rb);
                                        IndependentTag tag;
                                        if (tagSymbol != null)
                                        {
                                            tag = IndependentTag.Create(
                                                _doc,
                                                tagSymbol.Id,
                                                planView.Id,
                                                tagRef,
                                                addLeader: false,
                                                orientation,
                                                tagPt);
                                        }
                                        else
                                        {
                                            tag = IndependentTag.Create(
                                                _doc,
                                                planView.Id,
                                                tagRef,
                                                addLeader: false,
                                                TagMode.TM_ADDBY_CATEGORY,
                                                orientation,
                                                tagPt);
                                        }
                                        if (tag != null)
                                        {
                                            TagManagedElement(tag, pv.OwnershipKey + "|TAG|" + rb.UniqueId);
                                            report.CreatedTags++;
                                            var rbItem = pv.RebarItems.FirstOrDefault(x => x.ElementUniqueId == rb.UniqueId);
                                            if (rbItem != null)
                                                newlyCreatedTags.Add((tag, rbItem, tp.IsVertical));
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        report.Warnings.Add($"Không tạo được tag cho Rebar {rb.Id.Value}: {ex.Message}");
                                    }
                                }

                                if (newlyCreatedTags.Count > 0)
                                {
                                    report.ReviewRequiredTags += AlignCreatedTagsToBarCrosses(
                                        planView, pv, newlyCreatedTags, options.ViewScale, options.TagPaperOffsetMm);
                                }
                            }
                        }

                        // 7. Create / Update Sheets & Pack Viewports cleanly within real sheet.Outline.
                        if (options.CreateSheets && titleBlock != null && preview.Sheets.Count > 0)
                        {
                            onProgress?.Invoke(92, "Đang dàn trang Sheet theo khung tên...");
                            PackSheetsWithOutline(preview, titleBlock, createdViewsByKey, report);
                        }

                        _doc.Regenerate();
                        tx.Commit();
                    }

                    tg.Assimilate();
                    report.Success = report.Errors.Count == 0;
                    onProgress?.Invoke(100, "Hoàn tất.");
                }
                catch (Exception ex)
                {
                    tg.RollBack();
                    report.Success = false;
                    report.Errors.Add($"Đã rollback do lỗi: {ex.Message}");
                }
            }

            return report;
        }

        private int AlignCreatedTagsToBarCrosses(
            ViewPlan planView,
            PlannedPlanView pv,
            IReadOnlyList<(IndependentTag Tag, ExistingSlabRebarItem Item, bool IsVertical)> createdTags,
            int viewScale,
            double paperOffsetMm)
        {
            _doc.Regenerate();

            var newTagIds = new HashSet<ElementId>(createdTags.Select(x => x.Tag.Id));
            var placedBoxesMm = new List<BoundingBox2D>();

            // Seed with any preserved/existing tags already in the view so new tags never collide with them.
            foreach (var existingTag in new FilteredElementCollector(_doc, planView.Id).OfClass(typeof(IndependentTag)).Cast<IndependentTag>())
            {
                if (newTagIds.Contains(existingTag.Id)) continue;
                var ebb = existingTag.get_BoundingBox(planView);
                if (ebb == null) continue;
                placedBoxesMm.Add(new BoundingBox2D(
                    UnitConverter.FeetToMm(ebb.Min.X),
                    UnitConverter.FeetToMm(ebb.Min.Y),
                    UnitConverter.FeetToMm(ebb.Max.X),
                    UnitConverter.FeetToMm(ebb.Max.Y)));
            }

            var barAndArrowObstacles = SlabRebarPlanBuilder.BuildBarAndArrowObstaclesMm(pv.RebarItems, viewScale);
            int reviewRequired = 0;

            foreach (var entry in createdTags)
            {
                var tag = entry.Tag;
                var bb = tag.get_BoundingBox(planView);
                double scale = Math.Max(1, viewScale);
                double actualWMm = bb != null
                    ? Math.Max(2.0 * scale, UnitConverter.FeetToMm(bb.Max.X - bb.Min.X))
                    : (entry.IsVertical ? 3.5 * scale : 13.5 * scale);
                double actualHMm = bb != null
                    ? Math.Max(2.0 * scale, UnitConverter.FeetToMm(bb.Max.Y - bb.Min.Y))
                    : (entry.IsVertical ? 13.5 * scale : 3.5 * scale);

                var bestBoxMm = SlabRebarPlanBuilder.SelectBestTagBoxMm(
                    entry.Item,
                    entry.IsVertical,
                    actualWMm,
                    actualHMm,
                    viewScale,
                    paperOffsetMm,
                    barAndArrowObstacles,
                    pv.OpeningRects,
                    placedBoxesMm,
                    out bool collided);

                if (collided) reviewRequired++;
                placedBoxesMm.Add(bestBoxMm);

                XYZ curHead = tag.TagHeadPosition;
                XYZ headOffsetFt = bb != null
                    ? new XYZ(curHead.X - (bb.Min.X + bb.Max.X) * 0.5, curHead.Y - (bb.Min.Y + bb.Max.Y) * 0.5, 0)
                    : XYZ.Zero;

                XYZ targetCenterFt = new XYZ(
                    UnitConverter.MmToFeet((bestBoxMm.MinX + bestBoxMm.MaxX) * 0.5),
                    UnitConverter.MmToFeet((bestBoxMm.MinY + bestBoxMm.MaxY) * 0.5),
                    curHead.Z);

                try
                {
                    tag.TagHeadPosition = targetCenterFt + headOffsetFt;
                }
                catch { }
            }

            return reviewRequired;
        }

        private OverrideGraphicSettings IsolateAndStyleLayerRebars(
            ViewPlan view,
            PlannedPlanView pv,
            IReadOnlyList<ElementId> allModelRebarIds,
            ElementId dashedPatternId,
            bool topDashedMagenta)
        {
            var visibleSet = new HashSet<ElementId>();
            var visibleRebars = new List<Autodesk.Revit.DB.Structure.Rebar>();
            bool hasDistributedSets = pv.RebarItems.Any(i => i.Quantity > 1);

            foreach (var item in pv.RebarItems)
            {
                // When distributed sets exist in this plan view, hide isolated 1-bar boundary slivers
                // so the 2D plan displays a clean 1:1:1 set of Representative Bar + <---•---> + Tag.
                if (hasDistributedSets && item.Quantity == 1 && item.SpacingMm <= 0)
                    continue;

                if (_doc.GetElement(item.ElementUniqueId) is Autodesk.Revit.DB.Structure.Rebar rb)
                {
                    visibleSet.Add(rb.Id);
                    visibleRebars.Add(rb);
                }
            }

            var toHide = allModelRebarIds.Where(id => !visibleSet.Contains(id)).ToList();
            if (toHide.Count > 0)
            {
                try { view.HideElements(toHide); } catch { }
            }
            if (visibleSet.Count > 0)
            {
                try { view.UnhideElements(visibleSet.ToList()); } catch { }
            }

            var ogs = new OverrideGraphicSettings();
            if (pv.Layer == SlabPlanLayer.Top || pv.Layer == SlabPlanLayer.Hat)
            {
                if (topDashedMagenta)
                {
                    ogs.SetProjectionLineColor(new Color(210, 0, 210));
                    if (dashedPatternId != ElementId.InvalidElementId)
                        ogs.SetProjectionLinePatternId(dashedPatternId);
                    ogs.SetProjectionLineWeight(3);
                }
            }
            else
            {
                // Crisp solid deep blue for Bottom layer
                ogs.SetProjectionLineColor(new Color(0, 85, 195));
                ogs.SetProjectionLineWeight(3);
            }

            foreach (var rb in visibleRebars)
            {
                try { rb.SetUnobscuredInView(view, true); } catch { }
                try { view.SetElementOverrides(rb.Id, ogs); } catch { }
            }

            return ogs;
        }

        private void PackSheetsWithOutline(
            SlabRebarPlansPreview preview,
            FamilySymbol titleBlock,
            Dictionary<string, ViewPlan> viewsByKey,
            SlabRebarPlansExecutionReport report)
        {
            foreach (var sheetPlan in preview.Sheets)
            {
                string sheetOwnershipKey = "SHEET|" + string.Join("+", sheetPlan.PlacedViewports.Select(v => v.ViewId));
                var sheet = FindManagedSheetByKey(sheetOwnershipKey);
                if (sheet == null)
                {
                    sheet = ViewSheet.Create(_doc, titleBlock.Id);
                    sheet.SheetNumber = EnsureUniqueSheetNumber(sheetPlan.SheetNumber);
                    sheet.Name = sheetPlan.SheetName;
                    TagManagedElement(sheet, sheetOwnershipKey);
                    report.CreatedSheets++;
                }

                if (!string.IsNullOrEmpty(sheet.SheetNumber) && !report.GeneratedSheetNumbers.Contains(sheet.SheetNumber))
                    report.GeneratedSheetNumbers.Add(sheet.SheetNumber);

                _doc.Regenerate();
                BoundingBoxUV outline = sheet.Outline;
                double left = outline.Min.U + UnitConverter.MmToFeet(12);
                double right = outline.Max.U - UnitConverter.MmToFeet(75); // reserve right titleblock strip
                double bottom = outline.Min.V + UnitConverter.MmToFeet(25);
                double top = outline.Max.V - UnitConverter.MmToFeet(12);
                if (right <= left) { left = outline.Min.U + UnitConverter.MmToFeet(10); right = outline.Max.U - UnitConverter.MmToFeet(10); }
                if (top <= bottom) { bottom = outline.Min.V + UnitConverter.MmToFeet(10); top = outline.Max.V - UnitConverter.MmToFeet(10); }

                var createdVps = new List<Viewport>();
                bool addedNewViewport = false;
                foreach (var vpPlan in sheetPlan.PlacedViewports)
                {
                    if (!viewsByKey.TryGetValue(vpPlan.ViewId, out var view)) continue;
                    var existingVp = new FilteredElementCollector(_doc, sheet.Id)
                        .OfClass(typeof(Viewport))
                        .Cast<Viewport>()
                        .FirstOrDefault(v => v.ViewId == view.Id);

                    if (existingVp != null)
                    {
                        createdVps.Add(existingVp);
                        continue;
                    }

                    if (Viewport.CanAddViewToSheet(_doc, sheet.Id, view.Id))
                    {
                        var mid = new XYZ((left + right) * 0.5, (bottom + top) * 0.5, 0);
                        var vp = Viewport.Create(_doc, sheet.Id, view.Id, mid);
                        if (vp != null)
                        {
                            ApplyPreferredPlanViewportType(vp);
                            createdVps.Add(vp);
                            addedNewViewport = true;
                        }
                    }
                }

                // Preserve manual viewport positions on existing sheets unless a brand-new viewport was just added.
                if (createdVps.Count == 0 || !addedNewViewport) continue;
                _doc.Regenerate();

                // Shelf-pack viewports side-by-side inside usable sheet outline and center title labels
                double gap = UnitConverter.MmToFeet(8);
                double cursorX = left;
                double cursorTopY = top;
                double rowH = 0;

                foreach (var vp in createdVps)
                {
                    CenterViewportLabel(vp);
                    _doc.Regenerate();
                    Outline box = vp.GetBoxOutline();
                    double w = Math.Max(UnitConverter.MmToFeet(20), box.MaximumPoint.X - box.MinimumPoint.X);
                    double h = Math.Max(UnitConverter.MmToFeet(20), box.MaximumPoint.Y - box.MinimumPoint.Y);

                    if (cursorX > left + 1e-4 && cursorX + w > right)
                    {
                        cursorX = left;
                        cursorTopY -= (rowH + gap);
                        rowH = 0;
                    }

                    XYZ targetCenter = new XYZ(cursorX + w * 0.5, cursorTopY - h * 0.5, 0);
                    XYZ curCenter = (box.MinimumPoint + box.MaximumPoint) * 0.5;
                    vp.SetBoxCenter(vp.GetBoxCenter() + (targetCenter - new XYZ(curCenter.X, curCenter.Y, 0)));
                    CenterViewportLabel(vp);

                    cursorX += w + gap;
                    rowH = Math.Max(rowH, h);
                }
            }
        }

        private void ApplyPreferredPlanViewportType(Viewport vp)
        {
            try
            {
                foreach (var tid in vp.GetValidTypes())
                {
                    var el = _doc.GetElement(tid);
                    if (el != null && el.Name.IndexOf("Tên view MB", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        vp.ChangeTypeId(tid);
                        return;
                    }
                }
            }
            catch { }
        }

        private static void CenterViewportLabel(Viewport vp)
        {
            try
            {
                Outline box = vp.GetBoxOutline();
                Outline lbl = vp.GetLabelOutline();
                if (box == null || lbl == null || lbl.MaximumPoint.DistanceTo(lbl.MinimumPoint) < 1e-6) return;
                double dx = (box.MinimumPoint.X + box.MaximumPoint.X) * 0.5 - (lbl.MinimumPoint.X + lbl.MaximumPoint.X) * 0.5;
                double dy = (box.MinimumPoint.Y - lbl.MaximumPoint.Y) - UnitConverter.MmToFeet(4.0);
                XYZ cur = vp.LabelOffset;
                vp.LabelOffset = new XYZ(cur.X + dx, cur.Y + dy, cur.Z);
            }
            catch { }
        }

        private BoundingBox2D ApplyCropAndViewRange(ViewPlan view, PlannedPlanView pv, double marginMm)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            double maxThicknessMm = 150.0;

            foreach (var hostUid in pv.RebarItems.Select(i => i.HostUniqueId).Distinct())
            {
                var elem = _doc.GetElement(hostUid);
                var bb = elem?.get_BoundingBox(null);
                if (bb == null) continue;
                minX = Math.Min(minX, bb.Min.X);
                minY = Math.Min(minY, bb.Min.Y);
                maxX = Math.Max(maxX, bb.Max.X);
                maxY = Math.Max(maxY, bb.Max.Y);
                maxThicknessMm = Math.Max(maxThicknessMm, UnitConverter.FeetToMm(bb.Max.Z - bb.Min.Z));
            }

            if (minX < maxX && minY < maxY)
            {
                double m = UnitConverter.MmToFeet(Math.Max(0, marginMm));
                view.CropBoxActive = true;
                view.CropBoxVisible = false;
                var crop = view.CropBox;
                crop.Min = new XYZ(minX - m, minY - m, crop.Min.Z);
                crop.Max = new XYZ(maxX + m, maxY + m, crop.Max.Z);
                view.CropBox = crop;
                try { view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE)?.Set(0); } catch { }
            }

            try
            {
                var vr = view.GetViewRange();
                vr.SetOffset(PlanViewPlane.TopClipPlane, UnitConverter.MmToFeet(400));
                vr.SetOffset(PlanViewPlane.CutPlane, UnitConverter.MmToFeet(100));
                vr.SetOffset(PlanViewPlane.BottomClipPlane, UnitConverter.MmToFeet(-(maxThicknessMm + 350)));
                vr.SetOffset(PlanViewPlane.ViewDepthPlane, UnitConverter.MmToFeet(-(maxThicknessMm + 500)));
                view.SetViewRange(vr);
            }
            catch { }

            if (minX >= maxX || minY >= maxY)
                return new BoundingBox2D(0, 0, 0, 0);

            return new BoundingBox2D(
                UnitConverter.FeetToMm(minX),
                UnitConverter.FeetToMm(minY),
                UnitConverter.FeetToMm(maxX),
                UnitConverter.FeetToMm(maxY));
        }

        private void ApplyRebarPresentationMode(ViewPlan view, IReadOnlyList<ExistingSlabRebarItem> items, RebarDisplayMode mode)
        {
            var revitMode = mode == RebarDisplayMode.Middle
                ? RebarPresentationMode.Middle
                : mode == RebarDisplayMode.FirstAndLast
                    ? RebarPresentationMode.FirstLast
                    : RebarPresentationMode.All;

            foreach (var item in items)
            {
                var rb = _doc.GetElement(item.ElementUniqueId) as Autodesk.Revit.DB.Structure.Rebar;
                if (rb == null || rb.Quantity <= 1) continue;
                try { rb.SetPresentationMode(view, revitMode); } catch { }
            }
        }

        private static Reference GetTaggableRebarReference(View view, Autodesk.Revit.DB.Structure.Rebar rb)
        {
            // Revit 2024 requires a Subelement reference (individual bar in the Rebar set) for IndependentTag.Create,
            // AND hides the tag if the referenced bar index is hidden in the view by RebarPresentationMode.Middle!
            // Always pick a visible bar index in `view` (preferring (count - 1) / 2 which matches Revit Middle mode).
            try
            {
                var subs = rb.GetSubelements();
                if (subs != null && subs.Count > 0)
                {
                    int preferred = (subs.Count - 1) / 2;
                    if (view != null && preferred < rb.NumberOfBarPositions &&
                        rb.DoesBarExistAtPosition(preferred) && !rb.IsBarHidden(view, preferred))
                    {
                        var prefRef = subs[preferred].GetReference();
                        if (prefRef != null) return prefRef;
                    }

                    if (view != null)
                    {
                        int bestIdx = -1;
                        int bestDist = int.MaxValue;
                        int limit = Math.Min(subs.Count, rb.NumberOfBarPositions);
                        for (int i = 0; i < limit; i++)
                        {
                            if (rb.DoesBarExistAtPosition(i) && !rb.IsBarHidden(view, i))
                            {
                                int d = Math.Abs(i - preferred);
                                if (d < bestDist) { bestDist = d; bestIdx = i; }
                            }
                        }
                        if (bestIdx >= 0)
                        {
                            var visRef = subs[bestIdx].GetReference();
                            if (visRef != null) return visRef;
                        }
                    }

                    var fallbackMid = subs[preferred].GetReference();
                    if (fallbackMid != null) return fallbackMid;
                    var firstRef = subs[0].GetReference();
                    if (firstRef != null) return firstRef;
                }
            }
            catch { }

            return new Reference(rb);
        }

        private HashSet<ElementId> GetAlreadyTaggedRebarIdsInView(View view)
        {
            var tagged = new HashSet<ElementId>();
            foreach (var tag in new FilteredElementCollector(_doc, view.Id).OfClass(typeof(IndependentTag)).Cast<IndependentTag>())
            {
                try
                {
                    foreach (var id in tag.GetTaggedLocalElementIds())
                        tagged.Add(id);
                }
                catch { }
            }
            return tagged;
        }

        private void DeleteManaged2DHelpersInView(
            View view,
            string viewOwnershipKey,
            bool deleteManagedTagsToo,
            HashSet<string> validTagTargetRebarUids = null)
        {
            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null) return;

            string helperPrefix = viewOwnershipKey + "|2DHELPER";
            string tagPrefix = viewOwnershipKey + "|TAG|";

            var toDelete = new List<ElementId>();
            foreach (var elem in new FilteredElementCollector(_doc, view.Id).WhereElementIsNotElementType())
            {
                try
                {
                    var e = elem.GetEntity(schema);
                    if (e == null || !e.IsValid() || !e.Get<bool>("PluginManaged")) continue;
                    string key = e.Get<string>("OwnershipKey") ?? string.Empty;
                    if (key == helperPrefix)
                    {
                        toDelete.Add(elem.Id);
                    }
                    else if (key.StartsWith(tagPrefix, StringComparison.Ordinal))
                    {
                        string targetUid = key.Substring(tagPrefix.Length);
                        bool isOrphaned = validTagTargetRebarUids != null && !validTagTargetRebarUids.Contains(targetUid);
                        if (deleteManagedTagsToo || isOrphaned)
                            toDelete.Add(elem.Id);
                    }
                }
                catch { }
            }

            if (toDelete.Count > 0)
            {
                try { _doc.Delete(toDelete); } catch { }
            }
        }

        private void SyncManagedTagTypeInView(ViewPlan view, ElementId rebarId, ElementId desiredTagTypeId, string ownershipKey)
        {
            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null) return;
            string expectedKey = ownershipKey + "|TAG|" + (_doc.GetElement(rebarId)?.UniqueId ?? string.Empty);
            var managedTag = new FilteredElementCollector(_doc, view.Id)
                .OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>()
                .FirstOrDefault(t =>
                {
                    try
                    {
                        var ent = t.GetEntity(schema);
                        return ent != null && ent.IsValid() && ent.Get<bool>("PluginManaged") &&
                               string.Equals(ent.Get<string>("OwnershipKey"), expectedKey, StringComparison.Ordinal);
                    }
                    catch { return false; }
                });
            if (managedTag != null && managedTag.GetTypeId() != desiredTagTypeId)
            {
                try { managedTag.ChangeTypeId(desiredTagTypeId); } catch { }
            }
        }

        private ElementId FindDashedLinePatternId()
        {
            var patterns = new FilteredElementCollector(_doc)
                .OfClass(typeof(LinePatternElement))
                .Cast<LinePatternElement>()
                .ToList();

            var match = patterns.FirstOrDefault(p =>
                            p.Name.IndexOf("Dash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.Name.IndexOf("Hidden", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.Name.IndexOf("Khuất", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.Name.IndexOf("Đứt", StringComparison.OrdinalIgnoreCase) >= 0)
                        ?? patterns.FirstOrDefault();

            return match != null ? match.Id : ElementId.InvalidElementId;
        }

        private ElementId FindSolidBlackFillRegionTypeId()
        {
            var fillTypes = new FilteredElementCollector(_doc)
                .OfClass(typeof(FilledRegionType))
                .Cast<FilledRegionType>()
                .ToList();

            var solidDrafting = new FilteredElementCollector(_doc)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .FirstOrDefault(p => p.GetFillPattern() != null && p.GetFillPattern().IsSolidFill);

            if (solidDrafting != null)
            {
                var exact = fillTypes.FirstOrDefault(t => t.ForegroundPatternId == solidDrafting.Id);
                if (exact != null) return exact.Id;
            }
            return ElementId.InvalidElementId;
        }

        private ViewPlan FindManagedViewByKey(string key, Level level = null, string expectedViewName = null)
        {
            var allPlans = new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                .Where(v => !v.IsTemplate)
                .ToList();

            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema != null)
            {
                var owned = allPlans.FirstOrDefault(v =>
                {
                    var e = v.GetEntity(schema);
                    return e != null && e.IsValid() && e.Get<bool>("PluginManaged") && e.Get<string>("OwnershipKey") == key;
                });
                if (owned != null) return owned;
            }

            if (!string.IsNullOrWhiteSpace(expectedViewName))
            {
                var byName = allPlans.FirstOrDefault(v =>
                    string.Equals(v.Name, expectedViewName, StringComparison.OrdinalIgnoreCase) &&
                    (level == null || v.GenLevel == null || v.GenLevel.Id == level.Id));
                if (byName != null)
                {
                    TagManagedElement(byName, key);
                    return byName;
                }
            }

            return null;
        }

        private ViewSheet FindManagedSheetByKey(string key)
        {
            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null) return null;
            return new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .FirstOrDefault(s =>
                {
                    var e = s.GetEntity(schema);
                    return e != null && e.IsValid() && e.Get<bool>("PluginManaged") && e.Get<string>("OwnershipKey") == key;
                });
        }

        private void TagManagedElement(Element elem, string key)
        {
            if (elem == null) return;
            var schema = GetOrCreateDrawingSchema();
            var entity = new Entity(schema);
            entity.Set("PluginManaged", true);
            entity.Set("OwnershipKey", key ?? string.Empty);
            elem.SetEntity(entity);
        }

        private static Schema GetOrCreateDrawingSchema()
        {
            var existing = Schema.Lookup(DrawingOwnershipGuid);
            if (existing != null) return existing;

            var builder = new SchemaBuilder(DrawingOwnershipGuid);
            builder.SetSchemaName("KLSlabRebarPlansOwnership");
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField("PluginManaged", typeof(bool));
            builder.AddSimpleField("OwnershipKey", typeof(string));
            return builder.Finish();
        }

        private string EnsureUniqueViewName(string baseName)
        {
            var existing = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(baseName)) return baseName;
            int i = 2;
            while (existing.Contains($"{baseName} ({i})")) i++;
            return $"{baseName} ({i})";
        }

        private string EnsureUniqueSheetNumber(string baseNumber)
        {
            var existing = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber), StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(baseNumber)) return baseNumber;
            int i = 2;
            while (existing.Contains($"{baseNumber}-{i}")) i++;
            return $"{baseNumber}-{i}";
        }
    }
}
