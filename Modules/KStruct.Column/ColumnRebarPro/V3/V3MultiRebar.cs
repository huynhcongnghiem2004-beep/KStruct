using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace ColumnRebarPro.V3
{
    // Distributed sets use Multi-Rebar Annotation; single/projected coincident
    // positions use the selected main-bar tag without changing model geometry.
    internal sealed partial class V3DrawingBuilder
    {
        private MultiReferenceAnnotationType FindMultiRebarType(Document doc)
        {
            var chosen = doc.GetElement(Id("CrossMultiRebar")) as MultiReferenceAnnotationType;
            if (chosen != null) return chosen;
            var all = new FilteredElementCollector(doc).OfClass(typeof(MultiReferenceAnnotationType))
                .Cast<MultiReferenceAnnotationType>().ToList();
            return all.FirstOrDefault(t => string.Equals(t.Name, "BS-A3_SL & DK (MCN)-P", StringComparison.OrdinalIgnoreCase))
                   ?? all.FirstOrDefault(t => t.Name.IndexOf("BS-A3_SL", StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? all.FirstOrDefault(t => t.Name.IndexOf("BS-A3", StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? all.FirstOrDefault(t => t.Name.IndexOf("align", StringComparison.OrdinalIgnoreCase) >= 0
                                        || t.Name.IndexOf("aline", StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? all.FirstOrDefault();
        }

        private static bool IsStirrupBar(Rebar bar)
        {
            try
            {
                var curves = bar.GetCenterlineCurves(false, true, true,
                    MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                if (curves.Count == 0) return false;
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (var curve in curves)
                    foreach (var point in new[] { curve.GetEndPoint(0), curve.GetEndPoint(1) })
                    {
                        if (point.Z < lo) lo = point.Z;
                        if (point.Z > hi) hi = point.Z;
                    }
                return hi - lo < V3Units.Ft(50);
            }
            catch { return false; }
        }

        private HashSet<ElementId> AnnotateMultiRebar(Document doc, V3SegmentWork work,
            ViewSection view, List<Rebar> bars)
        {
            var covered = new HashSet<ElementId>();
            var type = FindMultiRebarType(doc);
            var configuredMainTag = ActiveTagSymbol(doc, Id("CrossMainTag"));

            var geometry = work.Geometry;
            double scale = view.Scale;
            double tolerance = doc.Application.ShortCurveTolerance;
            XYZ columnCenter = Project(view, geometry.At(0, 0, 0));
            XYZ right = view.RightDirection, up = view.UpDirection;
            var occupiedHeads = V3CrossMainTagEngine.DimensionBoxes(doc, view);
            var placedRows = new List<double>();
            var placedHeads = new List<XYZ>();

            // On each half, the bar nearest the chosen tag side gets the inner
            // row; the opposite bar gets the outer row, as in MC-2-2.
            int tagSide = configuredMainTag == null ? 1 : (int)V3TagPlacement.Resolve(
                configuredMainTag.FamilyName, configuredMainTag.Name, V3TagHorizontalSide.Right);
            Func<Rebar, double> sidePosition = item =>
            {
                try
                {
                    var cuts = V3CrossMainTagEngine.CutPoints(item, view);
                    return cuts.Count == 0 ? double.NegativeInfinity :
                        tagSide * cuts.Average(p => p.DotProduct(right));
                }
                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                catch (Exception) { return double.NegativeInfinity; }
            };
            foreach (var bar in bars.OrderByDescending(sidePosition).ThenBy(item => item.Id.Value))
            {
                int boxCount = occupiedHeads.Count, rowCount = placedRows.Count, headCount = placedHeads.Count;
                using (var barAttempt = new SubTransaction(doc))
                {
                    barAttempt.Start();
                    try
                    {
                var cutPoints = V3CrossMainTagEngine.CutPoints(bar, view);
                if (cutPoints.Count == 0)
                    throw new InvalidOperationException("Rebar " + bar.Id.Value + " không giao mặt phẳng cắt " + view.Name + ".");
                XYZ a = cutPoints.First(), b = cutPoints.Last();
                XYZ direction = b - a;
                if (cutPoints.Count == 1 || direction.GetLength() < tolerance || type == null)
                {
                    ElementId tagId = Id("CrossMainTag");
                    if (tagId == ElementId.InvalidElementId && type != null) tagId = type.TagTypeId;
                    var tag = configuredMainTag ?? ActiveTagSymbol(doc, tagId);
                    string error = "Chưa chọn Tag thép dọc cho mặt cắt ngang.";
                    if (tag == null || !TryCrossMainTag(doc, view, tag, bar, a, columnCenter,
                        geometry.Width / 2, geometry.Depth / 2, occupiedHeads, placedRows, placedHeads, out error))
                        throw new InvalidOperationException("Không gắn được tag cho Rebar " + bar.Id.Value + ": " + error);
                    if (barAttempt.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không chấp nhận Tag.");
                    covered.Add(bar.Id);
                    continue;
                }
                direction = direction.Normalize();
                XYZ midpoint = (a + b) / 2;
                bool alongUp = Math.Abs(direction.DotProduct(up)) > Math.Abs(direction.DotProduct(right));

                // MRA cần dùng đúng Tag chuyên dụng của MRA (tránh ép Rebar Tag thường lên MRA gây hiển thị trống 'Ø').
                FamilySymbol nativeMraTag = ActiveTagSymbol(doc, type.TagTypeId);
                bool configuredIsMra = configuredMainTag != null &&
                    (configuredMainTag.FamilyName.IndexOf("MRA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     configuredMainTag.Name.IndexOf("MRA", StringComparison.OrdinalIgnoreCase) >= 0);
                FamilySymbol multiTag = configuredIsMra ? configuredMainTag : (nativeMraTag ?? configuredMainTag);
                V3TagHorizontalSide multiSide = multiTag == null ? V3TagHorizontalSide.Left :
                    V3TagPlacement.Resolve(multiTag.FamilyName, multiTag.Name, V3TagHorizontalSide.Left);
                XYZ sideDirection = right * (multiSide == V3TagHorizontalSide.Right ? 1 : -1);
                XYZ normal, origin;
                double along = (midpoint - columnCenter).DotProduct(alongUp ? up : right);
                if (alongUp)
                {
                    normal = sideDirection;
                    origin = columnCenter + up * along + normal *
                        (geometry.Width / 2 + V3Units.Ft(8 * scale));
                }
                else
                {
                    normal = -up;
                    origin = columnCenter + right * along + normal *
                        (geometry.Depth / 2 + V3Units.Ft(8 * scale));
                }

                try
                {
                    var options = new MultiReferenceAnnotationOptions(type);
                    options.SetElementsToDimension(new List<ElementId> { bar.Id });
                    options.DimensionLineOrigin = origin;
                    options.DimensionLineDirection = direction;
                    options.DimensionPlaneNormal = view.ViewDirection;
                    options.TagHeadPosition = origin + sideDirection * V3Units.Ft(10 * scale);
                    options.TagHasLeader = true;
                    var annotation = MultiReferenceAnnotation.Create(doc, view.Id, options);
                    doc.Regenerate();
                    var child = doc.GetElement(annotation.TagId) as IndependentTag;
                    if (child == null || multiTag == null)
                        throw new InvalidOperationException("Khong tim thay tag thep chu cua Multi-Rebar Annotation.");
                    if (child.GetTypeId() != multiTag.Id) child.ChangeTypeId(multiTag.Id);
                    doc.Regenerate();
                    var refs = child.GetTaggedReferences();
                    if (refs.Count != 1)
                        throw new InvalidOperationException("Khong xac dinh duoc tham chieu leader cua Multi-Rebar Annotation.");
                    ApplyCrossMainLeader(doc, view, child, refs[0], multiTag, cutPoints.OrderBy(p => p.DistanceTo(midpoint)).First(),
                        columnCenter, geometry.Width / 2, geometry.Depth / 2, occupiedHeads, placedRows, placedHeads);
                }
                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        "Không tạo được Multi-Rebar Annotation cho Rebar " + bar.Id.Value + ".", ex);
                }
                if (barAttempt.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit không chấp nhận Multi-Rebar Tag.");
                covered.Add(bar.Id);
                    }
                    catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                    catch (Exception ex)
                    {
                        if (barAttempt.GetStatus() == TransactionStatus.Started) barAttempt.RollBack();
                        if (occupiedHeads.Count > boxCount) occupiedHeads.RemoveRange(boxCount, occupiedHeads.Count - boxCount);
                        if (placedRows.Count > rowCount) placedRows.RemoveRange(rowCount, placedRows.Count - rowCount);
                        if (placedHeads.Count > headCount) placedHeads.RemoveRange(headCount, placedHeads.Count - headCount);
                        MainTagWarnings.Add(view.Name + " / Rebar " + bar.Id.Value + ": " + ex.Message);
                    }
                }
            }
            return covered;
        }

        private void ApplyCrossMainLeader(Document doc, View view, IndependentTag tag,
            Reference reference, FamilySymbol symbol, XYZ anchor, XYZ center, double halfWidth, double halfDepth, List<V3TagBox> occupiedHeads, List<double> placedRows, List<XYZ> placedHeads)
        {
            string value = S("CrossLeaderEdgeGap");
            double edgeGap = string.IsNullOrWhiteSpace(value) ? 6.0 : V3CompactTagPolicy.ParseEdgeGap(value);
            V3CrossMainTagEngine.Place(doc, view, tag, reference, symbol, anchor, center, halfWidth, halfDepth, edgeGap, occupiedHeads, placedRows, placedHeads);
        }

        private bool TryCrossMainTag(Document doc, View view, FamilySymbol symbol,
            Rebar bar, XYZ anchor, XYZ center, double halfWidth, double halfDepth, List<V3TagBox> occupiedHeads, List<double> placedRows, List<XYZ> placedHeads, out string error)
        {
            var references = new List<Reference>();
            // Try the actual subelement references before the set reference.
            try
            {
                foreach (var sub in bar.GetSubelements())
                {
                    var candidate = sub.GetReference();
                    if (candidate != null) references.Add(candidate);
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            references.Add(new Reference(bar));
            var failures = new List<string>();
            foreach (var reference in references.Where(r => r != null))
            {
                using (var attempt = new SubTransaction(doc))
                {
                    attempt.Start();
                    int occupiedCount = occupiedHeads.Count;
                    int rowCount = placedRows.Count;
                    int headCount = placedHeads.Count;
                    try
                    {
                        var tag = IndependentTag.Create(doc, symbol.Id, view.Id, reference, true, TagOrientation.Horizontal, anchor);
                        var actualReferences = tag.GetTaggedReferences();
                        if (actualReferences.Count != 1)
                            throw new InvalidOperationException("Không xác định được Reference thực tế của Tag.");
                        ApplyCrossMainLeader(doc, view, tag, actualReferences[0], symbol, anchor,
                            center, halfWidth, halfDepth, occupiedHeads, placedRows, placedHeads);
                        if (attempt.Commit() == TransactionStatus.Committed) { error = null; return true; }
                        if (occupiedHeads.Count > occupiedCount)
                            occupiedHeads.RemoveRange(occupiedCount, occupiedHeads.Count - occupiedCount);
                        if (placedRows.Count > rowCount)
                            placedRows.RemoveRange(rowCount, placedRows.Count - rowCount);
                        if (placedHeads.Count > headCount)
                            placedHeads.RemoveRange(headCount, placedHeads.Count - headCount);
                        failures.Add("Khong the commit tag.");
                    }
                    catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                    catch (Exception ex)
                    {
                        if (attempt.GetStatus() == TransactionStatus.Started) attempt.RollBack();
                        if (occupiedHeads.Count > occupiedCount)
                            occupiedHeads.RemoveRange(occupiedCount, occupiedHeads.Count - occupiedCount);
                        if (placedRows.Count > rowCount)
                            placedRows.RemoveRange(rowCount, placedRows.Count - rowCount);
                        if (placedHeads.Count > headCount)
                            placedHeads.RemoveRange(headCount, placedHeads.Count - headCount);
                        failures.Add(ex.Message);
                    }
                }
            }
            error = string.Join(" | ", failures);
            return false;
        }
    }
}
