using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingSheetLayout
    {
        private static double Feet(double mm) => UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);
        internal static void Place(Document doc, ViewSheet sheet, IList<View> views, FootingDrawingProfile profile,
            IList<string> warnings, ViewSchedule rebarSchedule = null)
        {
            if ((views == null || views.Count == 0) && rebarSchedule == null) return;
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
                if (element is ScheduleSheetInstance ssi && ssi.IsTitleblockRevisionSchedule) continue;
                BoundingBoxXYZ box = element.get_BoundingBox(sheet);
                if (box != null) occupied.Add(new Outline(box.Min, box.Max));
            }
            bool hasExistingContent = occupied.Count > 0;
            double gap = Feet(6);
            double vpRight = right;

            if (rebarSchedule != null)
            {
                Outline scheduleExtent = PlaceScheduleOnSheet(doc, sheet, rebarSchedule, left, right, bottom, top,
                    Feet(FootingRebarSchedulePolicy.ClampScheduleWidthMm(profile.ScheduleWidthMm)), gap, occupied, hasExistingContent, warnings);
                if (scheduleExtent != null)
                {
                    occupied.Add(scheduleExtent);
                    if (!hasExistingContent)
                    {
                        double candidateVpRight = scheduleExtent.MinimumPoint.X - gap;
                        if (candidateVpRight - left >= (right - left) * 0.35)
                            vpRight = candidateVpRight;
                    }
                }
            }

            if (views != null && views.Count > 0)
            {
                // Standard pile-cap stack (BOT -> TOP -> MC: 1-1): align in 1 vertical column.
                int columns = views.Count <= 3 ? 1 : 2;
                int rows = (views.Count + columns - 1) / columns;
                double cellWidth = (vpRight - left) / columns, cellHeight = (top - bottom) / rows;
                for (int i = 0; i < views.Count; i++)
                {
                    if (!Viewport.CanAddViewToSheet(doc, sheet.Id, views[i].Id)) throw new InvalidOperationException("Không thể đặt view " + views[i].Name + " lên sheet.");
                    int row = i / columns, col = i % columns;
                    double x0 = left + col * cellWidth + gap / 2, x1 = left + (col + 1) * cellWidth - gap / 2;
                    double y1 = top - row * cellHeight - gap / 2, y0 = top - (row + 1) * cellHeight + gap / 2;
                    XYZ center = new XYZ((x0 + x1) / 2, (y0 + y1) / 2, 0);
                    Viewport viewport = Viewport.Create(doc, sheet.Id, views[i].Id, center);
                    ApplyPreferredViewportType(doc, viewport, views[i]);
                    doc.Regenerate();
                    FootingDrawingViewportTitles.Center(viewport, warnings);
                    Outline extent = Extent(viewport);
                    XYZ extentCenter = (extent.MinimumPoint + extent.MaximumPoint) * 0.5;
                    XYZ targetCenter = center;
                    if (hasExistingContent)
                    {
                        double vpW = extent.MaximumPoint.X - extent.MinimumPoint.X;
                        double vpH = extent.MaximumPoint.Y - extent.MinimumPoint.Y;
                        XYZ freeSlot = FindFreeSlot(left, vpRight, bottom, top, vpW, vpH, gap, occupied);
                        if (freeSlot != null) targetCenter = freeSlot;
                    }
                    viewport.SetBoxCenter(viewport.GetBoxCenter() + targetCenter - new XYZ(extentCenter.X, extentCenter.Y, 0));
                    doc.Regenerate();
                    FootingDrawingViewportTitles.Center(viewport, warnings);
                    extent = Extent(viewport);
                    // Clamp inside the usable area if the viewport fits but its title slightly pushed one edge out.
                    double shiftX = 0, shiftY = 0;
                    if (extent.MinimumPoint.X < left) shiftX = left - extent.MinimumPoint.X;
                    else if (extent.MaximumPoint.X > vpRight) shiftX = vpRight - extent.MaximumPoint.X;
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
                        XYZ freeSlot = FindFreeSlot(left, vpRight, bottom, top, vpW, vpH, gap, occupied);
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
                        (extent.MinimumPoint.X < left || extent.MaximumPoint.X > vpRight || extent.MinimumPoint.Y < bottom || extent.MaximumPoint.Y > top))
                        warnings.Add("View " + views[i].Name + " (1:" + views[i].Scale + ") vượt vùng bố trí trên sheet " + sheet.SheetNumber + "; có thể chỉnh lại vị trí viewport/tiêu đề.");
                    if (occupied.Any(o => Intersects(extent, o, gap / 2)))
                        warnings.Add("View " + views[i].Name + " gần hoặc chạm nội dung khác trên sheet " + sheet.SheetNumber + "; hãy kiểm tra bố cục.");
                    occupied.Add(extent);
                }
            }
            ValidateNoOverlap(doc, sheet, views ?? new List<View>(), warnings, rebarSchedule);
        }

        internal static void PlaceScheduleFallback(Document doc, ViewSheet sheet, ViewSchedule schedule,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            if (doc == null || sheet == null || schedule == null) return;
            doc.Regenerate();
            BoundingBoxUV outline = sheet.Outline;
            double margin = Feet(profile?.SheetMarginMm ?? 10);
            double rightReserve = Feet(profile?.SheetRightReserveMm ?? 70);
            double bottomReserve = Feet(profile?.SheetBottomReserveMm ?? 35);
            double left = outline.Min.U + margin;
            double right = outline.Max.U - margin - rightReserve;
            double bottom = outline.Min.V + margin + bottomReserve;
            double top = outline.Max.V - margin;
            if (right <= left || top <= bottom)
            {
                left = outline.Min.U + Feet(10);
                right = outline.Max.U - Feet(10);
                bottom = outline.Min.V + Feet(10);
                top = outline.Max.V - Feet(10);
            }
            var occupied = sheet.GetAllViewports()
                .Select(id => doc.GetElement(id) as Viewport)
                .Where(vp => vp != null)
                .Select(Extent)
                .ToList();
            double reserveW = Feet(FootingRebarSchedulePolicy.ClampScheduleWidthMm(profile?.ScheduleWidthMm ?? FootingRebarSchedulePolicy.DefaultScheduleWidthMm));
            PlaceScheduleOnSheet(doc, sheet, schedule, left, right, bottom, top, reserveW, Feet(6), occupied, occupied.Count > 0, warnings);
        }

        private static Outline PlaceScheduleOnSheet(Document doc, ViewSheet sheet, ViewSchedule schedule,
            double left, double right, double bottom, double top, double reserveWidth, double gap,
            IList<Outline> occupied, bool hasExistingContent, IList<string> warnings)
        {
            try
            {
                SheetRegionSplit split = FootingRebarSchedulePolicy.SplitSheetForSchedule(left, right, reserveWidth, gap);
                XYZ initialTopLeft = new XYZ(split.ScheduleLeft, top, 0);
                ScheduleSheetInstance instance = ScheduleSheetInstance.Create(doc, sheet.Id, schedule.Id, initialTopLeft);
                doc.Regenerate();
                BoundingBoxXYZ box = instance.get_BoundingBox(sheet);
                if (box == null)
                {
                    warnings?.Add("Đã đặt bảng thống kê '" + schedule.Name + "' lên sheet " + sheet.SheetNumber + " nhưng chưa đo được khung bao.");
                    return null;
                }

                double actualW = box.Max.X - box.Min.X;
                double actualH = box.Max.Y - box.Min.Y;
                double targetMinX = Math.Max(left, right - actualW);
                double targetMaxY = top;

                if (hasExistingContent && actualW > 0 && actualH > 0)
                {
                    XYZ freeCenter = FindFreeSlot(left, right, bottom, top, actualW, actualH, gap, occupied);
                    if (freeCenter != null)
                    {
                        targetMinX = freeCenter.X - actualW * 0.5;
                        targetMaxY = freeCenter.Y + actualH * 0.5;
                    }
                }

                double dx = targetMinX - box.Min.X;
                double dy = targetMaxY - box.Max.Y;
                if (Math.Abs(dx) > 1e-6 || Math.Abs(dy) > 1e-6)
                {
                    instance.Point = instance.Point + new XYZ(dx, dy, 0);
                    doc.Regenerate();
                    box = instance.get_BoundingBox(sheet);
                }

                if (box == null) return null;
                var extent = new Outline(new XYZ(box.Min.X, box.Min.Y, 0), new XYZ(box.Max.X, box.Max.Y, 0));
                if (extent.MinimumPoint.X < left - 1e-4 || extent.MaximumPoint.X > right + 1e-4 ||
                    extent.MinimumPoint.Y < bottom - 1e-4 || extent.MaximumPoint.Y > top + 1e-4)
                {
                    warnings?.Add("Bảng thống kê '" + schedule.Name + "' vượt vùng đặt trên sheet " + sheet.SheetNumber +
                        "; có thể chỉnh lại độ rộng cột hoặc vị trí trên Sheet.");
                }
                if (occupied.Any(o => Intersects(extent, o, gap / 2)))
                {
                    warnings?.Add("Bảng thống kê '" + schedule.Name + "' gần hoặc chạm nội dung khác trên sheet " + sheet.SheetNumber +
                        "; hãy kiểm tra lại bố cục.");
                }
                return extent;
            }
            catch (Exception ex)
            {
                warnings?.Add("Không thể đặt bảng thống kê '" + schedule.Name + "' lên sheet " + sheet.SheetNumber + ": " + ex.Message);
                return null;
            }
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

        internal static void ValidateNoOverlap(Document doc, ViewSheet sheet, IList<View> newViews,
            IList<string> warnings = null, ViewSchedule newSchedule = null)
        {
            doc.Regenerate();
            var newIds = new HashSet<long>((newViews ?? new List<View>()).Select(v => v.Id.Value));
            var ports = sheet.GetAllViewports().Select(id => doc.GetElement(id) as Viewport)
                .Where(v => v != null).ToList();
            var schedules = new FilteredElementCollector(doc, sheet.Id)
                .OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>()
                .Where(s => !s.IsTitleblockRevisionSchedule).ToList();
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
                foreach (ScheduleSheetInstance scheduleInst in schedules)
                {
                    BoundingBoxXYZ sBox = scheduleInst.get_BoundingBox(sheet);
                    if (sBox == null) continue;
                    var sOutline = new Outline(new XYZ(sBox.Min.X, sBox.Min.Y, 0), new XYZ(sBox.Max.X, sBox.Max.Y, 0));
                    if (Intersects(graphic, sOutline, Feet(1)))
                        warnings?.Add("Viewport " +
                            (doc.GetElement(viewport.ViewId)?.Name ?? viewport.ViewId.Value.ToString()) +
                            " chồng lên bảng thống kê trên Sheet " + sheet.SheetNumber +
                            "; có thể kéo tách vị trí trong Revit.");
                }
            }
            if (newSchedule != null)
            {
                foreach (ScheduleSheetInstance scheduleInst in schedules.Where(s => s.ScheduleId.Value == newSchedule.Id.Value))
                {
                    BoundingBoxXYZ sBox = scheduleInst.get_BoundingBox(sheet);
                    if (sBox == null) continue;
                    if (sBox.Min.X < sheetBounds.Min.U || sBox.Max.X > sheetBounds.Max.U ||
                        sBox.Min.Y < sheetBounds.Min.V || sBox.Max.Y > sheetBounds.Max.V)
                        warnings?.Add("Bảng thống kê " + newSchedule.Name +
                            " vượt ra ngoài khổ Sheet " + sheet.SheetNumber +
                            "; có thể chỉnh lại độ rộng cột hoặc vị trí trong Revit.");
                }
            }
        }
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
