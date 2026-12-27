using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    public sealed class DimensionBeamDetailCommand : IExternalCommand
    {
        private sealed class BeamFilter : ISelectionFilter
        {
            public bool AllowElement(Element element) => element is FamilyInstance fi &&
                fi.Category != null && fi.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;
            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        private sealed class FaceEnd
        {
            public Reference Reference;
            public XYZ Point;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument || ui.Document.IsReadOnly) return Result.Cancelled;
            Document doc = ui.Document;
            View view = ui.ActiveView;
            if (view == null) return Result.Cancelled;
            try
            {
                List<FamilyInstance> beams = ui.Selection.GetElementIds().Select(doc.GetElement)
                    .OfType<FamilyInstance>().Where(IsFraming).Distinct().ToList();
                if (beams.Count == 0)
                {
                    IList<Reference> picked = ui.Selection.PickObjects(ObjectType.Element, new BeamFilter(),
                        "Chọn dầm cần ghi kích thước chiều dài trong view dọc");
                    beams = picked.Select(doc.GetElement).OfType<FamilyInstance>().Where(IsFraming).Distinct().ToList();
                }
                if (beams.Count == 0) return Result.Cancelled;
                if (view.IsTemplate || (view.ViewType != ViewType.Section && view.ViewType != ViewType.Elevation &&
                    view.ViewType != ViewType.Detail && view.ViewType != ViewType.FloorPlan &&
                    view.ViewType != ViewType.EngineeringPlan && view.ViewType != ViewType.CeilingPlan))
                    throw new InvalidOperationException("View hiện tại không hỗ trợ đặt kích thước dọc dầm.");

                int created = 0;
                var skipped = new List<string>();
                using (Transaction tx = new Transaction(doc, "KStruct - Dim chi tiết dầm"))
                {
                    tx.Start();
                    foreach (FamilyInstance beam in beams)
                    {
                        using (SubTransaction sub = new SubTransaction(doc))
                        {
                            sub.Start();
                            try
                            {
                                int count = CreateLengthDimension(doc, view, beam);
                                if (count == 0) throw new InvalidOperationException("Không tìm được hai mặt đầu dầm phù hợp với view.");
                                if (sub.Commit() != TransactionStatus.Committed)
                                    throw new InvalidOperationException("Revit không chấp nhận kích thước.");
                                created += count;
                            }
                            catch (Exception ex)
                            {
                                if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                                skipped.Add("Dầm " + beam.Id.Value + ": " + ex.Message);
                            }
                        }
                    }
                    if (created == 0)
                    {
                        tx.RollBack();
                        TaskDialog.Show("KStruct - Dim chi tiết dầm", "Không tạo được kích thước nào. Mở view đứng dọc theo dầm rồi chạy lại.\n" + string.Join("\n", skipped.Take(8)));
                        return Result.Cancelled;
                    }
                    if (tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không chấp nhận các kích thước mới.");
                }

                string report = "Đã tạo " + created + " kích thước chiều dài cho " + beams.Count + " dầm.";
                if (skipped.Count > 0) report += "\nBỏ qua " + skipped.Count + " dầm:\n" + string.Join("\n", skipped.Take(8));
                TaskDialog.Show("KStruct - Dim chi tiết dầm", report);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Dim chi tiết dầm", ex.Message);
                return Result.Failed;
            }
        }

        internal static int CreateLengthDimension(Document doc, View view, FamilyInstance beam,
            DimensionType dimType = null, double? bottomOffsetModelMm = null, double? dimSpacingPaperMm = null)
        {
            LocationCurve location = beam.Location as LocationCurve;
            Line axis = location?.Curve as Line;
            if (axis == null) throw new InvalidOperationException("Chỉ hỗ trợ dầm có trục thẳng.");
            XYZ beamAxis = axis.Direction.Normalize();
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            if (Math.Abs(beamAxis.DotProduct(right)) < 0.90)
                throw new InvalidOperationException("Hướng nhìn chưa song song với trục dầm.");

            var ends = new List<FaceEnd>();
            var vFaces = new List<FaceEnd>();
            // Revit API throws InvalidOperationException if both DetailLevel and View are set on Options.
            var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
            GeometryElement geometry = beam.get_Geometry(options);
            if (geometry != null)
            {
                CollectEndFaces(geometry, Transform.Identity, right, ends);
                CollectEndFaces(geometry, Transform.Identity, up, vFaces);
            }
            // Fallback without View filter if view-scoped geometry omits end faces.
            if (ends.Count < 2)
            {
                var fallbackOpts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine };
                GeometryElement g2 = beam.get_Geometry(fallbackOpts);
                if (g2 != null)
                {
                    CollectEndFaces(g2, Transform.Identity, right, ends);
                    if (vFaces.Count < 2) CollectEndFaces(g2, Transform.Identity, up, vFaces);
                }
            }
            // Collect intersecting column/foundation support faces BEFORE checking ends.Count < 2:
            // joined beams often omit one or both end faces from their own Solid geometry.
            var supportFaces = CollectIntersectingColumnFaces(doc, view, beam, right);
            var gridRefs = CollectVerticalGridReferences(doc, view, beam, right);

            var allHorizontalFaces = new List<FaceEnd>();
            allHorizontalFaces.AddRange(ends);
            allHorizontalFaces.AddRange(supportFaces);

            XYZ origin = view.Origin;
            double scale = Math.Max(1, view.Scale);
            double dedupTol = Math.Max(doc.Application.ShortCurveTolerance * 5, UnitUtils.ConvertToInternalUnits(10.0, UnitTypeId.Millimeters));

            List<FaceEnd> Deduplicate(IEnumerable<FaceEnd> items)
            {
                return items
                    .Where(x => x != null && x.Reference != null && x.Point != null)
                    .OrderBy(x => (x.Point - origin).DotProduct(right))
                    .Aggregate(new List<FaceEnd>(), (acc, item) =>
                    {
                        double u = (item.Point - origin).DotProduct(right);
                        if (acc.Count == 0 || Math.Abs(u - (acc[acc.Count - 1].Point - origin).DotProduct(right)) > dedupTol)
                            acc.Add(item);
                        return acc;
                    });
            }

            var dedupAll = Deduplicate(allHorizontalFaces);
            var dedupGrids = Deduplicate(gridRefs);

            // Prefer reliable vertical Grid references when fewer than 2 solid faces are found.
            if (dedupAll.Count < 2 && dedupGrids.Count < 2) return 0;

            double min = dedupAll.Count >= 2
                ? (dedupAll[0].Point - origin).DotProduct(right)
                : (dedupGrids[0].Point - origin).DotProduct(right);
            double max = dedupAll.Count >= 2
                ? (dedupAll[dedupAll.Count - 1].Point - origin).DotProduct(right)
                : (dedupGrids[dedupGrids.Count - 1].Point - origin).DotProduct(right);
            if (dedupGrids.Count >= 2)
            {
                min = Math.Min(min, (dedupGrids[0].Point - origin).DotProduct(right));
                max = Math.Max(max, (dedupGrids[dedupGrids.Count - 1].Point - origin).DotProduct(right));
            }
            if (max - min < doc.Application.ShortCurveTolerance) return 0;

            double low = vFaces.Count >= 2
                ? vFaces.Min(x => (x.Point - origin).DotProduct(up))
                : (ends.Count > 0 ? ends.Min(x => (x.Point - origin).DotProduct(up)) : 0.0);
            double high = vFaces.Count >= 2 ? vFaces.Max(x => (x.Point - origin).DotProduct(up)) : low;
            if (vFaces.Count < 2)
            {
                BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                if (bb != null)
                {
                    low = (bb.Min - origin).DotProduct(up);
                    high = (bb.Max - origin).DotProduct(up);
                }
            }

            double baseOffset = bottomOffsetModelMm.HasValue && bottomOffsetModelMm.Value > 0
                ? UnitUtils.ConvertToInternalUnits(bottomOffsetModelMm.Value, UnitTypeId.Millimeters)
                : UnitUtils.ConvertToInternalUnits(10.0 * scale, UnitTypeId.Millimeters);
            double dimGap = UnitUtils.ConvertToInternalUnits(Math.Max(5.0, dimSpacingPaperMm ?? 6.0) * scale, UnitTypeId.Millimeters);

            // Disable Annotation Crop so bottom dimension chains placed below the tight crop box remain visible.
            try
            {
                Parameter ac = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                if (ac != null && !ac.IsReadOnly && ac.AsInteger() != 0)
                    ac.Set(0);
            }
            catch { }

            int created = 0;
            var errors = new List<string>();
            Dimension TryCreateDim(Line dimLine, ReferenceArray refs, string label)
            {
                if (refs == null || refs.Size < 2) return null;
                Dimension dim = null;
                if (dimType != null)
                {
                    try
                    {
                        dim = doc.Create.NewDimension(view, dimLine, refs, dimType);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(label + " (style '" + dimType.Name + "'): " + ex.Message);
                    }
                }
                if (dim == null)
                {
                    try
                    {
                        dim = doc.Create.NewDimension(view, dimLine, refs);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(label + ": " + ex.Message);
                    }
                }
                if (dim != null) created++;
                return dim;
            }

            // Build clean chain candidates: prefer vertical Grid references (most stable in Revit 2024 sections),
            // otherwise fall back to solid support/end faces.
            List<FaceEnd> chainSource = dedupGrids.Count >= 2 ? dedupGrids : dedupAll;
            FaceEnd first = dedupAll.Count >= 2 ? dedupAll[0] : chainSource[0];
            FaceEnd last = dedupAll.Count >= 2 ? dedupAll[dedupAll.Count - 1] : chainSource[chainSource.Count - 1];

            // 1. Overall length dimension (outer bottom chain)
            XYZ startOuter = origin + right * min + up * (low - baseOffset - dimGap);
            XYZ endOuter = origin + right * max + up * (low - baseOffset - dimGap);
            Line outerLine = Line.CreateBound(startOuter, endOuter);
            var totalRefs = new ReferenceArray();
            totalRefs.Append(first.Reference);
            totalRefs.Append(last.Reference);
            Dimension outerDim = TryCreateDim(outerLine, totalRefs, "Tổng dài");
            // If solid face references failed to produce a visible dimension, retry with Grid references.
            if (outerDim == null && dedupGrids.Count >= 2 && chainSource != dedupAll)
            {
                var gridTotalRefs = new ReferenceArray();
                gridTotalRefs.Append(dedupGrids[0].Reference);
                gridTotalRefs.Append(dedupGrids[dedupGrids.Count - 1].Reference);
                outerDim = TryCreateDim(outerLine, gridTotalRefs, "Tổng dài (trục)");
            }
            if (outerDim != null && dedupGrids.Count >= 2)
            {
                try
                {
                    doc.Regenerate();
                    if (outerDim.get_BoundingBox(view) == null)
                    {
                        doc.Delete(outerDim.Id);
                        created--;
                        var gridTotalRefs = new ReferenceArray();
                        gridTotalRefs.Append(dedupGrids[0].Reference);
                        gridTotalRefs.Append(dedupGrids[dedupGrids.Count - 1].Reference);
                        TryCreateDim(outerLine, gridTotalRefs, "Tổng dài (fallback trục)");
                    }
                }
                catch { }
            }

            // 2. Support / grid span dimension chain (inner bottom chain)
            if (chainSource.Count >= 3)
            {
                var chainRefs = new ReferenceArray();
                foreach (var fe in chainSource) chainRefs.Append(fe.Reference);
                XYZ startInner = origin + right * min + up * (low - baseOffset);
                XYZ endInner = origin + right * max + up * (low - baseOffset);
                Line innerLine = Line.CreateBound(startInner, endInner);
                Dimension innerDim = TryCreateDim(innerLine, chainRefs, "Chuỗi gối/nhịp");
                if (innerDim == null && dedupGrids.Count >= 3)
                {
                    var gridChainRefs = new ReferenceArray();
                    foreach (var ge in dedupGrids) gridChainRefs.Append(ge.Reference);
                    TryCreateDim(innerLine, gridChainRefs, "Chuỗi trục");
                }
                else if (innerDim != null && dedupGrids.Count >= 3 && chainSource != dedupGrids)
                {
                    try
                    {
                        doc.Regenerate();
                        if (innerDim.get_BoundingBox(view) == null)
                        {
                            doc.Delete(innerDim.Id);
                            created--;
                            var gridChainRefs = new ReferenceArray();
                            foreach (var ge in dedupGrids) gridChainRefs.Append(ge.Reference);
                            TryCreateDim(innerLine, gridChainRefs, "Chuỗi trục (fallback)");
                        }
                    }
                    catch { }
                }
            }

            // 3. Beam height dimension on the left side
            if (vFaces.Count >= 2 && high - low > doc.Application.ShortCurveTolerance)
            {
                FaceEnd bot = vFaces.OrderBy(x => (x.Point - origin).DotProduct(up)).First();
                FaceEnd top = vFaces.OrderByDescending(x => (x.Point - origin).DotProduct(up)).First();
                double leftOffset = UnitUtils.ConvertToInternalUnits(5.0 * scale, UnitTypeId.Millimeters);
                XYZ vStart = origin + right * (min - leftOffset) + up * low;
                XYZ vEnd = origin + right * (min - leftOffset) + up * high;
                var vRefs = new ReferenceArray();
                vRefs.Append(bot.Reference);
                vRefs.Append(top.Reference);
                TryCreateDim(Line.CreateBound(vStart, vEnd), vRefs, "Chiều cao dầm");
            }

            if (created == 0 && errors.Count > 0)
                throw new InvalidOperationException(string.Join(" | ", errors.Take(2)));
            return created;
        }

        private static List<FaceEnd> CollectVerticalGridReferences(Document doc, View view, FamilyInstance beam, XYZ right)
        {
            var result = new List<FaceEnd>();
            BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
            if (bb == null) return result;
            XYZ origin = view.Origin;
            double pad = UnitUtils.ConvertToInternalUnits(500.0, UnitTypeId.Millimeters);
            double beamMinU = Math.Min((bb.Min - origin).DotProduct(right), (bb.Max - origin).DotProduct(right)) - pad;
            double beamMaxU = Math.Max((bb.Min - origin).DotProduct(right), (bb.Max - origin).DotProduct(right)) + pad;
            XYZ viewUp = view.UpDirection.Normalize();

            foreach (Grid grid in new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_Grids)
                .WhereElementIsNotElementType()
                .Cast<Grid>())
            {
                try
                {
                    Curve c = grid.Curve;
                    if (c == null) continue;
                    XYZ dir = (c.GetEndPoint(1) - c.GetEndPoint(0)).Normalize();
                    // Only vertical grid planes perpendicular to the longitudinal beam axis.
                    if (Math.Abs(dir.DotProduct(right)) > 0.25 && Math.Abs(dir.DotProduct(viewUp)) < 0.75) continue;
                    XYZ mid = c.Evaluate(0.5, true);
                    double u = (mid - origin).DotProduct(right);
                    if (u < beamMinU || u > beamMaxU) continue;
                    result.Add(new FaceEnd { Reference = new Reference(grid), Point = mid });
                }
                catch { }
            }
            return result;
        }

        private static List<FaceEnd> CollectIntersectingColumnFaces(Document doc, View view, FamilyInstance beam, XYZ right)
        {
            var result = new List<FaceEnd>();
            BoundingBoxXYZ bb = beam.get_BoundingBox(null);
            if (bb == null) return result;
            double pad = UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters);
            var cols = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WherePasses(new BoundingBoxIntersectsFilter(new Outline(bb.Min - new XYZ(pad, pad, pad), bb.Max + new XYZ(pad, pad, pad))))
                .WhereElementIsNotElementType()
                .ToList();
            var opts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
            var fineOpts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine };
            foreach (Element col in cols)
            {
                int before = result.Count;
                GeometryElement g = col.get_Geometry(opts);
                if (g != null) CollectEndFaces(g, Transform.Identity, right, result);
                if (result.Count == before)
                {
                    GeometryElement g2 = col.get_Geometry(fineOpts);
                    if (g2 != null) CollectEndFaces(g2, Transform.Identity, right, result);
                }
            }
            return result;
        }

        private static void CollectEndFaces(GeometryElement geometry, Transform transform, XYZ axis, List<FaceEnd> ends)
        {
            foreach (GeometryObject obj in geometry)
            {
                GeometryInstance instance = obj as GeometryInstance;
                if (instance != null)
                {
                    GeometryElement symbol = instance.GetSymbolGeometry();
                    if (symbol != null) CollectEndFaces(symbol, transform.Multiply(instance.Transform), axis, ends);
                    continue;
                }
                Solid solid = obj as Solid;
                if (solid == null || solid.Faces.IsEmpty) continue;
                foreach (Face face in solid.Faces)
                {
                    PlanarFace planar = face as PlanarFace;
                    if (planar == null || planar.Reference == null) continue;
                    XYZ normal = transform.OfVector(planar.FaceNormal).Normalize();
                    if (Math.Abs(normal.DotProduct(axis)) < 0.90) continue;
                    ends.Add(new FaceEnd { Reference = planar.Reference, Point = transform.OfPoint(planar.Origin) });
                }
            }
        }

        private static bool IsFraming(FamilyInstance instance) => instance.Category != null &&
            instance.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;
    }
}
