using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using KStruct.Core;

namespace ColumnRebarPro.V3
{
    // Only cross-section main bars. Never moves an existing stirrup tag.
    internal static class V3CrossMainTagEngine
    {
        internal static List<XYZ> CutPoints(Rebar bar, View view)
        {
            var result = new List<XYZ>();
            XYZ normal = view.ViewDirection.Normalize();
            const double eps = 1e-7;
            for (int i = 0; i < bar.NumberOfBarPositions; i++)
            {
                if (!bar.DoesBarExistAtPosition(i)) continue;
                var hits = new List<XYZ>();
                foreach (Curve curve in bar.GetTransformedCenterlineCurves(false, false, false,
                    MultiplanarOption.IncludeAllMultiplanarCurves, i))
                {
                    // Exact for straight segments; tessellated approximation for curved segments.
                    IList<XYZ> pts = curve.Tessellate();
                    for (int j = 1; j < pts.Count; j++)
                    {
                        XYZ a = pts[j - 1], b = pts[j];
                        double da = (a - view.Origin).DotProduct(normal);
                        double db = (b - view.Origin).DotProduct(normal);
                        if (Math.Abs(da) <= eps && Math.Abs(db) <= eps) continue;
                        if (Math.Abs(da) <= eps) hits.Add(RebarTagPlacement.ProjectToView(view, a));
                        else if (Math.Abs(db) <= eps) hits.Add(RebarTagPlacement.ProjectToView(view, b));
                        else if ((da < 0) != (db < 0))
                            hits.Add(RebarTagPlacement.ProjectToView(view, a + (b - a) * (da / (da - db))));
                    }
                }
                if (hits.Count == 0) continue;
                // Pick the intersection of the bar nearest its projected geometric center.
                XYZ center = hits.Aggregate(XYZ.Zero, (sum, p) => sum + p) / hits.Count;
                result.Add(hits.OrderBy(p => p.DistanceTo(center)).First());
            }
            return result;
        }

        private static V3TagBox Box(View view, IndependentTag tag)
        {
            BoundingBoxXYZ box = tag.get_BoundingBox(view);
            if (box == null) throw new InvalidOperationException("Không đọc được BoundingBox của Tag " + tag.Id.Value);
            XYZ right = view.RightDirection.Normalize(), up = view.UpDirection.Normalize();
            var points = new List<XYZ>();
            foreach (double x in new[] { box.Min.X, box.Max.X })
            foreach (double y in new[] { box.Min.Y, box.Max.Y })
            foreach (double z in new[] { box.Min.Z, box.Max.Z })
                points.Add(box.Transform.OfPoint(new XYZ(x, y, z)));
            return new V3TagBox(points.Min(p => p.DotProduct(right)), points.Min(p => p.DotProduct(up)),
                points.Max(p => p.DotProduct(right)), points.Max(p => p.DotProduct(up)));
        }

        internal static List<V3TagBox> ExistingTagBoxes(Document doc, View view)
        {
            doc.Regenerate();
            var tags = new FilteredElementCollector(doc, view.Id).OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>().Where(t => t.OwnerViewId == view.Id).ToList();
            var boxes = new List<V3TagBox>();
            foreach (var tag in tags)
            {
                // Measure existing labels in a rollback-only subtransaction.
                // The stirrup's original leader and head are restored unchanged.
                V3TagBox label;
                using (var probe = new SubTransaction(doc))
                {
                    probe.Start();
                    try
                    {
                        tag.HasLeader = false;
                        doc.Regenerate();
                        label = Box(view, tag);
                    }
                    catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                    catch (Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        label = null;
                    }
                    finally { probe.RollBack(); }
                }
                if (label != null) boxes.Add(label);
                else { doc.Regenerate(); boxes.Add(Box(view, tag)); }
            }
            return boxes;
        }

