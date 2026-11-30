using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace ColumnRebarPro.V3
{
    internal sealed partial class V3DrawingBuilder
    {
        private const double StirrupTagPaperGapMm = 15;

        // Mặt cắt dọc: P/T chọn phía, nhãn đứng không leader tại giữa vùng đai.
        private void TagStirrupByName(Document doc, V3SegmentWork work, ViewSection view, Rebar bar,
                                     FamilySymbol tagSymbol, HashSet<string> spans, List<XYZ> occupiedHeads)
        {
            IList<Curve> first, last;
            try
            {
                var positions = Enumerable.Range(0, bar.NumberOfBarPositions).Where(bar.DoesBarExistAtPosition).ToList();
                if (positions.Count == 0) return;
                first = bar.GetTransformedCenterlineCurves(false, true, true, MultiplanarOption.IncludeOnlyPlanarCurves, positions.First());
                last = bar.GetTransformedCenterlineCurves(false, true, true, MultiplanarOption.IncludeOnlyPlanarCurves, positions.Last());
            }
            catch { return; }
            if (first.Count == 0 || last.Count == 0) return;

            double z0 = first[0].GetEndPoint(0).Z, z1 = last[0].GetEndPoint(0).Z;
            double midZ = (z0 + z1) / 2.0;
            // Các set đai cùng đoạn (ví dụ đai phụ trùng đoạn đai chính) chỉ tag một lần.
            string key = Math.Round(V3Units.Mm(Math.Min(z0, z1)) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                         Math.Round(V3Units.Mm(Math.Max(z0, z1)) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!spans.Add(key)) return;

            var g = work.Geometry;
            XYZ right = view.RightDirection;
            V3TagHorizontalSide side = V3TagPlacement.Resolve(tagSymbol.FamilyName, tagSymbol.Name,
                V3TagHorizontalSide.Left);
            double sign = side == V3TagHorizontalSide.Right ? 1 : -1;
            XYZ center = Project(view, g.At(0, 0, 0));
            XYZ face = center + right * (sign * g.Width / 2);
            XYZ anchor = Project(view, new XYZ(face.X, face.Y, midZ));

            var sub = bar.GetSubelements().FirstOrDefault();
            var reference = sub == null ? new Reference(bar) : sub.GetReference();
            if (!tagSymbol.IsActive) tagSymbol.Activate();
            double centerU = center.DotProduct(right);
            XYZ head = KStruct.Core.RebarTagPlacement.AlignedHead(view, anchor,
                centerU - g.Width / 2, centerU + g.Width / 2,
                StirrupTagPaperGapMm, (int)side);
            var tag = IndependentTag.Create(doc, tagSymbol.Id, view.Id, reference, false,
                TagOrientation.Vertical, head);
            if (tag == null) throw new InvalidOperationException("Không tạo được Tag đai mặt cắt dọc.");
            tag.HasLeader = false;
            tag.TagOrientation = TagOrientation.Vertical;
            tag.TagHeadPosition = head;
            doc.Regenerate();
            if (tag.HasLeader || tag.TagOrientation != TagOrientation.Vertical)
                throw new InvalidOperationException("Tag đai mặt cắt dọc phải đứng và không có Leader.");
            occupiedHeads.Add(head);
        }
    }
}
