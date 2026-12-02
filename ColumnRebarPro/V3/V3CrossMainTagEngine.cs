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

        private static V3TagBox Box(View view, Element tag)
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

        // Revit can include invisible leader/host extents in a tag's element box.
        // Measure two leaderless positions in a rollback-only probe. Moving the
        // head while holding the host fixed separates head-following extents
        // from stationary extents; never invent a clipped label size.
        private static V3TagBox MeasureLabel(Document doc, View view, IndependentTag tag)
        {
            XYZ right = view.RightDirection.Normalize(), up = view.UpDirection.Normalize();
            double delta = RebarTagPlacement.PaperMillimetres(view, 60);
            double tol = RebarTagPlacement.PaperMillimetres(view, 0.1);
            using (var probe = new SubTransaction(doc))
            {
                probe.Start();
                try
                {
                    tag.HasLeader = false;
                    XYZ head = tag.TagHeadPosition;
                    doc.Regenerate();
                    V3TagBox original = Box(view, tag);
                    tag.TagHeadPosition = head + right * delta + up * delta;
                    doc.Regenerate();
                    V3TagBox positive = Box(view, tag);
                    tag.TagHeadPosition = head - right * delta - up * delta;
                    doc.Regenerate();
                    V3TagBox negative = Box(view, tag);
                    V3TagBox label;
                    if (V3TagBox.TryRecoverMovingLabel(original, positive, negative,
                        delta, tol, out label))
                        return label;
                    // A failed measurement is not evidence of a collision.
                    // Preserve the draft workflow and require manual inspection.
                    throw new InvalidOperationException("Tag " + tag.Id.Value +
                        ": không tách được BoundingBox nhãn khỏi Leader/Host; cần kiểm tra Family.");
                }
                finally
                {
                    if (probe.GetStatus() == TransactionStatus.Started) probe.RollBack();
                }
            }
        }

        internal static List<V3TagBox> ExistingTagBoxes(Document doc, View view)
        {
            doc.Regenerate();
            var tags = new FilteredElementCollector(doc, view.Id).OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>().Where(t => t.OwnerViewId == view.Id).ToList();
            var boxes = new List<V3TagBox>();
            foreach (var tag in tags)
            {
                // No committed edits to existing stirrup tags.
                try { boxes.Add(MeasureLabel(doc, view, tag)); }
                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { doc.Regenerate(); boxes.Add(Box(view, tag)); }
                catch (System.InvalidOperationException) { doc.Regenerate(); boxes.Add(Box(view, tag)); }
            }
            // Section dimensions are created before the tags and their text and
            // witness lines occupy real space in this view. Treat their complete
            // view-specific bounds as obstacles, not just other tag labels.
            foreach (var dimension in new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Dimension)).Cast<Dimension>()
                .Where(d => d.OwnerViewId == view.Id))
            {
                if (dimension.get_BoundingBox(view) != null)
                    boxes.Add(Box(view, dimension));
            }
            return boxes;
        }

        internal static void Place(Document doc, View view, IndependentTag tag, Reference reference,
            FamilySymbol symbol, XYZ anchor, XYZ center, double halfWidth, double halfDepth, List<V3TagBox> occupied, List<double> placedRows, List<XYZ> placedHeads)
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
            double maxExtra = RebarTagPlacement.PaperMillimetres(view, 30);
            double u = center.DotProduct(right) + side * (halfWidth + horizontal);
            double centerV = center.DotProduct(up);
            double startV = V3CompactTagPolicy.FirstRow(centerV, halfDepth, lift, vertical);
            double rowTolerance = RebarTagPlacement.PaperMillimetres(view, 0.1);
            bool firstRow = !placedRows.Any(v => V3CompactTagPolicy.VerticalDirection(v - centerV) == vertical);
            // Reserve the first row exactly at 6 mm. For later tags start just
            // outside the previous outermost row, then resolve label collisions.
            double candidateV = firstRow ? startV : V3CompactTagPolicy.NextRow(
                startV, centerV, vertical, placedRows, spacing);

            // Reuse the first row's horizontal axis for subsequent rows in that half.
            if (!firstRow)
            {
                var previous = placedHeads.First(p => V3CompactTagPolicy.VerticalDirection(p.DotProduct(up) - centerV) == vertical);
                u = previous.DotProduct(right);
            }
            XYZ head = anchor + right * (u - anchor.DotProduct(right)) +
                up * (candidateV - anchor.DotProduct(up));

            // Measure label geometry without leader, to avoid treating the leader
            // itself as text. Re-enable and validate the requested Free End afterwards.
            tag.HasLeader = false;
            tag.TagOrientation = TagOrientation.Horizontal;
            double maxHorizontal = RebarTagPlacement.PaperMillimetres(view, 30);
            double horizontalShift = 0;
            for (int attempt = 0; attempt <= 30; attempt++)
            {
                if (Math.Abs(head.DotProduct(up) - candidateV) > maxExtra + rowTolerance) break;
                tag.TagHeadPosition = head;
                doc.Regenerate();
                V3TagBox label = MeasureLabel(doc, view, tag);
                var collisions = occupied.Where(b => label.Conflicts(b, gap)).ToList();
                if (collisions.Count == 0)
                {
                    RebarTagPlacement.ApplyHorizontalFreeEnd(doc, view, tag, reference, anchor, head);
                    V3TagValidator.FreeEnd(doc, view, tag, reference, anchor, head, true);
                    if (!V3CompactTagPolicy.IsOutward(anchorV,
                        (tag.TagHeadPosition - center).DotProduct(up), vertical))
                        throw new InvalidOperationException("Tag must remain on its own upper/lower side.");
                    double actualV = tag.GetLeaderElbow(reference).DotProduct(up);
                    if (!V3CompactTagPolicy.IsLockedRow(actualV, head.DotProduct(up), rowTolerance))
                        throw new InvalidOperationException("Tag Engine V1.3.2: Leader không nằm đúng hàng yêu cầu tại " + view.Name);
                    occupied.Add(label);
                    placedRows.Add(actualV);
                    placedHeads.Add(tag.TagHeadPosition);
                    return;
                }
                // Keep the first row's V fixed; search outward in U instead.
                if (firstRow)
                {
                    double move = step;
                    horizontalShift += move;
                    if (horizontalShift > maxHorizontal) break;
                    head += right * (side * move);
                    continue;
                }
                head += up * (vertical * step);
            }
            throw new InvalidOperationException("KStruct Tag Engine V1.3.2: không đủ chỗ bố trí Tag trong giới hạn 30 mm trên giấy tại " + view.Name);
        }
    }
}
