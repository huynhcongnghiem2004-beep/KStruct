using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media;

namespace SDK_HD.KStruct.RevitPreview
{
    public sealed class ColumnPreviewSegmentInput
    {
        public string LevelName { get; set; }
        public double BottomMm { get; set; }
        public double TopMm { get; set; }
        public double WidthMm { get; set; }
        public double DepthMm { get; set; }
        public bool IsActive { get; set; }
    }

    public sealed class ColumnDrawingPreviewInput
    {
        public IList<ColumnPreviewSegmentInput> Segments { get; set; }
        public double ActiveWidthMm { get; set; }
        public double ActiveDepthMm { get; set; }
        public int Cx { get; set; }
        public int Cy { get; set; }
        public double MainDiameterMm { get; set; }
        public double TieDiameterMm { get; set; }
        public double EndSpacingMm { get; set; }
        public double MidSpacingMm { get; set; }
        public bool CrossTies { get; set; }
        public bool ShowDimensions { get; set; }
        public bool ShowTags { get; set; }
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public string CrossScale { get; set; }
        public string LongScale { get; set; }
        public ProjectTagSnapshot ProjectTags { get; set; }
    }

    // Shared Revit Sheet simulation renderer for Column Rebar & Column Documentation UI.
    public static class RevitColumnDrawingPreviewRenderer
    {
        public static void Render(Canvas canvas, ColumnDrawingPreviewInput input)
        {
            if (canvas == null || input == null || input.Segments == null || input.Segments.Count == 0) return;
            canvas.Children.Clear();
            double w = canvas.ActualWidth, h = canvas.ActualHeight;
            if (w < 160 || h < 180) return;

            double pad = 8;
            double sheetW = w - pad * 2;
            double sheetH = h - pad * 2;
            string longScale = string.IsNullOrWhiteSpace(input.LongScale) ? "25" : input.LongScale.Trim();
            string crossScale = string.IsNullOrWhiteSpace(input.CrossScale) ? "15" : input.CrossScale.Trim();
            RevitDraftingPrimitives.DrawSheetFrame(canvas, pad, pad, sheetW, sheetH,
                input.SheetNumber, string.IsNullOrWhiteSpace(input.SheetName) ? "THÉP CỘT" : input.SheetName,
                "1:" + longScale + "/1:" + crossScale);

            double usableW = sheetW - Math.Min(94, sheetW * 0.16) - 16;
            double usableH = sheetH - 20;

            // Left Viewport: Multi-story Column Elevation with Revit level datums & section cut marker
            double elevLeft = pad + 16;
            double elevTop = pad + 20;
            double elevW = usableW * 0.48;
            double elevH = usableH - 34;
            RevitDraftingPrimitives.DrawCropBox(canvas, elevLeft, elevTop, elevW, elevH);

            double minZ = input.Segments.Min(s => s.BottomMm);
            double maxZ = input.Segments.Max(s => s.TopMm);
            double zSpan = Math.Max(1, maxZ - minZ);
            double drawTop = elevTop + 14;
            double drawBot = elevTop + elevH - 14;
            Func<double, double> mapY = z => drawBot - (z - minZ) / zSpan * (drawBot - drawTop);

            double colCx = elevLeft + elevW * 0.38;
            double maxColW = Math.Max(1, input.Segments.Max(s => s.WidthMm));
            double pxPerMm = Math.Min(26.0 / maxColW, 0.08);
            Brush concrete = RevitDraftingPrimitives.Brush("#F1F5F9");
            Brush steel = RevitDraftingPrimitives.Brush("#B91C1C");
            Brush tieBrush = RevitDraftingPrimitives.Brush("#1D4ED8");

            foreach (var seg in input.Segments)
            {
                double y1 = mapY(seg.TopMm);
                double y2 = mapY(seg.BottomMm);
                double segW = Math.Max(14, seg.WidthMm * pxPerMm);
                RevitDraftingPrimitives.DrawRect(canvas, colCx - segW / 2, y1, segW, Math.Max(2, y2 - y1),
                    seg.IsActive ? RevitDraftingPrimitives.Brush("#E0F2FE") : concrete,
                    RevitDraftingPrimitives.Brush("#0F172A"), seg.IsActive ? 1.4 : 1.0);
                // Main longitudinal bars
                RevitDraftingPrimitives.DrawLine(canvas, colCx - segW / 2 + 3, y1 + 1, colCx - segW / 2 + 3, y2 - 1, steel, 1.3);
                RevitDraftingPrimitives.DrawLine(canvas, colCx + segW / 2 - 3, y1 + 1, colCx + segW / 2 - 3, y2 - 1, steel, 1.3);
                // Stirrup ticks
                int ticks = Math.Max(3, Math.Min(10, (int)((y2 - y1) / 8)));
                for (int t = 1; t < ticks; t++)
                {
                    double ty = y1 + (y2 - y1) * t / ticks;
                    RevitDraftingPrimitives.DrawLine(canvas, colCx - segW / 2 + 2, ty, colCx + segW / 2 - 2, ty, tieBrush, 0.7);
                }
                // Level datum line
                RevitDraftingPrimitives.DrawLevelDatumLine(canvas, elevLeft + 4, elevLeft + elevW - 44, y2, seg.LevelName ?? "", seg.BottomMm);
                if (seg.IsActive)
                {
                    double cutY = (y1 + y2) * 0.5;
                    RevitDraftingPrimitives.DrawSectionCutLine(canvas, colCx - segW / 2 - 16, cutY, colCx + segW / 2 + 16, cutY, "1", true);
                }
            }
            if (input.ShowDimensions)
                RevitDraftingPrimitives.DrawDimV(canvas, elevLeft + 24, drawTop, drawBot, Math.Round(zSpan).ToString(), true);

            RevitDraftingPrimitives.DrawViewportTitleRef(canvas, elevLeft + 10, elevTop + elevH + 14, 1, "MẶT ĐỨNG CỘT", longScale, Math.Max(90, elevW - 16));

            // Right Viewport: Active Column Cross-Section with Revit 45-deg dims & project Tag styles
            double secLeft = elevLeft + elevW + 14;
            double secW = Math.Max(80, usableW - elevW - 18);
            double secH = Math.Min(elevH * 0.65, secW * 0.95);
            double secTop = elevTop + 12;
            RevitDraftingPrimitives.DrawCropBox(canvas, secLeft, secTop, secW, secH);

            double aw = Math.Max(200, input.ActiveWidthMm);
            double ad = Math.Max(200, input.ActiveDepthMm);
            double sf = Math.Min((secW - 58) / aw, (secH - 54) / ad);
            double rw = aw * sf, rh = ad * sf;
            double rx = secLeft + (secW - rw) * 0.5;
            double ry = secTop + (secH - rh) * 0.5;
            RevitDraftingPrimitives.DrawRect(canvas, rx, ry, rw, rh, concrete, RevitDraftingPrimitives.Brush("#0F172A"), 1.5);

            double inset = Math.Max(4, Math.Min(rw, rh) * 0.12);
            RevitDraftingPrimitives.DrawRect(canvas, rx + inset, ry + inset, Math.Max(2, rw - 2 * inset), Math.Max(2, rh - 2 * inset),
                Brushes.Transparent, tieBrush, 1.3);

            int nx = Math.Max(2, input.Cx), ny = Math.Max(2, input.Cy);
            double x1 = rx + inset + 2, x2 = rx + rw - inset - 2;
            double y1s = ry + inset + 2, y2s = ry + rh - inset - 2;
            if (input.CrossTies && x2 > x1 && y2s > y1s)
            {
                for (int i = 1; i < nx - 1; i++)
                {
                    double bx = x1 + (x2 - x1) * i / (nx - 1);
                    RevitDraftingPrimitives.DrawLine(canvas, bx, y1s, bx, y2s, tieBrush, 0.9);
                }
                for (int j = 1; j < ny - 1; j++)
                {
                    double by = y1s + (y2s - y1s) * j / (ny - 1);
                    RevitDraftingPrimitives.DrawLine(canvas, x1, by, x2, by, tieBrush, 0.9);
                }
            }
            for (int i = 0; i < nx; i++)
            {
                double bx = x1 + (x2 - x1) * i / (nx - 1);
                RevitDraftingPrimitives.DrawCircle(canvas, bx, y1s, 2.4, steel, steel, 0.4);
                RevitDraftingPrimitives.DrawCircle(canvas, bx, y2s, 2.4, steel, steel, 0.4);
            }
            for (int j = 1; j < ny - 1; j++)
            {
                double by = y1s + (y2s - y1s) * j / (ny - 1);
                RevitDraftingPrimitives.DrawCircle(canvas, x1, by, 2.4, steel, steel, 0.4);
                RevitDraftingPrimitives.DrawCircle(canvas, x2, by, 2.4, steel, steel, 0.4);
            }

            if (input.ShowDimensions)
            {
                RevitDraftingPrimitives.DrawDimH(canvas, rx, rx + rw, ry - 14, Math.Round(aw).ToString(), true);
                RevitDraftingPrimitives.DrawDimV(canvas, rx - 14, ry, ry + rh, Math.Round(ad).ToString(), true);
            }
            if (input.ShowTags && input.ProjectTags != null)
            {
                var rebarKind = input.ProjectTags.RebarTagKind == RebarTagPreviewKind.None
                    ? RebarTagPreviewKind.Count : input.ProjectTags.RebarTagKind;
                int totalBars = 2 * nx + Math.Max(0, 2 * (ny - 2));
                RevitDraftingPrimitives.DrawRebarTagLeader(canvas, x2, y1s, Math.Min(secLeft + secW - 52, rx + rw + 8), ry + 6,
                    totalBars + "Ø" + Math.Round(input.MainDiameterMm), steel, rebarKind);
                RevitDraftingPrimitives.DrawRebarTagLeader(canvas, rx + rw - inset, ry + rh - inset, Math.Min(secLeft + secW - 52, rx + rw + 8), ry + rh - 4,
                    "Ø" + Math.Round(input.TieDiameterMm) + "a" + Math.Round(input.EndSpacingMm), tieBrush, rebarKind);
            }

            RevitDraftingPrimitives.DrawViewportTitleRef(canvas, secLeft + 10, secTop + secH + 14, 2, "MẶT CẮT 1-1", crossScale, Math.Max(90, secW - 16));

            // Read-only project tag info note below cross-section
            if (input.ProjectTags != null && !string.IsNullOrWhiteSpace(input.ProjectTags.RebarTagLabel))
            {
                RevitDraftingPrimitives.DrawText(canvas, secLeft + 4, secTop + secH + 30,
                    "Tag project: " + RevitTagStyleDetector.DescribeRebarKind(input.ProjectTags.RebarTagKind),
                    8.5, RevitDraftingPrimitives.Brush("#0369A1"), true);
            }
        }
    }
}
