using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SDK_HD.KStruct.RevitPreview
{
    public sealed class BeamRebarSimSupport
    {
        public double StartMm { get; set; }
        public double EndMm { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public string Kind { get; set; }
        public string Label { get; set; }
        public string AxisLabel { get; set; }
    }

    public sealed class BeamRebarSimBar
    {
        public string Key { get; set; }
        public string Caption { get; set; }
        public string BarLabel { get; set; }
        public int Count { get; set; }
        public bool IsTop { get; set; }
        public bool IsSide { get; set; }
        public int LayerIndex { get; set; }
        public double StartMm { get; set; }
        public double EndMm { get; set; }
        public double HookDownMm { get; set; }
    }

    public sealed class BeamRebarSimulationInput
    {
        public string SheetNumber { get; set; } = "KC-D01";
        public string SheetName { get; set; } = "THEP DAM";
        public double BeamLengthMm { get; set; }
        public double BeamWidthMm { get; set; }
        public double BeamHeightMm { get; set; }
        public double CoverMm { get; set; } = 30;
        public bool UseZonedTies { get; set; }
        public double TieSpacingMm { get; set; } = 150;
        public double TieEndSpacingMm { get; set; } = 100;
        public double TieMiddleSpacingMm { get; set; } = 200;
        public double TieEndZoneLengthMm { get; set; } = 1000;
        public double StirrupSupportOffsetMm { get; set; } = 50;
        public string TieLabel { get; set; } = "Ø8";
        public string ActiveGroupKey { get; set; }
        public bool ShowColumnBreakLines { get; set; } = true;
        public string BreakLineFamilyLabel { get; set; }
        public List<double[]> BreakLineSegments { get; set; }
        public List<BeamRebarSimSupport> Supports { get; set; } = new List<BeamRebarSimSupport>();
        public List<BeamRebarSimBar> Bars { get; set; } = new List<BeamRebarSimBar>();
        public bool IsDark { get; set; }
    }

    /// <summary>
    /// Live Revit 2024 Sheet/Viewport simulation renderer for the Beam Rebar Editor review frame.
    /// Driven directly by the editor's live bar geometry, supports, and stirrup zoning.
    /// </summary>
    public static class RevitBeamRebarSimulationRenderer
    {
        public static void Render(Canvas canvas, BeamRebarSimulationInput input)
        {
            if (canvas == null || input == null) return;
            canvas.Children.Clear();
            canvas.Background = input.IsDark ? RevitDraftingPrimitives.Brush("#0F172A") : RevitDraftingPrimitives.Brush("#E2E8F0");

            double w = Math.Max(680, canvas.ActualWidth > 10 ? canvas.ActualWidth : 860);
            double h = Math.Max(520, canvas.ActualHeight > 10 ? canvas.ActualHeight : 560);
            double pad = 14;
            double sheetW = w - pad * 2;
            double sheetH = h - pad * 2;

            double beamLengthMm = Math.Max(1000, input.BeamLengthMm);
            double beamWidthMm = Math.Max(150, input.BeamWidthMm);
            double beamHeightMm = Math.Max(250, input.BeamHeightMm);

            RevitDraftingPrimitives.DrawSheetFrame(canvas, pad, pad, sheetW, sheetH,
                input.SheetNumber, input.SheetName, "1:25 / 1:15", "REVIT 2024 SIM");

            double tbW = Math.Min(94, sheetW * 0.16);
            double usableW = sheetW - tbW - 26;
            double left = pad + 16;

            Brush concrete = RevitDraftingPrimitives.Brush("#F8FAFC");
            Brush supportFill = RevitDraftingPrimitives.Brush("#E2E8F0");
            Brush secondaryFill = RevitDraftingPrimitives.Brush("#FEF3C7");
            Brush secondaryStroke = RevitDraftingPrimitives.Brush("#B45309");
            Brush outline = RevitDraftingPrimitives.Brush("#0F172A");
            Brush topColor = RevitDraftingPrimitives.Brush("#1D4ED8");
            Brush topExtraColor = RevitDraftingPrimitives.Brush("#0284C7");
            Brush botColor = RevitDraftingPrimitives.Brush("#B91C1C");
            Brush botExtraColor = RevitDraftingPrimitives.Brush("#C2410C");
            Brush sideColor = RevitDraftingPrimitives.Brush("#0F766E");
            Brush stirrupColor = RevitDraftingPrimitives.Brush("#475569");
            Brush highlightColor = RevitDraftingPrimitives.Brush("#D97706");
            Brush gridColor = RevitDraftingPrimitives.Brush("#64748B");

            var supports = (input.Supports ?? new List<BeamRebarSimSupport>())
                .Where(s => s != null)
                .OrderBy(s => s.StartMm)
                .ToList();
            var primarySupports = supports.Where(IsPrimarySupport).ToList();
            var secondaryBeams = supports.Where(s => !IsPrimarySupport(s)).ToList();

            // Determine representative section cut stations: 1-1 (near support) and 2-2 (midspan)
            double cut1Mm = PickSupportCutStation(beamLengthMm, primarySupports);
            double cut2Mm = PickMidspanCutStation(beamLengthMm, primarySupports);

            // --- VIEWPORT 1: LONGITUDINAL ELEVATION ---
            double vp1Top = pad + 16;
            double vp1H = Math.Max(215, sheetH * 0.48);
            RevitDraftingPrimitives.DrawCropBox(canvas, left, vp1Top, usableW, vp1H);

            double beamLeft = left + 52;
            double beamDrawW = Math.Max(220, usableW - 92);
            double beamDrawH = Math.Min(82, Math.Max(54, vp1H * 0.34));
            double beamTop = vp1Top + (vp1H - beamDrawH) * 0.47;
            double beamBottom = beamTop + beamDrawH;

            Func<double, double> mapX = mm =>
                beamLeft + Math.Max(0, Math.Min(1, mm / beamLengthMm)) * beamDrawW;

            // Grid centerlines, column stubs with Revit breaklines, & bubbles for primary supports
            int autoAxis = 1;
            foreach (var sup in primarySupports)
            {
                double sx1 = mapX(sup.StartMm);
                double sx2 = mapX(sup.EndMm);
                double sw = Math.Max(14, sx2 - sx1);
                double cx = (sx1 + sx2) * 0.5;
                double colLeft = cx - sw * 0.5;
                double colRight = cx + sw * 0.5;
                double colTop = beamTop - 16;
                double colBottom = beamBottom + 30;
                RevitDraftingPrimitives.DrawRect(canvas, colLeft, colTop, sw, colBottom - colTop,
                    supportFill, null, 0);
                RevitDraftingPrimitives.DrawLine(canvas, colLeft, colTop, colLeft, colBottom, outline, 1.1);
                RevitDraftingPrimitives.DrawLine(canvas, colRight, colTop, colRight, colBottom, outline, 1.1);
                if (input.ShowColumnBreakLines)
                {
                    RevitDraftingPrimitives.DrawBreakLineH(canvas, colLeft, colRight, colTop, outline, 1.1, 4.0, 3.5, 3.5, input.BreakLineSegments);
                    RevitDraftingPrimitives.DrawBreakLineH(canvas, colLeft, colRight, colBottom, outline, 1.1, 4.0, 3.5, 3.5, input.BreakLineSegments);
                }
                else
                {
                    RevitDraftingPrimitives.DrawLine(canvas, colLeft, colTop, colRight, colTop, outline, 1.1);
                    RevitDraftingPrimitives.DrawLine(canvas, colLeft, colBottom, colRight, colBottom, outline, 1.1);
                }
                RevitDraftingPrimitives.DrawLine(canvas, cx, vp1Top + 14, cx, beamBottom + 36,
                    gridColor, 0.75, new DoubleCollection { 5, 2, 1.5, 2 });
                string axisName = !string.IsNullOrWhiteSpace(sup.AxisLabel) ? sup.AxisLabel : autoAxis.ToString(CultureInfo.InvariantCulture);
                autoAxis++;
                RevitDraftingPrimitives.DrawCircle(canvas, cx, beamBottom + 44, 8.5, Brushes.White, outline, 1.0);
                RevitDraftingPrimitives.DrawText(canvas, cx - (axisName.Length > 1 ? 5.5 : 3.2), beamBottom + 38,
                    axisName, 8.5, outline, true);
            }

            // Beam concrete body
            RevitDraftingPrimitives.DrawRect(canvas, beamLeft, beamTop, beamDrawW, beamDrawH, concrete, outline, 1.6);

            // Secondary beam intersections
            foreach (var sec in secondaryBeams)
            {
                double sx1 = mapX(sec.StartMm);
                double sx2 = mapX(sec.EndMm);
                double sw = Math.Max(10, sx2 - sx1);
                double sh = Math.Min(beamDrawH - 4, beamDrawH * Math.Min(1.0, (sec.HeightMm > 0 ? sec.HeightMm : beamHeightMm * 0.75) / beamHeightMm));
                RevitDraftingPrimitives.DrawRect(canvas, (sx1 + sx2 - sw) * 0.5, beamTop + 2, sw, sh,
                    secondaryFill, secondaryStroke, 1.0, new DoubleCollection { 3, 2 });
                RevitDraftingPrimitives.DrawText(canvas, (sx1 + sx2) * 0.5 - 8, beamTop - 13, "DP", 7.5, secondaryStroke, true);
            }

            // Stirrups along spans
            DrawSimulatedStirrups(canvas, input, beamLengthMm, primarySupports, secondaryBeams, mapX,
                beamTop + 5, beamBottom - 5, stirrupColor, secondaryStroke);

            // Longitudinal bars (real StartMm..EndMm + hooks)
            var activeBars = (input.Bars ?? new List<BeamRebarSimBar>())
                .Where(b => b != null && b.Count > 0 && b.EndMm > b.StartMm)
                .ToList();
            foreach (var bar in activeBars)
            {
                double x1 = mapX(bar.StartMm);
                double x2 = mapX(bar.EndMm);
                if (x2 - x1 < 2) continue;

                double y;
                Brush brush;
                double thickness;
                if (bar.IsSide)
                {
                    y = (beamTop + beamBottom) * 0.5;
                    brush = sideColor;
                    thickness = 1.2;
                }
                else if (bar.IsTop)
                {
                    y = beamTop + 7 + bar.LayerIndex * 6.5;
                    brush = bar.LayerIndex == 0 ? topColor : topExtraColor;
                    thickness = bar.LayerIndex == 0 ? 2.1 : 1.6;
                }
                else
                {
                    y = beamBottom - 7 - bar.LayerIndex * 6.5;
                    brush = bar.LayerIndex == 0 ? botColor : botExtraColor;
                    thickness = bar.LayerIndex == 0 ? 2.1 : 1.6;
                }

                bool isHighlighted = !string.IsNullOrEmpty(input.ActiveGroupKey) &&
                    string.Equals(bar.Key, input.ActiveGroupKey, StringComparison.OrdinalIgnoreCase);
                if (isHighlighted)
                {
                    brush = highlightColor;
                    thickness += 0.7;
                }

                RevitDraftingPrimitives.DrawLine(canvas, x1, y, x2, y, brush, thickness);

                if (bar.Key == "top" || bar.Key == "bottom" || (bar.IsTop && bar.HookDownMm > 0))
                {
                    double hookPx = Math.Min(beamDrawH - 14, Math.Max(8, (bar.HookDownMm / beamHeightMm) * beamDrawH));
                    if (!bar.IsTop) hookPx = -hookPx;
                    if (bar.StartMm <= 1e-6)
                        RevitDraftingPrimitives.DrawLine(canvas, x1, y, x1, y + hookPx, brush, thickness);
                    if (bar.EndMm >= beamLengthMm - 1e-6)
                        RevitDraftingPrimitives.DrawLine(canvas, x2, y, x2, y + hookPx, brush, thickness);
                }
            }

            // Section cut lines 1-1 & 2-2
            double cut1X = mapX(cut1Mm);
            double cut2X = mapX(cut2Mm);
            RevitDraftingPrimitives.DrawSectionCutLine(canvas, cut1X, beamTop - 18, cut1X, beamBottom + 18, "1", true);
            RevitDraftingPrimitives.DrawSectionCutLine(canvas, cut2X, beamTop - 18, cut2X, beamBottom + 18, "2", true);

            // Revit dimension lines: spans (top) + beam height (left)
            DrawSpanDimensions(canvas, beamLengthMm, primarySupports, mapX, beamTop - 28);
            RevitDraftingPrimitives.DrawDimV(canvas, beamLeft - 22, beamTop, beamBottom,
                beamHeightMm.ToString("0", CultureInfo.InvariantCulture), true);

            // Revit rebar tag leaders (live counts & diameters)
            var topMain = activeBars.FirstOrDefault(b => b.IsTop && !b.IsSide && b.LayerIndex == 0);
            var botMain = activeBars.FirstOrDefault(b => !b.IsTop && !b.IsSide && b.LayerIndex == 0);
            if (topMain != null)
            {
                double tx = mapX(Math.Min(beamLengthMm * 0.35, (topMain.StartMm + topMain.EndMm) * 0.5));
                RevitDraftingPrimitives.DrawRebarTagLeader(canvas, tx, beamTop + 7, tx + 16, beamTop - 14,
                    topMain.Count + topMain.BarLabel, topColor, RebarTagPreviewKind.Underline);
            }
            if (botMain != null)
            {
                double bx = mapX(Math.Min(beamLengthMm * 0.65, (botMain.StartMm + botMain.EndMm) * 0.5));
                RevitDraftingPrimitives.DrawRebarTagLeader(canvas, bx, beamBottom - 7, bx + 16, beamBottom + 16,
                    botMain.Count + botMain.BarLabel, botColor, RebarTagPreviewKind.Underline);
            }

            string tieSummary = input.UseZonedTies
                ? input.TieLabel + "@" + input.TieEndSpacingMm.ToString("0", CultureInfo.InvariantCulture) + "/" + input.TieMiddleSpacingMm.ToString("0", CultureInfo.InvariantCulture)
                : input.TieLabel + "@" + input.TieSpacingMm.ToString("0", CultureInfo.InvariantCulture);
            RevitDraftingPrimitives.DrawText(canvas, beamLeft + 6, vp1Top + vp1H - 16,
                "Đai: " + tieSummary + (secondaryBeams.Count > 0 ? "  ·  Dầm phụ giao: " + secondaryBeams.Count : ""),
                8.5, stirrupColor, true);

            RevitDraftingPrimitives.DrawViewportTitleRef(canvas, left + 10, vp1Top + vp1H + 13, 1,
                "MẶT CẮT DỌC DẦM", "25", Math.Min(230, usableW - 24));

            // --- VIEWPORT 2 & 3: CROSS SECTIONS 1-1 (SUPPORT) & 2-2 (MIDSPAN) ---
            double secTop = vp1Top + vp1H + 30;
            double secH = Math.Max(140, pad + sheetH - secTop - 48);
            double secGap = 18;
            double secW = Math.Max(180, (usableW - secGap) * 0.5);

            DrawCrossSectionViewport(canvas, left, secTop, secW, secH, 2,
                "MẶT CẮT 1-1 (GỐI · X=" + cut1Mm.ToString("0", CultureInfo.InvariantCulture) + ")",
                cut1Mm, beamWidthMm, beamHeightMm, input.CoverMm, tieSummary, activeBars,
                concrete, outline, stirrupColor, topColor, topExtraColor, botColor, botExtraColor, sideColor);

            DrawCrossSectionViewport(canvas, left + secW + secGap, secTop, secW, secH, 3,
                "MẶT CẮT 2-2 (NHỊP · X=" + cut2Mm.ToString("0", CultureInfo.InvariantCulture) + ")",
                cut2Mm, beamWidthMm, beamHeightMm, input.CoverMm, tieSummary, activeBars,
                concrete, outline, stirrupColor, topColor, topExtraColor, botColor, botExtraColor, sideColor);

            // Bottom sheet note
            string breakNote = !input.ShowColumnBreakLines
                ? "Breakline: Tắt"
                : (!string.IsNullOrWhiteSpace(input.BreakLineFamilyLabel)
                    ? "Breakline (project): " + input.BreakLineFamilyLabel
                    : "Breakline: Mặc định");
            RevitDraftingPrimitives.DrawText(canvas, left, pad + sheetH - 16,
                "Giả lập Revit 2024 · " + beamWidthMm.ToString("0", CultureInfo.InvariantCulture) + "×" +
                beamHeightMm.ToString("0", CultureInfo.InvariantCulture) + " mm · L = " +
                beamLengthMm.ToString("0", CultureInfo.InvariantCulture) + " mm · " + breakNote,
                8, RevitDraftingPrimitives.Brush("#0369A1"), true);
        }

        private static void DrawCrossSectionViewport(Canvas canvas, double x, double y, double w, double h,
            int vpNum, string title, double stationMm, double beamWidthMm, double beamHeightMm, double coverMm,
            string tieSummary, IList<BeamRebarSimBar> allBars, Brush concrete, Brush outline, Brush stirrupColor,
            Brush topColor, Brush topExtraColor, Brush botColor, Brush botExtraColor, Brush sideColor)
        {
            RevitDraftingPrimitives.DrawCropBox(canvas, x, y, w, h);

            double maxDrawH = Math.Max(66, h - 42);
            double maxDrawW = Math.Max(46, Math.Min(w * 0.34, 96));
            double scale = Math.Min(maxDrawW / beamWidthMm, maxDrawH / beamHeightMm);
            double bw = Math.Max(38, beamWidthMm * scale);
            double bh = Math.Max(58, beamHeightMm * scale);
            double bx = x + 44;
            double by = y + (h - bh) * 0.5 + 4;

            // Concrete section & stirrup cage
            RevitDraftingPrimitives.DrawRect(canvas, bx, by, bw, bh, concrete, outline, 1.5);
            double covPx = Math.Max(4.5, Math.Min(9, coverMm * scale + 2));
            RevitDraftingPrimitives.DrawRect(canvas, bx + covPx, by + covPx, bw - covPx * 2, bh - covPx * 2,
                Brushes.Transparent, stirrupColor, 1.2);
            // 135-degree stirrup hook detail at top-left corner
            RevitDraftingPrimitives.DrawLine(canvas, bx + covPx + 1, by + covPx + 1, bx + covPx + 7, by + covPx + 7, stirrupColor, 1.1);

            var atCut = allBars.Where(b => b.StartMm <= stationMm + 5 && b.EndMm >= stationMm - 5).ToList();
            var topLayers = atCut.Where(b => b.IsTop && !b.IsSide).OrderBy(b => b.LayerIndex).ToList();
            var botLayers = atCut.Where(b => !b.IsTop && !b.IsSide).OrderBy(b => b.LayerIndex).ToList();
            var sideBars = atCut.Where(b => b.IsSide).ToList();

            double barMinX = bx + covPx + 4.5;
            double barMaxX = bx + bw - covPx - 4.5;

            foreach (var layer in topLayers)
            {
                double ly = by + covPx + 4.5 + layer.LayerIndex * 8.5;
                DrawSectionDots(canvas, barMinX, barMaxX, ly, layer.Count, layer.LayerIndex == 0 ? topColor : topExtraColor);
            }
            foreach (var layer in botLayers)
            {
                double ly = by + bh - covPx - 4.5 - layer.LayerIndex * 8.5;
                DrawSectionDots(canvas, barMinX, barMaxX, ly, layer.Count, layer.LayerIndex == 0 ? botColor : botExtraColor);
            }
            if (sideBars.Count > 0)
            {
                int sideRows = Math.Min(4, sideBars.Max(s => s.Count));
                double lowY = by + covPx + 14;
                double highY = by + bh - covPx - 14;
                for (int r = 0; r < sideRows; r++)
                {
                    double sy = lowY + (highY - lowY) * (r + 1.0) / (sideRows + 1.0);
                    RevitDraftingPrimitives.DrawCircle(canvas, barMinX, sy, 2.2, sideColor, sideColor, 0.4);
                    RevitDraftingPrimitives.DrawCircle(canvas, barMaxX, sy, 2.2, sideColor, sideColor, 0.4);
                }
            }

            // Revit dimensions b & h
            RevitDraftingPrimitives.DrawDimH(canvas, bx, bx + bw, by - 11, beamWidthMm.ToString("0", CultureInfo.InvariantCulture), true);
            RevitDraftingPrimitives.DrawDimV(canvas, bx - 12, by, by + bh, beamHeightMm.ToString("0", CultureInfo.InvariantCulture), true);

            // Live bar summary inside viewport to the right of the section
            double infoX = bx + bw + 14;
            double infoY = by + 2;
            string topText = topLayers.Count == 0 ? "—" : string.Join(" + ", topLayers.Select(l => l.Count + l.BarLabel));
            string botText = botLayers.Count == 0 ? "—" : string.Join(" + ", botLayers.Select(l => l.Count + l.BarLabel));
            RevitDraftingPrimitives.DrawText(canvas, infoX, infoY, "Thép trên:", 8, RevitDraftingPrimitives.Brush("#475569"), true);
            RevitDraftingPrimitives.DrawText(canvas, infoX, infoY + 12, topText, 8.5, topColor, true);
            RevitDraftingPrimitives.DrawText(canvas, infoX, infoY + 28, "Thép dưới:", 8, RevitDraftingPrimitives.Brush("#475569"), true);
            RevitDraftingPrimitives.DrawText(canvas, infoX, infoY + 40, botText, 8.5, botColor, true);
            RevitDraftingPrimitives.DrawText(canvas, infoX, infoY + 56, "Thép đai:", 8, RevitDraftingPrimitives.Brush("#475569"), true);
            RevitDraftingPrimitives.DrawText(canvas, infoX, infoY + 68, tieSummary, 8.5, stirrupColor, true);
            if (sideBars.Count > 0)
            {
                var sb = sideBars[0];
                RevitDraftingPrimitives.DrawText(canvas, infoX, infoY + 84, "Gia hông: " + (sb.Count * 2) + sb.BarLabel, 8, sideColor, true);
            }

            RevitDraftingPrimitives.DrawViewportTitleRef(canvas, x + 8, y + h + 13, vpNum, title, "15", Math.Max(140, w - 18));
        }

        private static void DrawSectionDots(Canvas canvas, double minX, double maxX, double y, int count, Brush brush)
        {
            int n = Math.Max(1, Math.Min(10, count));
            for (int i = 0; i < n; i++)
            {
                double dx = n == 1 ? (minX + maxX) * 0.5 : minX + (maxX - minX) * i / (n - 1.0);
                RevitDraftingPrimitives.DrawCircle(canvas, dx, y, 2.6, brush, brush, 0.4);
            }
        }

        private static void DrawSimulatedStirrups(Canvas canvas, BeamRebarSimulationInput input, double beamLengthMm,
            IList<BeamRebarSimSupport> primarySupports, IList<BeamRebarSimSupport> secondaryBeams,
            Func<double, double> mapX, double y1, double y2, Brush stirrupColor, Brush secondaryStroke)
        {
            var spans = BuildClearSpans(beamLengthMm, primarySupports);
            double offset = Math.Max(20, input.StirrupSupportOffsetMm);
            double midSpacing = Math.Max(50, input.UseZonedTies ? input.TieMiddleSpacingMm : input.TieSpacingMm);
            double endSpacing = Math.Max(50, input.UseZonedTies ? input.TieEndSpacingMm : input.TieSpacingMm);
            double zoneLen = Math.Max(0, input.TieEndZoneLengthMm);

            foreach (var span in spans)
            {
                double s0 = span.Item1 + offset;
                double s1 = span.Item2 - offset;
                if (s1 <= s0) continue;

                // Keep visual density readable (~max 40 lines per span)
                double minVisualStepMm = Math.Max(50, (s1 - s0) / 36.0);
                double drawEndStep = Math.Max(endSpacing, minVisualStepMm * 0.65);
                double drawMidStep = Math.Max(midSpacing, minVisualStepMm);

                double cur = s0;
                while (cur <= s1 + 1)
                {
                    bool inEndZone = input.UseZonedTies && (cur - s0 <= zoneLen || s1 - cur <= zoneLen);
                    double sx = mapX(cur);
                    RevitDraftingPrimitives.DrawLine(canvas, sx, y1, sx, y2, stirrupColor, inEndZone ? 0.95 : 0.7);
                    cur += inEndZone ? drawEndStep : drawMidStep;
                }
            }

            foreach (var sec in secondaryBeams)
            {
                double center = (sec.StartMm + sec.EndMm) * 0.5;
                double halfZone = ((sec.WidthMm > 0 ? sec.WidthMm : 300) + 2 * (sec.HeightMm > 0 ? sec.HeightMm : 400)) * 0.5;
                double z0 = Math.Max(0, center - halfZone);
                double z1 = Math.Min(beamLengthMm, center + halfZone);
                double step = Math.Max(endSpacing, (z1 - z0) / 8.0);
                for (double cur = z0; cur <= z1 + 1; cur += step)
                {
                    double sx = mapX(cur);
                    RevitDraftingPrimitives.DrawLine(canvas, sx, y1, sx, y2, secondaryStroke, 1.0);
                }
            }
        }

        private static void DrawSpanDimensions(Canvas canvas, double beamLengthMm,
            IList<BeamRebarSimSupport> primarySupports, Func<double, double> mapX, double y)
        {
            var centers = primarySupports.Select(s => (s.StartMm + s.EndMm) * 0.5).OrderBy(v => v).ToList();
            if (centers.Count >= 2)
            {
                for (int i = 0; i < centers.Count - 1; i++)
                {
                    double a = centers[i], b = centers[i + 1];
                    if (b - a < 300) continue;
                    RevitDraftingPrimitives.DrawDimH(canvas, mapX(a), mapX(b), y,
                        (b - a).ToString("0", CultureInfo.InvariantCulture), true);
                }
            }
            else
            {
                RevitDraftingPrimitives.DrawDimH(canvas, mapX(0), mapX(beamLengthMm), y,
                    beamLengthMm.ToString("0", CultureInfo.InvariantCulture), true);
            }
        }

        private static List<Tuple<double, double>> BuildClearSpans(double beamLengthMm, IList<BeamRebarSimSupport> primarySupports)
        {
            var result = new List<Tuple<double, double>>();
            if (primarySupports == null || primarySupports.Count == 0)
            {
                result.Add(Tuple.Create(0.0, beamLengthMm));
                return result;
            }
            double cursor = 0;
            foreach (var sup in primarySupports)
            {
                if (sup.StartMm > cursor + 100)
                    result.Add(Tuple.Create(cursor, sup.StartMm));
                cursor = Math.Max(cursor, sup.EndMm);
            }
            if (beamLengthMm > cursor + 100)
                result.Add(Tuple.Create(cursor, beamLengthMm));
            if (result.Count == 0)
                result.Add(Tuple.Create(0.0, beamLengthMm));
            return result;
        }

        private static double PickSupportCutStation(double beamLengthMm, IList<BeamRebarSimSupport> primarySupports)
        {
            var interior = primarySupports.FirstOrDefault(s => s.StartMm > 200 && s.EndMm < beamLengthMm - 200);
            if (interior != null) return Math.Max(50, interior.StartMm - 150);
            var first = primarySupports.FirstOrDefault();
            if (first != null && first.EndMm < beamLengthMm * 0.4) return first.EndMm + 150;
            return beamLengthMm * 0.12;
        }

        private static double PickMidspanCutStation(double beamLengthMm, IList<BeamRebarSimSupport> primarySupports)
        {
            var spans = BuildClearSpans(beamLengthMm, primarySupports);
            var longest = spans.OrderByDescending(s => s.Item2 - s.Item1).First();
            return (longest.Item1 + longest.Item2) * 0.5;
        }

        private static bool IsPrimarySupport(BeamRebarSimSupport support)
        {
            return support != null &&
                (support.Kind == "Móng giao" || support.Kind == "Cột giao" || support.Kind == "Vách giao" || support.Kind == "Dầm chính gối");
        }
    }
}
