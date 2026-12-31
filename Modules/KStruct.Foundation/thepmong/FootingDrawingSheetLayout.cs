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
            double gap = Feet(5);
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
                var createdPorts = new List<Tuple<View, Viewport, double, double>>();
                XYZ tempCenter = new XYZ((left + vpRight) * 0.5, (bottom + top) * 0.5, 0);
                for (int i = 0; i < views.Count; i++)
                {
                    if (!Viewport.CanAddViewToSheet(doc, sheet.Id, views[i].Id))
                        throw new InvalidOperationException("Không thể đặt view " + views[i].Name + " lên sheet.");
                    Viewport viewport = Viewport.Create(doc, sheet.Id, views[i].Id, tempCenter);
                    ApplyPreferredViewportType(doc, viewport, views[i]);
                    doc.Regenerate();
                    FootingDrawingViewportTitles.Center(viewport, warnings);
                    Outline ext = Extent(viewport);
                    double w = ext.MaximumPoint.X - ext.MinimumPoint.X;
                    double h = ext.MaximumPoint.Y - ext.MinimumPoint.Y;
                    createdPorts.Add(Tuple.Create(views[i], viewport, w, h));
                }

                ArrangeViewportsTight(doc, sheet, createdPorts, left, vpRight, bottom, top, gap, occupied, hasExistingContent, warnings);
            }
            ValidateNoOverlap(doc, sheet, views ?? new List<View>(), warnings, rebarSchedule);
        }

        internal static void RelayoutSheet(Document doc, ViewSheet sheet, FootingDrawingProfile profile, IList<string> warnings)
        {
            if (doc == null || sheet == null) return;
            doc.Regenerate();
            BoundingBoxUV outline = sheet.Outline;
            double margin = Feet(profile?.SheetMarginMm ?? 10);
            double rightReserve = Feet(profile?.SheetRightReserveMm ?? 70);
            double bottomReserve = Feet(profile?.SheetBottomReserveMm ?? 35);
            double left = outline.Min.U + margin;
            double right = outline.Max.U - margin - rightReserve;
            double bottom = outline.Min.V + margin + bottomReserve;
            double top = outline.Max.V - margin;
            double gap = Feet(5);

            var occupied = new List<Outline>();
            foreach (Element element in new FilteredElementCollector(doc, sheet.Id).WhereElementIsNotElementType())
            {
                if (element is Viewport || element is FamilyInstance fi && fi.Category?.Id.Value == (long)BuiltInCategory.OST_TitleBlocks) continue;
                if (element is ScheduleSheetInstance ssi && ssi.IsTitleblockRevisionSchedule) continue;
                BoundingBoxXYZ box = element.get_BoundingBox(sheet);
                if (box != null) occupied.Add(new Outline(box.Min, box.Max));
            }

            var ports = new List<Tuple<View, Viewport, double, double>>();
            foreach (ElementId id in sheet.GetAllViewports())
            {
                var vp = doc.GetElement(id) as Viewport;
                if (vp == null) continue;
                var v = doc.GetElement(vp.ViewId) as View;
                FootingDrawingViewportTitles.Center(vp, warnings);
                Outline ext = Extent(vp);
                ports.Add(Tuple.Create(v, vp, ext.MaximumPoint.X - ext.MinimumPoint.X, ext.MaximumPoint.Y - ext.MinimumPoint.Y));
            }
            if (ports.Count == 0) return;

            ArrangeViewportsTight(doc, sheet, ports, left, right, bottom, top, gap, occupied, occupied.Count > 0, warnings);
            ValidateNoOverlap(doc, sheet, ports.Select(p => p.Item1).Where(v => v != null).ToList(), warnings, null);
        }

        private static void ArrangeViewportsTight(
            Document doc,
            ViewSheet sheet,
            List<Tuple<View, Viewport, double, double>> ports,
            double left,
            double vpRight,
            double bottom,
            double top,
            double defaultGap,
            List<Outline> occupied,
            bool hasExistingContent,
            IList<string> warnings)
        {
            if (ports == null || ports.Count == 0) return;
            double usableW = Math.Max(Feet(40), vpRight - left);
            double usableH = Math.Max(Feet(40), top - bottom);

            if (!hasExistingContent)
            {
                // Try tight shelf packing with preferred gap (5mm), then tighter gap (2mm) if needed to fit height.
                List<Tuple<double, double>> bestLayout = null;
                double chosenGap = defaultGap;
                foreach (double tryGap in new[] { defaultGap, Feet(3.0), Feet(2.0) })
                {
                    var candidate = ComputeShelfPositions(ports, left, vpRight, top, tryGap, out double totalH, out double maxRowW);
                    bestLayout = candidate;
                    chosenGap = tryGap;
                    if (totalH <= usableH + 1e-4 && maxRowW <= usableW + 1e-4)
                        break;
                }

                // If 2+ rows slightly exceed usableH, expand toward sheet top/bottom margin (keeping 10mm from sheet edge) rather than overlapping.
                BoundingBoxUV sheetOl = sheet.Outline;
                double hardTop = sheetOl.Max.V - Feet(8);
                double hardBottom = sheetOl.Min.V + Feet(10);
                double layoutMinY = double.MaxValue, layoutMaxY = double.MinValue;
                for (int i = 0; i < ports.Count; i++)
                {
                    double cy = bestLayout[i].Item2;
                    double hh = ports[i].Item4 * 0.5;
                    if (cy - hh < layoutMinY) layoutMinY = cy - hh;
                    if (cy + hh > layoutMaxY) layoutMaxY = cy + hh;
                }
                double shiftY = 0;
                if (layoutMinY < bottom && layoutMaxY + (bottom - layoutMinY) <= hardTop)
                    shiftY = Math.Min(hardTop - layoutMaxY, bottom - layoutMinY);
                else if (layoutMinY < hardBottom && layoutMaxY < hardTop)
                    shiftY = Math.Min(hardTop - layoutMaxY, hardBottom - layoutMinY);

                for (int i = 0; i < ports.Count; i++)
                {
                    Viewport vp = ports[i].Item2;
                    XYZ targetCenter = new XYZ(bestLayout[i].Item1, bestLayout[i].Item2 + shiftY, 0);
                    MoveViewportExtentCenterTo(doc, vp, targetCenter, warnings);
                    Outline ext = Extent(vp);
                    occupied.Add(ext);
                }
                return;
            }

            // Sheet already has other content: pack tightly into free slots without overlapping.
            for (int i = 0; i < ports.Count; i++)
            {
                View view = ports[i].Item1;
                Viewport vp = ports[i].Item2;
                double vpW = ports[i].Item3, vpH = ports[i].Item4;
                XYZ freeSlot = FindFreeSlot(left, vpRight, bottom, top, vpW, vpH, defaultGap, occupied)
                    ?? FindFreeSlot(left, vpRight, sheet.Outline.Min.V + Feet(10), sheet.Outline.Max.V - Feet(8), vpW, vpH, Feet(2), occupied);
                if (freeSlot != null)
                    MoveViewportExtentCenterTo(doc, vp, freeSlot, warnings);
                Outline ext = Extent(vp);
                if (occupied.Any(o => Intersects(ext, o, Feet(0.5))))
                    warnings?.Add("View " + (view?.Name ?? vp.Id.Value.ToString()) + " gần hoặc chạm nội dung khác trên sheet " + sheet.SheetNumber + "; hãy kiểm tra bố cục.");
                occupied.Add(ext);
            }
        }

        private static List<Tuple<double, double>> ComputeShelfPositions(
            List<Tuple<View, Viewport, double, double>> ports,
            double left,
            double right,
            double top,
            double gap,
            out double totalHeight,
            out double maxRowWidth)
        {
            var result = new List<Tuple<double, double>>(ports.Count);
            double cursorX = left;
            double rowTopY = top;
            double rowH = 0;
            maxRowWidth = 0;

            for (int i = 0; i < ports.Count; i++)
            {
                double w = ports[i].Item3;
                double h = ports[i].Item4;
                if (cursorX > left + 1e-6 && cursorX + w > right + 1e-4)
                {
                    maxRowWidth = Math.Max(maxRowWidth, cursorX - gap - left);
                    rowTopY -= (rowH + gap);
                    cursorX = left;
                    rowH = 0;
                }
                double cx = cursorX + w * 0.5;
                double cy = rowTopY - h * 0.5;
                result.Add(Tuple.Create(cx, cy));
                cursorX += w + gap;
                if (h > rowH) rowH = h;
            }
            maxRowWidth = Math.Max(maxRowWidth, Math.Max(0, cursorX - gap - left));
            totalHeight = top - (rowTopY - rowH);
            return result;
        }

        private static void MoveViewportExtentCenterTo(Document doc, Viewport viewport, XYZ targetCenter, IList<string> warnings)
        {
            Outline ext = Extent(viewport);
            XYZ curCenter = (ext.MinimumPoint + ext.MaximumPoint) * 0.5;
            XYZ delta = targetCenter - new XYZ(curCenter.X, curCenter.Y, 0);
            if (delta.GetLength() > 1e-6)
            {
                viewport.SetBoxCenter(viewport.GetBoxCenter() + delta);
                doc.Regenerate();
                FootingDrawingViewportTitles.Center(viewport, warnings);
            }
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
            int stepsX = 24, stepsY = 20;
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
                    if (Intersects(graphic, Extent(other), Feet(0.2)))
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
