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
            return new FilteredElementCollector(doc, view.Id).OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>().Where(t => t.OwnerViewId == view.Id)
                .Select(t => Box(view, t)).ToList();
        }

        internal static void Place(Document doc, View view, IndependentTag tag, Reference reference,
            FamilySymbol symbol, XYZ anchor, XYZ center, double halfWidth, double halfDepth, List<V3TagBox> occupied, List<double> placedRows)
        {
            XYZ right = view.RightDirection.Normalize(), up = view.UpDirection.Normalize();
            int side = (int)V3TagPlacement.Resolve(symbol.FamilyName, symbol.Name, V3TagHorizontalSide.Right);
            double anchorV = (anchor - center).DotProduct(up);
            int vertical = V3CompactTagPolicy.VerticalDirection(anchorV);
            double gap = RebarTagPlacement.PaperMillimetres(view, 1);
            double step = RebarTagPlacement.PaperMillimetres(view, 0.5);
            double horizontal = RebarTagPlacement.PaperMillimetres(view, 5);
            double lift = RebarTagPlacement.PaperMillimetres(view, V3CompactTagPolicy.EdgeOffsetPaperMm);
            double maxExtra = RebarTagPlacement.PaperMillimetres(view, 30);
            double u = center.DotProduct(right) + side * (halfWidth + horizontal);
            double centerV = center.DotProduct(up);
            double startV = V3CompactTagPolicy.FirstRow(centerV, halfDepth, lift, vertical);
            double rowTolerance = RebarTagPlacement.PaperMillimetres(view, 0.1);
            bool firstRow = !placedRows.Any(v => V3CompactTagPolicy.VerticalDirection(v - centerV) == vertical);
            // Reserve the first row exactly at 6 mm. For later tags start just
            // outside the previous outermost row, then resolve label collisions.
            double candidateV = firstRow ? startV : V3CompactTagPolicy.NextRow(
                startV, centerV, vertical, placedRows, step);

            XYZ head = anchor + right * (u - anchor.DotProduct(right)) +
                up * (candidateV - anchor.DotProduct(up));

            // Measure label geometry without leader, to avoid treating the leader
            // itself as text. Re-enable and validate the requested Free End afterwards.
            tag.HasLeader = false;
            tag.TagOrientation = TagOrientation.Horizontal;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                if (Math.Abs(head.DotProduct(up) - startV) > maxExtra) break;
                tag.TagHeadPosition = head;
                doc.Regenerate();
                V3TagBox label = Box(view, tag);
                var collisions = occupied.Where(b => label.Conflicts(b, gap)).ToList();
                if (firstRow || collisions.Count == 0)
                {
                    // A locked first row must not silently move. Reject an actual
                    // collision rather than breaking the requested edge distance.
                    if (firstRow && collisions.Count != 0)
                        throw new InvalidOperationException("Tag Engine V1.3: hàng Tag khóa 6 mm bị va chạm tại " + view.Name);
                    RebarTagPlacement.ApplyHorizontalFreeEnd(doc, view, tag, reference, anchor, head);
                    V3TagValidator.FreeEnd(doc, view, tag, reference, anchor, head, true);
                    if (!V3CompactTagPolicy.IsOutward(anchorV,
                        (tag.TagHeadPosition - center).DotProduct(up), vertical))
                        throw new InvalidOperationException("Tag must remain on its own upper/lower side.");
                    double actualV = tag.GetLeaderElbow(reference).DotProduct(up);
                    if (firstRow && !V3CompactTagPolicy.IsLockedRow(actualV, startV, rowTolerance))
                        throw new InvalidOperationException("Tag Engine V1.3: Leader không nằm đúng hàng 6 mm tại " + view.Name);
                    occupied.Add(label);
                    placedRows.Add(actualV);
                    return;
                }
                double shift = vertical > 0
                    ? collisions.Max(b => b.MaxV) + gap - label.MinV
                    : label.MaxV - collisions.Min(b => b.MinV) + gap;
                head += up * (vertical * Math.Max(step, shift + gap * 0.01));
            }
            throw new InvalidOperationException("KStruct Tag Engine V1.3: không đủ chỗ bố trí Tag gọn trong giới hạn 30 mm trên giấy tại " + view.Name);
        }
    }
}
