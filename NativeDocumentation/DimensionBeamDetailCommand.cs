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
            DimensionType dimType = null, double? bottomOffsetModelMm = null, double? dimSpacingPaperMm = null,
            double? topOffsetModelMm = null, bool addTopDims = true)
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

            // Joined beams often lose one or both end planar faces inside support columns.
            // Always collect intersecting column faces and include them when finding beam bounds.
            var supportFaces = CollectIntersectingColumnFaces(doc, view, beam, right);
            if (ends.Count < 2 && supportFaces.Count > 0)
            {
                ends.AddRange(supportFaces);
            }
            if (ends.Count < 2) return 0;

            XYZ origin = view.Origin;
            double scale = Math.Max(1, view.Scale);
            var boundCandidates = new List<FaceEnd>(ends);
            boundCandidates.AddRange(supportFaces);
            double min = boundCandidates.Min(x => (x.Point - origin).DotProduct(right));
            double max = boundCandidates.Max(x => (x.Point - origin).DotProduct(right));
            FaceEnd first = boundCandidates.OrderBy(x => (x.Point - origin).DotProduct(right)).First();
            FaceEnd last = boundCandidates.OrderByDescending(x => (x.Point - origin).DotProduct(right)).First();
            if (max - min < doc.Application.ShortCurveTolerance) return 0;

            double low = vFaces.Count >= 2 ? vFaces.Min(x => (x.Point - origin).DotProduct(up)) : ends.Min(x => (x.Point - origin).DotProduct(up));
            double high = vFaces.Count >= 2 ? vFaces.Max(x => (x.Point - origin).DotProduct(up)) : low;
            double baseOffset = bottomOffsetModelMm.HasValue && bottomOffsetModelMm.Value > 0
                ? UnitUtils.ConvertToInternalUnits(bottomOffsetModelMm.Value, UnitTypeId.Millimeters)
                : UnitUtils.ConvertToInternalUnits(10.0 * scale, UnitTypeId.Millimeters);
            double dimGap = UnitUtils.ConvertToInternalUnits(Math.Max(5.0, dimSpacingPaperMm ?? 6.0) * scale, UnitTypeId.Millimeters);

            int created = 0;
            // 1. Support / clear-span dimension chain (bottom inner layer)
            if (supportFaces.Count > 0)
            {
                var chain = new List<FaceEnd> { first };
                chain.AddRange(supportFaces);
                chain.Add(last);
                var dedup = DeduplicateFaceEnds(chain, origin, right, doc.Application.ShortCurveTolerance * 5);
                if (dedup.Count >= 3)
                {
                    var chainRefs = new ReferenceArray();
                    foreach (var fe in dedup) chainRefs.Append(fe.Reference);
                    XYZ startInner = origin + right * min + up * (low - baseOffset);
                    XYZ endInner = origin + right * max + up * (low - baseOffset);
                    if (TryNewDim(doc, view, Line.CreateBound(startInner, endInner), chainRefs, dimType))
                        created++;
                }
            }

            // 2. Grid-to-grid + beam end dimension chain (bottom middle layer)
            bool hasGridDim = false;
            var gridRefs = CollectIntersectingGridReferences(doc, view, origin, right, min, max);
            if (gridRefs.Count >= 2)
            {
                var gridChain = new List<FaceEnd> { first };
                gridChain.AddRange(gridRefs);
                gridChain.Add(last);
                var dedupGrids = DeduplicateFaceEnds(gridChain, origin, right, doc.Application.ShortCurveTolerance * 5);
                if (dedupGrids.Count >= 3)
                {
                    var gRefs = new ReferenceArray();
                    foreach (var fe in dedupGrids) gRefs.Append(fe.Reference);
                    XYZ startGrid = origin + right * min + up * (low - baseOffset - dimGap);
                    XYZ endGrid = origin + right * max + up * (low - baseOffset - dimGap);
                    if (TryNewDim(doc, view, Line.CreateBound(startGrid, endGrid), gRefs, dimType))
                    {
                        created++;
                        hasGridDim = true;
                    }
                }
            }

            // 3. Overall length dimension (bottom outer layer)
            double botTotalOffset = baseOffset + (hasGridDim ? dimGap * 2.0 : dimGap);
            XYZ startOuter = origin + right * min + up * (low - botTotalOffset);
            XYZ endOuter = origin + right * max + up * (low - botTotalOffset);
            var totalRefs = new ReferenceArray();
            totalRefs.Append(first.Reference);
            totalRefs.Append(last.Reference);
            if (TryNewDim(doc, view, Line.CreateBound(startOuter, endOuter), totalRefs, dimType))
                created++;

            // 4. Top dimensions: stirrup zones (inner) + overall beam length (outer)
            if (addTopDims)
            {
                double topOffset = topOffsetModelMm.HasValue && topOffsetModelMm.Value > 0
                    ? UnitUtils.ConvertToInternalUnits(topOffsetModelMm.Value, UnitTypeId.Millimeters)
                    : UnitUtils.ConvertToInternalUnits(20.0 * scale, UnitTypeId.Millimeters);

                var stirrupRefs = CollectStirrupZoneReferences(doc, view, beam, right, up, origin);
                if (stirrupRefs.Count > 0)
                {
                    var combined = new List<FaceEnd>(stirrupRefs);
                    combined.AddRange(supportFaces);
                    var dedupStirrup = DeduplicateFaceEnds(combined, origin, right, UnitUtils.ConvertToInternalUnits(5.0, UnitTypeId.Millimeters));
                    if (dedupStirrup.Count >= 2)
                    {
                        var sArr = new ReferenceArray();
                        foreach (var fe in dedupStirrup) sArr.Append(fe.Reference);
                        double sMin = dedupStirrup.Min(x => (x.Point - origin).DotProduct(right));
                        double sMax = dedupStirrup.Max(x => (x.Point - origin).DotProduct(right));
                        if (sMax - sMin > doc.Application.ShortCurveTolerance)
                        {
                            XYZ sStart = origin + right * sMin + up * (high + topOffset);
                            XYZ sEnd = origin + right * sMax + up * (high + topOffset);
                            if (TryNewDim(doc, view, Line.CreateBound(sStart, sEnd), sArr, dimType))
                                created++;
                        }
                    }
                }

                // Overall beam length above stirrup dimension
                XYZ tStart = origin + right * min + up * (high + topOffset + dimGap);
                XYZ tEnd = origin + right * max + up * (high + topOffset + dimGap);
                var topTotalRefs = new ReferenceArray();
                topTotalRefs.Append(first.Reference);
                topTotalRefs.Append(last.Reference);
                if (TryNewDim(doc, view, Line.CreateBound(tStart, tEnd), topTotalRefs, dimType))
                    created++;
            }

            // 5. Beam height dimension on the left side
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
                if (TryNewDim(doc, view, Line.CreateBound(vStart, vEnd), vRefs, dimType))
                    created++;
            }
            return created;
        }

        private static bool TryNewDim(Document doc, View view, Line line, ReferenceArray refs, DimensionType dimType)
        {
            try
            {
                if (dimType != null) doc.Create.NewDimension(view, line, refs, dimType);
                else doc.Create.NewDimension(view, line, refs);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<FaceEnd> DeduplicateFaceEnds(List<FaceEnd> items, XYZ origin, XYZ right, double minTol)
        {
            var result = new List<FaceEnd>();
            foreach (var item in items.OrderBy(x => (x.Point - origin).DotProduct(right)))
            {
                double u = (item.Point - origin).DotProduct(right);
                if (result.Count == 0 || Math.Abs(u - (result[result.Count - 1].Point - origin).DotProduct(right)) > minTol)
                    result.Add(item);
            }
            return result;
        }

        private static List<FaceEnd> CollectIntersectingGridReferences(Document doc, View view, XYZ origin, XYZ right, double minU, double maxU)
        {
            var result = new List<FaceEnd>();
            double tol = UnitUtils.ConvertToInternalUnits(50.0, UnitTypeId.Millimeters);
            var grids = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Grid)).Cast<Grid>();
            foreach (Grid g in grids)
            {
                var line = g.Curve as Line;
                if (line == null) continue;
                XYZ pt = line.GetEndPoint(0);
                double u = (pt - origin).DotProduct(right);
                if (u >= minU - tol && u <= maxU + tol)
                    result.Add(new FaceEnd { Reference = new Reference(g), Point = pt });
            }
            return result;
        }

        private static List<FaceEnd> CollectStirrupZoneReferences(Document doc, View view, FamilyInstance beam, XYZ right, XYZ up, XYZ origin)
        {
            var result = new List<FaceEnd>();
            var opts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = false, View = view };
            var rebars = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_Rebar)
                .WhereElementIsNotElementType()
                .OfType<Autodesk.Revit.DB.Structure.Rebar>()
                .Where(r => r.GetHostId() == beam.Id)
                .ToList();
            double minZoneSpan = UnitUtils.ConvertToInternalUnits(20.0, UnitTypeId.Millimeters);
            foreach (var rebar in rebars)
            {
                var shape = doc.GetElement(rebar.GetShapeId()) as Autodesk.Revit.DB.Structure.RebarShape;
                bool isStirrup = (shape != null && shape.RebarStyle == Autodesk.Revit.DB.Structure.RebarStyle.StirrupTie)
                    || rebar.LayoutRule == Autodesk.Revit.DB.Structure.RebarLayoutRule.MaximumSpacing;
                if (!isStirrup) continue;

                var barRefs = new List<FaceEnd>();
                GeometryElement gElem = rebar.get_Geometry(opts);
                if (gElem != null) CollectStirrupBarRefs(gElem, Transform.Identity, right, up, barRefs);
                if (barRefs.Count == 0) continue;
                var ordered = barRefs.OrderBy(x => (x.Point - origin).DotProduct(right)).ToList();
                var firstBar = ordered.First();
                var lastBar = ordered.Last();
                result.Add(firstBar);
                if (Math.Abs((lastBar.Point - firstBar.Point).DotProduct(right)) > minZoneSpan)
                    result.Add(lastBar);
            }
            return result;
        }

        private static void CollectStirrupBarRefs(GeometryElement geometry, Transform transform, XYZ right, XYZ up, List<FaceEnd> refs)
        {
            foreach (GeometryObject obj in geometry)
            {
                var gi = obj as GeometryInstance;
                if (gi != null)
                {
                    GeometryElement ig = gi.GetInstanceGeometry();
                    if (ig != null) CollectStirrupBarRefs(ig, transform, right, up, refs);
                    continue;
                }
                var ln = obj as Line;
                if (ln != null && ln.Reference != null && Math.Abs(ln.Direction.DotProduct(up)) > 0.90)
                {
                    refs.Add(new FaceEnd { Reference = ln.Reference, Point = transform.OfPoint(ln.GetEndPoint(0)) });
                    continue;
                }
                var solid = obj as Solid;
                if (solid != null && solid.Volume > 0)
                {
                    foreach (Face f in solid.Faces)
                    {
                        var pf = f as PlanarFace;
                        if (pf != null && pf.Reference != null && Math.Abs(transform.OfVector(pf.FaceNormal).Normalize().DotProduct(right)) > 0.95)
                            refs.Add(new FaceEnd { Reference = pf.Reference, Point = transform.OfPoint(pf.Origin) });
                    }
                }
            }
        }

        private static List<FaceEnd> CollectIntersectingColumnFaces(Document doc, View view, FamilyInstance beam, XYZ right)
        {
            var result = new List<FaceEnd>();
            BoundingBoxXYZ bb = beam.get_BoundingBox(null);
            if (bb == null) return result;
            var cols = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WherePasses(new BoundingBoxIntersectsFilter(new Outline(bb.Min, bb.Max)))
                .WhereElementIsNotElementType()
                .ToList();
            var opts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
            foreach (Element col in cols)
            {
                GeometryElement g = col.get_Geometry(opts);
                if (g != null) CollectEndFaces(g, Transform.Identity, right, result);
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