        // Native tag graphics are not always exposed by Revit. A signed Number
        // type parameter in paper mm allows explicit family-specific calibration.
        internal static bool TryBubbleU(View view, IndependentTag tag, FamilySymbol symbol, out double u)
        {
            XYZ right = view.RightDirection.Normalize();
            u = tag.TagHeadPosition.DotProduct(right);
            var offset = symbol.LookupParameter("KStruct_BubbleOffsetMm");
            if (offset != null && offset.StorageType == StorageType.Double &&
                offset.Definition.GetDataType() == SpecTypeId.Number && offset.HasValue)
            {
                double mm = offset.AsDouble();
                if (!double.IsNaN(mm) && !double.IsInfinity(mm) && Math.Abs(mm) <= 100)
                {
                    u += mm * RebarTagPlacement.PaperMillimetres(view, 1);
                    return true;
                }
            }
            try
            {
                var centers = new List<XYZ>();
                FindBubbleCenters(tag.get_Geometry(new Options { View = view }), view, tag.TagHeadPosition, centers);
                if (centers.Count > 0 && centers.All(p => p.DistanceTo(centers[0]) <=
                    RebarTagPlacement.PaperMillimetres(view, 0.1)))
                {
                    u = centers[0].DotProduct(right);
                    return true;
                }
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            catch (System.InvalidOperationException) { }
            return false;
        }

        private static void FindBubbleCenters(GeometryElement geometry, View view, XYZ head, List<XYZ> centers)
        {
            if (geometry == null) return;
            double paper = RebarTagPlacement.PaperMillimetres(view, 1);
            foreach (GeometryObject obj in geometry)
            {
                if (obj is GeometryInstance instance)
                    FindBubbleCenters(instance.GetInstanceGeometry(), view, head, centers);
                else if (obj is Arc arc &&
                    (!arc.IsBound || Math.Abs(arc.Length - 2 * Math.PI * arc.Radius) <= paper * 0.1) &&
                    arc.Radius >= paper * 0.5 && arc.Radius <= paper * 5 &&
                    Math.Abs(arc.Normal.Normalize().DotProduct(view.ViewDirection.Normalize())) > 0.99 &&
                    arc.Center.DistanceTo(head) <= paper * 20)
                    centers.Add(arc.Center);
            }
        }

        internal sealed class BubbleAlignment
        {
            internal double? AxisU;
            internal bool StirrupPresent;
            internal bool StirrupMeasured;
            internal readonly List<string> Unverified = new List<string>();
        }

        internal static BubbleAlignment Alignment(Document doc, View view, IndependentTag stirrup)
        {
            var result = new BubbleAlignment { StirrupPresent = stirrup != null };
            if (stirrup == null) return result;
            var symbol = doc.GetElement(stirrup.GetTypeId()) as FamilySymbol;
            double axis = stirrup.TagHeadPosition.DotProduct(view.RightDirection.Normalize());
            result.StirrupMeasured = symbol != null && TryBubbleU(view, stirrup, symbol, out axis);
            result.AxisU = axis;
            if (!result.StirrupMeasured)
                result.Unverified.Add(view.Name + ": chưa xác minh tâm Bubble đai; dùng trục Head tạm. Cần hiệu chuẩn KStruct_BubbleOffsetMm.");
            return result;
        }

        internal static void Place(Document doc, View view, IndependentTag tag, Reference reference,
            FamilySymbol symbol, XYZ anchor, XYZ center, double halfWidth, double halfDepth,
            List<V3TagBox> occupied, List<double> placedRows, BubbleAlignment alignment)
        {
            XYZ right = view.RightDirection.Normalize(), up = view.UpDirection.Normalize();
            int side = (int)V3TagPlacement.Resolve(symbol.FamilyName, symbol.Name, V3TagHorizontalSide.Right);
            double anchorV = (anchor - center).DotProduct(up);
            int vertical = V3CompactTagPolicy.VerticalDirection(anchorV);
            double gap = RebarTagPlacement.PaperMillimetres(view, 1);
            double step = RebarTagPlacement.PaperMillimetres(view, V3CompactTagPolicy.SpacingIncrementPaperMm);
            double spacing = RebarTagPlacement.PaperMillimetres(view, V3CompactTagPolicy.RowSpacingPaperMm);
            double horizontal = RebarTagPlacement.PaperMillimetres(view, 5);
            double lift = RebarTagPlacement.PaperMillimetres(view, V3CompactTagPolicy.EdgeOffsetPaperMm);
            double axis = alignment.AxisU ?? (center.DotProduct(right) + side * (halfWidth + horizontal));
            double centerV = center.DotProduct(up);
            double startV = V3CompactTagPolicy.FirstRow(centerV, halfDepth, lift, vertical);
            double rowTolerance = RebarTagPlacement.PaperMillimetres(view, 0.1);
            bool firstRow = !placedRows.Any(v => V3CompactTagPolicy.VerticalDirection(v - centerV) == vertical);
            double candidateV = firstRow ? startV : V3CompactTagPolicy.NextRow(
                startV, centerV, vertical, placedRows, spacing);

            tag.HasLeader = false;
            tag.TagOrientation = TagOrientation.Horizontal;
            XYZ head = anchor + right * (axis - anchor.DotProduct(right)) +
                up * (candidateV - anchor.DotProduct(up));
            tag.TagHeadPosition = head;
            doc.Regenerate();
            bool measured = TryBubbleU(view, tag, symbol, out double measuredU);
            double offsetU = measuredU - head.DotProduct(right);
            head += right * (V3CompactTagPolicy.AlignedHeadU(axis, offsetU) - head.DotProduct(right));
            for (int attempt = 0; attempt <= V3CompactTagPolicy.MaxAdaptiveAttempts; attempt++)
            {
                tag.TagHeadPosition = head;
                doc.Regenerate();
                V3TagBox label = Box(view, tag);
                if (!occupied.Any(b => label.Conflicts(b, gap)))
                {
                    RebarTagPlacement.ApplyHorizontalFreeEnd(doc, view, tag, reference, anchor, head);
                    V3TagValidator.FreeEnd(doc, view, tag, reference, anchor, head, true);
                    if (!V3CompactTagPolicy.IsOutward(anchorV,
                        (tag.TagHeadPosition - center).DotProduct(up), vertical))
                        throw new InvalidOperationException("Tag must remain on its own upper/lower side.");
                    double actualV = tag.GetLeaderElbow(reference).DotProduct(up);
                    if (!V3CompactTagPolicy.IsLockedRow(actualV, head.DotProduct(up), rowTolerance))
                        throw new InvalidOperationException("Tag Engine V1.4: Leader không đúng hàng yêu cầu.");
                    bool finalMeasured = TryBubbleU(view, tag, symbol, out double actualU);
                    if (finalMeasured && !V3CompactTagPolicy.IsLockedRow(actualU, axis, rowTolerance))
                        throw new InvalidOperationException("Tag Engine V1.4: tâm Bubble lệch trục chuẩn.");
                    occupied.Add(label);
                    placedRows.Add(actualV);
                    if (alignment.StirrupPresent && !(measured && finalMeasured))
                        alignment.Unverified.Add(view.Name + " / Tag " + tag.Id.Value + ": chưa xác minh tâm Bubble thép chủ; cần hiệu chuẩn.");
                    return;
                }
                // First row remains locked at 6 mm; do not move the bubble axis.
                if (firstRow) break;
                head += up * (vertical * step);
            }
            throw new InvalidOperationException("Tag Engine V1.4: không đủ chỗ trên trục Bubble; giữ hàng đầu 6 mm, giới hạn tăng 30 mm.");
        }
    }
}
