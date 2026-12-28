using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.Core.Layout
{
    /// <summary>
    /// Shared KStruct tight non-overlapping shelf packer for sheet Viewports.
    /// Packs viewports snugly using their real rendered extents (BoxOutline + LabelOutline)
    /// with minimal clean gaps (5 mm -> 3 mm -> 2 mm) so views neither overlap nor waste space.
    /// </summary>
    internal static class TightSheetPacker
    {
        private static double Feet(double mm) => UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);

        internal static void ApplyPreferredViewportType(Document doc, Viewport viewport, View view)
        {
            if (doc == null || viewport == null || view == null) return;
            bool isSection = view is ViewSection && !view.IsCallout;
            string preferred = isSection ? "BS - Tên view MC" : "BS - Tên view MB, MĐ";
            try
            {
                var validTypes = viewport.GetValidTypes();
                ElementId match = validTypes.FirstOrDefault(id =>
                {
                    Element t = doc.GetElement(id);
                    return t != null && string.Equals(t.Name, preferred, StringComparison.OrdinalIgnoreCase);
                });
                if (match != null && match != ElementId.InvalidElementId && viewport.GetTypeId() != match)
                    viewport.ChangeTypeId(match);
            }
            catch { }
        }

        internal static void PackViewports(
            Document doc,
            ViewSheet sheet,
            IList<Viewport> viewports,
            double marginMm = 10.0,
            double rightReserveMm = 70.0,
            double bottomReserveMm = 35.0,
            double preferredGapMm = 5.0,
            bool preserveExistingTypes = false)
        {
            if (doc == null || sheet == null || viewports == null || viewports.Count == 0)
                return;

            doc.Regenerate();
            BoundingBoxUV outline = sheet.Outline;
            double left = outline.Min.U + Feet(marginMm);
            double right = outline.Max.U - Feet(marginMm + rightReserveMm);
            double bottom = outline.Min.V + Feet(marginMm + bottomReserveMm);
            double top = outline.Max.V - Feet(marginMm);
            if (right <= left || top <= bottom)
            {
                left = outline.Min.U + Feet(10);
                right = outline.Max.U - Feet(10);
                bottom = outline.Min.V + Feet(10);
                top = outline.Max.V - Feet(10);
            }

            var items = new List<Tuple<Viewport, double, double>>();
            if (!preserveExistingTypes)
            {
                foreach (Viewport vp in viewports.Where(v => v != null))
                {
                    View view = doc.GetElement(vp.ViewId) as View;
                    ApplyPreferredViewportType(doc, vp, view);
                }
            }
            doc.Regenerate();

            // Center every viewport's title label horizontally beneath its own view box before measuring extents.
            foreach (Viewport vp in viewports.Where(v => v != null))
                CenterViewportLabel(vp);
            doc.Regenerate();

            foreach (Viewport vp in viewports.Where(v => v != null))
            {
                Outline ext = Extent(vp);
                double w = Math.Max(Feet(5), ext.MaximumPoint.X - ext.MinimumPoint.X);
                double h = Math.Max(Feet(5), ext.MaximumPoint.Y - ext.MinimumPoint.Y);
                items.Add(Tuple.Create(vp, w, h));
            }
            if (items.Count == 0) return;

            double usableW = Math.Max(Feet(40), right - left);
            double usableH = Math.Max(Feet(40), top - bottom);

            List<Tuple<double, double>> bestLayout = null;
            foreach (double gap in new[] { Feet(preferredGapMm), Feet(3.0), Feet(2.0) })
            {
                var candidate = ComputeShelfPositions(items, left, right, top, gap, out double totalH, out double maxRowW);
                bestLayout = candidate;
                if (totalH <= usableH + 1e-4 && maxRowW <= usableW + 1e-4)
                    break;
            }

            double hardTop = outline.Max.V - Feet(8);
            double hardBottom = outline.Min.V + Feet(10);
            double layoutMinY = double.MaxValue, layoutMaxY = double.MinValue;
            for (int i = 0; i < items.Count; i++)
            {
                double cy = bestLayout[i].Item2;
                double hh = items[i].Item3 * 0.5;
                if (cy - hh < layoutMinY) layoutMinY = cy - hh;
                if (cy + hh > layoutMaxY) layoutMaxY = cy + hh;
            }

            double shiftY = 0;
            if (layoutMinY < bottom && layoutMaxY + (bottom - layoutMinY) <= hardTop)
                shiftY = Math.Min(hardTop - layoutMaxY, bottom - layoutMinY);
            else if (layoutMinY < hardBottom && layoutMaxY < hardTop)
                shiftY = Math.Min(hardTop - layoutMaxY, hardBottom - layoutMinY);

            for (int i = 0; i < items.Count; i++)
            {
                Viewport vp = items[i].Item1;
                XYZ target = new XYZ(bestLayout[i].Item1, bestLayout[i].Item2 + shiftY, 0);
                Outline ext = Extent(vp);
                XYZ cur = (ext.MinimumPoint + ext.MaximumPoint) * 0.5;
                XYZ delta = target - new XYZ(cur.X, cur.Y, 0);
                if (delta.GetLength() > 1e-6)
                    vp.SetBoxCenter(vp.GetBoxCenter() + delta);
            }
            doc.Regenerate();

            // Re-center labels after moving viewports to guarantee exact horizontal alignment.
            foreach (Viewport vp in viewports.Where(v => v != null))
                CenterViewportLabel(vp);
            doc.Regenerate();
        }

        internal static void CenterViewportLabel(Viewport viewport, double gapBelowMm = 4.0)
        {
            if (viewport == null) return;
            try
            {
                Outline box = viewport.GetBoxOutline();
                Outline lbl = viewport.GetLabelOutline();
                if (box == null || lbl == null) return;
                if (lbl.MaximumPoint.DistanceTo(lbl.MinimumPoint) < 1e-6) return;

                double boxCenterX = (box.MinimumPoint.X + box.MaximumPoint.X) * 0.5;
                double lblCenterX = (lbl.MinimumPoint.X + lbl.MaximumPoint.X) * 0.5;
                double dx = boxCenterX - lblCenterX;

                double dy = 0.0;
                double currentGap = box.MinimumPoint.Y - lbl.MaximumPoint.Y;
                double desiredGap = Feet(gapBelowMm);
                if (currentGap < 0 || currentGap > Feet(12.0))
                    dy = currentGap - desiredGap;

                if (Math.Abs(dx) > 1e-5 || Math.Abs(dy) > 1e-5)
                {
                    XYZ cur = viewport.LabelOffset;
                    viewport.LabelOffset = new XYZ(cur.X + dx, cur.Y + dy, cur.Z);
                }
            }
            catch { }
        }

        private static List<Tuple<double, double>> ComputeShelfPositions(
            List<Tuple<Viewport, double, double>> items,
            double left,
            double right,
            double top,
            double gap,
            out double totalHeight,
            out double maxRowWidth)
        {
            var result = new List<Tuple<double, double>>(items.Count);
            double cursorX = left;
            double rowTopY = top;
            double rowH = 0;
            int rowStart = 0;
            maxRowWidth = 0;

            void CenterRow(int startIdx, int endIdxExclusive, double rowW)
            {
                double usableW = right - left;
                double shiftX = Math.Max(0.0, (usableW - rowW) * 0.5);
                if (shiftX <= 1e-6) return;
                for (int k = startIdx; k < endIdxExclusive; k++)
                    result[k] = Tuple.Create(result[k].Item1 + shiftX, result[k].Item2);
            }

            for (int i = 0; i < items.Count; i++)
            {
                double w = items[i].Item2;
                double h = items[i].Item3;
                if (cursorX > left + 1e-6 && cursorX + w > right + 1e-4)
                {
                    double rowW = cursorX - gap - left;
                    maxRowWidth = Math.Max(maxRowWidth, rowW);
                    CenterRow(rowStart, i, rowW);
                    rowTopY -= (rowH + gap);
                    cursorX = left;
                    rowH = 0;
                    rowStart = i;
                }
                result.Add(Tuple.Create(cursorX + w * 0.5, rowTopY - h * 0.5));
                cursorX += w + gap;
                if (h > rowH) rowH = h;
            }

            double lastRowW = Math.Max(0, cursorX - gap - left);
            maxRowWidth = Math.Max(maxRowWidth, lastRowW);
            CenterRow(rowStart, items.Count, lastRowW);
            totalHeight = top - (rowTopY - rowH);
            return result;
        }

        private static Outline Extent(Viewport viewport)
        {
            Outline a = viewport.GetBoxOutline();
            Outline b = viewport.GetLabelOutline();
            if (b == null || b.MaximumPoint.DistanceTo(b.MinimumPoint) < 1e-6) return a;
            return new Outline(
                new XYZ(Math.Min(a.MinimumPoint.X, b.MinimumPoint.X), Math.Min(a.MinimumPoint.Y, b.MinimumPoint.Y), 0),
                new XYZ(Math.Max(a.MaximumPoint.X, b.MaximumPoint.X), Math.Max(a.MaximumPoint.Y, b.MaximumPoint.Y), 0));
        }
    }
}
