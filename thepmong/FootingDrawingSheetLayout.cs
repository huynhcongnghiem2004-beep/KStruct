using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingSheetLayout
    {
        private static double Feet(double mm) => UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);
        internal static void Place(Document doc, ViewSheet sheet, IList<View> views, FootingDrawingProfile profile, IList<string> warnings)
        {
            if (views == null || views.Count == 0) return;
            doc.Regenerate();
            BoundingBoxUV outline = sheet.Outline;
            double left = outline.Min.U + Feet(profile.SheetMarginMm), right = outline.Max.U - Feet(profile.SheetMarginMm + profile.SheetRightReserveMm);
            double bottom = outline.Min.V + Feet(profile.SheetMarginMm + profile.SheetBottomReserveMm), top = outline.Max.V - Feet(profile.SheetMarginMm);
            if (right <= left || top <= bottom) throw new InvalidOperationException("Vùng đặt view không hợp lệ; hãy chỉnh lề/khung tên.");
            var occupied = new List<Outline>();
            foreach (ElementId id in sheet.GetAllViewports()) occupied.Add(Extent((Viewport)doc.GetElement(id)));
            foreach (Element element in new FilteredElementCollector(doc, sheet.Id).WhereElementIsNotElementType())
            {
                if (element is Viewport || element is FamilyInstance fi && fi.Category?.Id.Value == (long)BuiltInCategory.OST_TitleBlocks) continue;
                BoundingBoxXYZ box = element.get_BoundingBox(sheet);
                if (box != null) occupied.Add(new Outline(box.Min, box.Max));
            }
            int columns = Math.Min(2, views.Count), rows = (views.Count + columns - 1) / columns;
            double cellWidth = (right - left) / columns, cellHeight = (top - bottom) / rows, gap = Feet(6);
            bool hasExistingContent = occupied.Count > 0;
            for (int i = 0; i < views.Count; i++)
            {
                if (!Viewport.CanAddViewToSheet(doc, sheet.Id, views[i].Id)) throw new InvalidOperationException("Không thể đặt view " + views[i].Name + " lên sheet.");
                int row = i / columns, col = i % columns;
                double x0 = left + col * cellWidth + gap / 2, x1 = left + (col + 1) * cellWidth - gap / 2;
                double y1 = top - row * cellHeight - gap / 2, y0 = top - (row + 1) * cellHeight + gap / 2;
                XYZ center = new XYZ((x0+x1)/2, (y0+y1)/2, 0);
                Viewport viewport = Viewport.Create(doc, sheet.Id, views[i].Id, center);
                doc.Regenerate();
                FootingDrawingViewportTitles.Center(viewport, warnings);
                Outline extent = Extent(viewport);
                XYZ extentCenter = (extent.MinimumPoint + extent.MaximumPoint) * 0.5;
                XYZ targetCenter = center;
                if (hasExistingContent)
                {
                    double vpW = extent.MaximumPoint.X - extent.MinimumPoint.X;
                    double vpH = extent.MaximumPoint.Y - extent.MinimumPoint.Y;
                    XYZ freeSlot = FindFreeSlot(left, right, bottom, top, vpW, vpH, gap, occupied);
                    if (freeSlot != null) targetCenter = freeSlot;
                }
                viewport.SetBoxCenter(viewport.GetBoxCenter() + targetCenter - new XYZ(extentCenter.X, extentCenter.Y, 0));
                doc.Regenerate();
                FootingDrawingViewportTitles.Center(viewport, warnings);
                extent = Extent(viewport);
                // Clamp inside the usable area if the viewport fits but its title slightly pushed one edge out.
                double shiftX = 0, shiftY = 0;
                if (extent.MinimumPoint.X < left) shiftX = left - extent.MinimumPoint.X;
                else if (extent.MaximumPoint.X > right) shiftX = right - extent.MaximumPoint.X;
                if (extent.MinimumPoint.Y < bottom) shiftY = bottom - extent.MinimumPoint.Y;
                else if (extent.MaximumPoint.Y > top) shiftY = top - extent.MaximumPoint.Y;
                if (Math.Abs(shiftX) > 1e-6 || Math.Abs(shiftY) > 1e-6)
                {
                    viewport.SetBoxCenter(viewport.GetBoxCenter() + new XYZ(shiftX, shiftY, 0));
                    doc.Regenerate();
                    FootingDrawingViewportTitles.Center(viewport, warnings);
                    extent = Extent(viewport);
                }
                if (occupied.Any(o => Intersects(extent, o, gap / 2)))
                {
                    double vpW = extent.MaximumPoint.X - extent.MinimumPoint.X;
                    double vpH = extent.MaximumPoint.Y - extent.MinimumPoint.Y;
                    XYZ freeSlot = FindFreeSlot(left, right, bottom, top, vpW, vpH, gap, occupied);
                    if (freeSlot != null)
                    {
                        XYZ curCenter = (extent.MinimumPoint + extent.MaximumPoint) * 0.5;
                        viewport.SetBoxCenter(viewport.GetBoxCenter() + freeSlot - new XYZ(curCenter.X, curCenter.Y, 0));
                        doc.Regenerate();
                        FootingDrawingViewportTitles.Center(viewport, warnings);
                        extent = Extent(viewport);
                    }
                }
                if (!hasExistingContent && !occupied.Any(o => Intersects(extent, o, gap / 2)) &&
                    (extent.MinimumPoint.X < left || extent.MaximumPoint.X > right || extent.MinimumPoint.Y < bottom || extent.MaximumPoint.Y > top))
                    warnings.Add("View " + views[i].Name + " (1:" + views[i].Scale + ") vượt vùng bố trí trên sheet " + sheet.SheetNumber + "; có thể chỉnh lại vị trí viewport/tiêu đề.");
                if (occupied.Any(o => Intersects(extent, o, gap / 2)))
                    warnings.Add("View " + views[i].Name + " gần hoặc chạm nội dung khác trên sheet " + sheet.SheetNumber + "; hãy kiểm tra bố cục.");
                occupied.Add(extent);
            }
            ValidateNoOverlap(doc, sheet, views, warnings);
        }

        private static XYZ FindFreeSlot(double left, double right, double bottom, double top,
            double vpW, double vpH, double gap, IList<Outline> occupied)
        {
            double halfW = vpW * 0.5, halfH = vpH * 0.5;
            double minCx = left + halfW, maxCx = right - halfW;
            double minCy = bottom + halfH, maxCy = top - halfH;
            if (minCx > maxCx || minCy > maxCy) return null;
            int stepsX = 12, stepsY = 10;
            for (int ry = 0; ry <= stepsY; ry++)
            {
                double cy = maxCy - (maxCy - minCy) * ry / stepsY;
                for (int rx = 0; rx <= stepsX; rx++)
                {
                    double cx = minCx + (maxCx - minCx) * rx / stepsX;
                    var candidate = new Outline(new XYZ(cx - halfW, cy - halfH, 0), new XYZ(cx + halfW, cy + halfH, 0));
                    if (!occupied.Any(o => Intersects(candidate, o, gap * 0.5)))
                        return new XYZ(cx, cy, 0);
                }
            }
            return null;
        }

        internal static void ValidateNoOverlap(Document doc, ViewSheet sheet, IList<View> newViews, IList<string> warnings = null)
        {
            doc.Regenerate();
            var newIds = new HashSet<long>(newViews.Select(v => v.Id.Value));
            var ports = sheet.GetAllViewports().Select(id => doc.GetElement(id) as Viewport)
                .Where(v => v != null).ToList();
            BoundingBoxUV sheetBounds = sheet.Outline;
            foreach (Viewport viewport in ports.Where(v => newIds.Contains(v.ViewId.Value)))
            {
                Outline graphic = Extent(viewport);
                if (graphic.MinimumPoint.X < sheetBounds.Min.U || graphic.MaximumPoint.X > sheetBounds.Max.U ||
                    graphic.MinimumPoint.Y < sheetBounds.Min.V || graphic.MaximumPoint.Y > sheetBounds.Max.V)
                    warnings?.Add("View " +
                        (doc.GetElement(viewport.ViewId)?.Name ?? viewport.ViewId.Value.ToString()) +
                        " vượt ra ngoài khổ Sheet " + sheet.SheetNumber +
                        "; có thể chỉnh lại vị trí hoặc tỷ lệ trong Revit.");
                foreach (Viewport other in ports.Where(v => v.Id.Value > viewport.Id.Value))
                    if (Intersects(graphic, Extent(other), Feet(1)))
                        warnings?.Add("Viewport " + viewport.Id.Value +
                            " chồng lên Viewport " + other.Id.Value + " trên Sheet " +
                            sheet.SheetNumber + "; có thể kéo tách vị trí trong Revit.");
            }
        }
        private static Outline Extent(Viewport viewport)
        {
            Outline a = viewport.GetBoxOutline(), b = viewport.GetLabelOutline();
            if (b == null || b.MaximumPoint.DistanceTo(b.MinimumPoint) < 1e-6) return a;
            return new Outline(new XYZ(Math.Min(a.MinimumPoint.X,b.MinimumPoint.X),Math.Min(a.MinimumPoint.Y,b.MinimumPoint.Y),0),
                new XYZ(Math.Max(a.MaximumPoint.X,b.MaximumPoint.X),Math.Max(a.MaximumPoint.Y,b.MaximumPoint.Y),0));
        }
        private static bool Intersects(Outline a, Outline b, double gap) =>
            a.MinimumPoint.X < b.MaximumPoint.X + gap && a.MaximumPoint.X > b.MinimumPoint.X - gap &&
            a.MinimumPoint.Y < b.MaximumPoint.Y + gap && a.MaximumPoint.Y > b.MinimumPoint.Y - gap;
    }
}
