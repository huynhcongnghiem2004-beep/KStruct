using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SDK_HD.KStruct.RevitPreview
{
    public enum BeamPreviewMode
    {
        Sheet = 0,
        Detail = 1,
        Section = 2
    }

    public enum BeamSectionLayoutMode
    {
        Legacy = 0,
        Right = 1,
        Left = 2,
        Split = 3,
        Reverse = 4,
        Deep = 5
    }

    public enum BeamPreviewGeometryCase
    {
        Normal = 0,
        Wide = 1,
        Deep = 2,
        Layers = 3,
        StressWide = 4
    }

    public sealed class BeamDrawingPreviewInput
    {
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public string TitleBlockLabel { get; set; }
        public bool CreateLongitudinal { get; set; } = true;
        public bool CreateCross { get; set; } = true;
        public bool AddDimensions { get; set; } = true;
        public bool Create3D { get; set; }
        public double ElevationOffsetMm { get; set; }
        public ProjectTagSnapshot ProjectTags { get; set; }
        public bool IsDark { get; set; }

        public BeamPreviewMode PreviewMode { get; set; } = BeamPreviewMode.Sheet;
        public BeamSectionLayoutMode SectionLayoutMode { get; set; } = BeamSectionLayoutMode.Legacy;
        public BeamPreviewGeometryCase GeometryCase { get; set; } = BeamPreviewGeometryCase.Normal;

        // Detail parameters
        public int DetailScale { get; set; } = 25;
        public double DetailDimSpacingPaperMm { get; set; } = 6;
        public double DetailBottomDimOffsetMm { get; set; } = 550;
        public double DetailTagOffsetBelowMm { get; set; } = 200;
        public double DetailTagOffsetAboveMm { get; set; }
        public bool DetailTagReinforcement { get; set; } = true;
        public bool DetailRebarBreakSymbols { get; set; }

        // Section parameters
        public int SectionScale { get; set; } = 25;
        public bool AutoDeepBeam { get; set; } = true;
        public double DeepBeamThresholdMm { get; set; } = 1200;
        public bool AutoSeparateTags { get; set; } = true;
        public double SectionTagRowGapPaperMm { get; set; } = 2;
        public double SectionDimSpacingPaperMm { get; set; } = 6;
        public double SectionTagOffsetMm { get; set; } = 120;
        public double TagRowAOffsetMm { get; set; }
        public double TagRowBOffsetMm { get; set; }
        public double TagRowCOffsetMm { get; set; }
        public double TagRowDOffsetMm { get; set; }
        public double BreakLineOffsetMm { get; set; } = 50;
        public double SectionSideDimOffsetMm { get; set; } = 200;
        public double SectionBottomDimOffsetMm { get; set; } = 200;
        public bool SectionDrawBreakLines { get; set; }
        public bool SectionTagReinforcement { get; set; } = true;
        public bool SectionSpotElevations { get; set; } = true;
        public bool SectionSlabThicknessDims { get; set; } = true;
    }

    // Shared Revit Sheet & View simulation renderer for Beam Documentation UI.
    public static class RevitBeamDrawingPreviewRenderer
    {
        public static void Render(Canvas canvas, BeamDrawingPreviewInput input)
        {
            if (canvas == null || input == null) return;
            canvas.Children.Clear();
            Brush bg = input.IsDark ? RevitDraftingPrimitives.Brush("#0F172A") : RevitDraftingPrimitives.Brush("#FFFFFF");
            canvas.Background = bg;

            double w = Math.Max(480, canvas.ActualWidth > 10 ? canvas.ActualWidth : (canvas.Width > 10 ? canvas.Width : 680));
            double h = Math.Max(340, canvas.ActualHeight > 10 ? canvas.ActualHeight : (canvas.Height > 10 ? canvas.Height : 460));

            switch (input.PreviewMode)
            {
                case BeamPreviewMode.Detail:
                    RenderDetailFocus(canvas, w, h, input);
                    break;
                case BeamPreviewMode.Section:
                    RenderSectionFocus(canvas, w, h, input);
                    break;
                default:
                    RenderSheet(canvas, w, h, input);
                    break;
            }
        }

        private static void RenderSheet(Canvas canvas, double w, double h, BeamDrawingPreviewInput input)
        {
            Brush ink = input.IsDark ? RevitDraftingPrimitives.Brush("#E2E8F0") : RevitDraftingPrimitives.Brush("#1E293B");
            Brush muted = input.IsDark ? RevitDraftingPrimitives.Brush("#94A3B8") : RevitDraftingPrimitives.Brush("#64748B");
            Brush frameStroke = input.IsDark ? RevitDraftingPrimitives.Brush("#475569") : RevitDraftingPrimitives.Brush("#CBD5E1");
            Brush sheetBg = input.IsDark ? RevitDraftingPrimitives.Brush("#1E293B") : RevitDraftingPrimitives.Brush("#FFFFFF");

            double pad = 14;
            double sw = w - pad * 2;
            double sh = h - pad * 2;
            RevitDraftingPrimitives.DrawRect(canvas, pad, pad, sw, sh, sheetBg, frameStroke, 1.2);
            RevitDraftingPrimitives.DrawRect(canvas, pad + 6, pad + 6, sw - 12, sh - 12, Brushes.Transparent, ink, 0.9);

            // Title block strip at bottom matching reference preview
            double tbH = 26;
            double tbY = pad + sh - 6 - tbH;
            RevitDraftingPrimitives.DrawLine(canvas, pad + 6, tbY, pad + sw - 6, tbY, ink, 0.8);
            double divX = pad + sw - Math.Min(160, sw * 0.25);
            RevitDraftingPrimitives.DrawLine(canvas, divX, tbY, divX, tbY + tbH, ink, 0.8);
            string sName = string.IsNullOrWhiteSpace(input.SheetName) ? "BEAM REINFORCEMENT DETAILS" : input.SheetName.ToUpperInvariant();
            string sNum = string.IsNullOrWhiteSpace(input.SheetNumber) ? "KC-D01" : input.SheetNumber;
            RevitDraftingPrimitives.DrawText(canvas, pad + 18, tbY + 6, sName, 9.5, ink, false);
            RevitDraftingPrimitives.DrawText(canvas, divX + 12, tbY + 6, sNum, 9.5, ink, true);

            if (!input.CreateLongitudinal && !input.CreateCross)
            {
                RevitDraftingPrimitives.DrawText(canvas, pad + 32, pad + 40,
                    "Chọn ít nhất Mặt cắt dọc hoặc Mặt cắt ngang để xem bố trí bản vẽ.", 11, muted);
                return;
            }

            if (input.CreateLongitudinal)
            {
                double topY = pad + 14;
                double areaH = input.CreateCross ? (tbY - topY) * 0.50 : (tbY - topY) * 0.88;
                DrawLongitudinalSchematic(canvas, pad + 14, topY, sw - 28, areaH, input, true);
            }

            if (input.CreateCross)
            {
                double topY = input.CreateLongitudinal ? pad + 14 + (tbY - pad - 14) * 0.52 : pad + 26;
                double areaH = Math.Max(110, tbY - topY - 12);
                double secW = Math.Min(230, (sw - 64) * 0.44);
                double gap = Math.Max(28, (sw - 28 - secW * 2) * 0.5);
                double x1 = pad + 14 + gap * 0.5;
                double x2 = x1 + secW + gap;

                DrawCrossSectionSchematic(canvas, x1, topY, secW, areaH, 200, 400, "3D16", "3D16", "D8", "MẶT CẮT 1-1", input, true);
                DrawCrossSectionSchematic(canvas, x2, topY, secW, areaH, 300, 500, "3D18", "3D18", "D8", "MẶT CẮT 2-2", input, true);
            }

            if (input.Create3D)
            {
                RevitDraftingPrimitives.DrawText(canvas, pad + 16, pad + 12, "[+ VIEW 3D]", 8.5,
                    RevitDraftingPrimitives.Brush("#0F766E"), true);
            }
        }

        private static void RenderDetailFocus(Canvas canvas, double w, double h, BeamDrawingPreviewInput input)
        {
            double pad = 20;
            DrawLongitudinalSchematic(canvas, pad, pad + 20, w - pad * 2, Math.Max(260, h - pad * 2 - 36), input, false);
        }

        private static void RenderSectionFocus(Canvas canvas, double w, double h, BeamDrawingPreviewInput input)
        {
            double bw = 200, bh = 400;
            string topLabel = "3D16", botLabel = "3D16", stirrupLabel = "D8";
            switch (input.GeometryCase)
            {
                case BeamPreviewGeometryCase.Wide:
                    bw = 500; bh = 400; topLabel = "5D20"; botLabel = "5D20"; break;
                case BeamPreviewGeometryCase.Deep:
                    bw = 300; bh = 1200; topLabel = "4D22"; botLabel = "4D22"; break;
                case BeamPreviewGeometryCase.Layers:
                    bw = 300; bh = 600; topLabel = "6D20"; botLabel = "6D20"; break;
                case BeamPreviewGeometryCase.StressWide:
                    bw = 800; bh = 500; topLabel = "8D25"; botLabel = "8D25"; break;
            }
            DrawCrossSectionSchematic(canvas, 20, 20, w - 40, Math.Max(260, h - 40), bw, bh,
                topLabel, botLabel, stirrupLabel, "MẶT CẮT 1-1", input, false);
        }

        private static void DrawLongitudinalSchematic(Canvas canvas, double x, double y, double w, double h, BeamDrawingPreviewInput input, bool compact)
        {
            Brush ink = input.IsDark ? RevitDraftingPrimitives.Brush("#E2E8F0") : RevitDraftingPrimitives.Brush("#1F2937");
            Brush subtle = input.IsDark ? RevitDraftingPrimitives.Brush("#94A3B8") : RevitDraftingPrimitives.Brush("#475569");
            Brush concrete = input.IsDark ? RevitDraftingPrimitives.Brush("#1E293B") : RevitDraftingPrimitives.Brush("#FFFFFF");

            string title = $"DẦM D1.Y5A-1 (SL: 02; L=6.800)  ·  1:{Math.Max(1, input.DetailScale)}";
            RevitDraftingPrimitives.DrawText(canvas, x + w * 0.5 - (compact ? 78 : 98), y + (compact ? 4 : 18), title, compact ? 9.5 : 11, ink, true);
            RevitDraftingPrimitives.DrawLine(canvas, x + w * 0.5 - (compact ? 78 : 98), y + (compact ? 17 : 33),
                x + w * 0.5 + (compact ? 68 : 94), y + (compact ? 17 : 33), subtle, 0.7);

            double colW = compact ? 18 : 26;
            double sidePad = compact ? 42 : 70;
            double beamX = x + sidePad;
            double beamW = Math.Max(180, w - sidePad * 2);
            double beamH = compact ? Math.Min(38, h * 0.28) : Math.Min(54, h * 0.22);
            double beamY = y + (compact ? h * 0.44 : h * 0.45);

            // Column supports
            foreach (double cx in new[] { beamX - colW, beamX + beamW })
            {
                RevitDraftingPrimitives.DrawRect(canvas, cx, beamY - 12, colW, beamH + 28, concrete, ink, 0.9);
            }

            // Beam body
            RevitDraftingPrimitives.DrawRect(canvas, beamX, beamY, beamW, beamH, concrete, ink, 1.1);

            // Main longitudinal bars
            RevitDraftingPrimitives.DrawLine(canvas, beamX - colW + 4, beamY + 6, beamX + beamW + colW - 4, beamY + 6, ink, 1.4);
            RevitDraftingPrimitives.DrawLine(canvas, beamX - colW + 4, beamY + beamH - 6, beamX + beamW + colW - 4, beamY + beamH - 6, ink, 1.4);

            // Extra top bars at supports & bottom at midspan
            RevitDraftingPrimitives.DrawLine(canvas, beamX + 2, beamY + 11, beamX + beamW * 0.28, beamY + 11, ink, 1.1);
            RevitDraftingPrimitives.DrawLine(canvas, beamX + beamW * 0.72, beamY + 11, beamX + beamW - 2, beamY + 11, ink, 1.1);
            RevitDraftingPrimitives.DrawLine(canvas, beamX + beamW * 0.22, beamY + beamH - 11, beamX + beamW * 0.78, beamY + beamH - 11, ink, 1.1);

            if (input.DetailRebarBreakSymbols)
            {
                double midX = beamX + beamW * 0.5;
                DrawVerticalBreakLine(canvas, midX, beamY - 6, beamY + beamH + 6, ink, 0.85, 5);
            }

            // Section cut markers 1-1 and 2-2
            if (input.CreateCross)
            {
                double[] cuts = { 0.14, 0.50, 0.86 };
                string[] labels = { "1", "2", "1" };
                for (int i = 0; i < cuts.Length; i++)
                {
                    double sx = beamX + beamW * cuts[i];
                    RevitDraftingPrimitives.DrawLine(canvas, sx, beamY - 12, sx, beamY + beamH + 12, subtle, 0.75);
                    RevitDraftingPrimitives.DrawText(canvas, sx + 3, beamY - 16, labels[i], 8, ink, false);
                    RevitDraftingPrimitives.DrawText(canvas, sx + 3, beamY + beamH + 3, labels[i], 8, ink, false);
                }
            }

            // Spot elevation
            double elevY = beamY - 10;
            RevitDraftingPrimitives.DrawText(canvas, beamX - colW - 34, elevY - 14, "-0.050", 8.5, ink, false);
            RevitDraftingPrimitives.DrawLine(canvas, beamX - colW - 34, elevY, beamX - colW, elevY, ink, 0.8);

            // Top dimensions (stirrup zones 1550 | 3100 | 1550)
            if (input.AddDimensions)
            {
                double dimGap = Math.Max(10, Math.Min(28, input.DetailDimSpacingPaperMm * 2.2));
                double topDimY = beamY - (compact ? 38 : 48);
                double z1 = beamX + beamW * 0.25;
                double z2 = beamX + beamW * 0.75;
                RevitDraftingPrimitives.DrawDimH(canvas, beamX, z1, topDimY, "1550", true);
                RevitDraftingPrimitives.DrawDimH(canvas, z1, z2, topDimY, "3100", true);
                RevitDraftingPrimitives.DrawDimH(canvas, z2, beamX + beamW, topDimY, "1550", true);

                // Bottom dimension chains
                double bScale = Math.Max(0.4, Math.Min(1.5, input.DetailBottomDimOffsetMm / 550.0));
                double botDim1 = beamY + beamH + (compact ? 26 : 36) * bScale;
                double botDim2 = botDim1 + dimGap;
                RevitDraftingPrimitives.DrawDimH(canvas, beamX - colW, beamX, botDim1, "300", false);
                RevitDraftingPrimitives.DrawDimH(canvas, beamX, beamX + beamW, botDim1, "6200", false);
                RevitDraftingPrimitives.DrawDimH(canvas, beamX + beamW, beamX + beamW + colW, botDim1, "300", false);
                RevitDraftingPrimitives.DrawDimH(canvas, beamX - colW, beamX + beamW + colW, botDim2, "6800", false);

                // Beam height dim
                RevitDraftingPrimitives.DrawDimV(canvas, beamX - colW - 14, beamY, beamY + beamH, "500", true);
            }

            // Rebar tags
            if (input.DetailTagReinforcement)
            {
                double aboveShift = input.DetailTagOffsetAboveMm > 0 ? Math.Min(26, input.DetailTagOffsetAboveMm * 0.08) : 14;
                double belowShift = Math.Max(10, Math.Min(30, input.DetailTagOffsetBelowMm * 0.08));

                DrawCircleCallout(canvas, beamX + beamW * 0.05, beamY - aboveShift - 10, "4D20", "1", ink, concrete);
                RevitDraftingPrimitives.DrawLine(canvas, beamX + beamW * 0.05, beamY - aboveShift - 2, beamX + beamW * 0.05, beamY + 6, subtle, 0.7);

                DrawCircleCallout(canvas, beamX + beamW * 0.25, beamY - aboveShift - 4, "2D20", "1A", ink, concrete);
                RevitDraftingPrimitives.DrawLine(canvas, beamX + beamW * 0.25, beamY - aboveShift + 4, beamX + beamW * 0.25, beamY + 11, subtle, 0.7);

                DrawCircleCallout(canvas, beamX + beamW * 0.35, beamY + beamH + belowShift, "2D20", "2A", ink, concrete);
                DrawCircleCallout(canvas, beamX + beamW * 0.75, beamY + beamH + belowShift, "4D20", "2", ink, concrete);

                // Stirrup zone tags
                RevitDraftingPrimitives.DrawText(canvas, beamX + beamW * 0.08, beamY - (compact ? 29 : 36), "D8a100", 8.5, ink, false);
                RevitDraftingPrimitives.DrawText(canvas, beamX + beamW * 0.46, beamY - (compact ? 29 : 36), "D8a200", 8.5, ink, false);
                RevitDraftingPrimitives.DrawText(canvas, beamX + beamW * 0.82, beamY - (compact ? 29 : 36), "D8a100", 8.5, ink, false);
            }
        }

        private static void DrawCrossSectionSchematic(Canvas canvas, double x, double y, double w, double h,
            double modelB, double modelH, string topText, string botText, string stirrupText, string title,
            BeamDrawingPreviewInput input, bool compact)
        {
            Brush ink = input.IsDark ? RevitDraftingPrimitives.Brush("#E2E8F0") : RevitDraftingPrimitives.Brush("#1F2937");
            Brush subtle = input.IsDark ? RevitDraftingPrimitives.Brush("#94A3B8") : RevitDraftingPrimitives.Brush("#475569");
            Brush concrete = input.IsDark ? RevitDraftingPrimitives.Brush("#1E293B") : RevitDraftingPrimitives.Brush("#FFFFFF");
            Brush slabFill = input.IsDark ? RevitDraftingPrimitives.Brush("#0F172A") : RevitDraftingPrimitives.Brush("#F1F5F9");

            double titleY = y + (compact ? 2 : 12);
            string fullTitle = compact ? title : $"{title}  (1:{Math.Max(1, input.SectionScale)})";
            RevitDraftingPrimitives.DrawText(canvas, x + w * 0.5 - (compact ? 30 : 44), titleY, fullTitle, compact ? 8.5 : 10.5, ink, true);

            double maxBodyH = compact ? Math.Min(92, h * 0.56) : Math.Min(210, h * 0.58);
            double maxBodyW = compact ? Math.Min(70, w * 0.34) : Math.Min(150, w * 0.34);
            double ratio = modelB / Math.Max(1, modelH);
            double bh = maxBodyH;
            double bw = bh * ratio;
            if (bw > maxBodyW) { bw = maxBodyW; bh = bw / Math.Max(0.1, ratio); }
            bw = Math.Max(compact ? 34 : 52, bw);
            bh = Math.Max(compact ? 48 : 80, bh);

            double bx = x + (w - bw) * 0.5;
            double by = y + (h - bh) * 0.52;

            // Slab ears
            double earW = compact ? 14 : 26;
            double slabH = Math.Min(bh * 0.35, compact ? 22 : 34);
            RevitDraftingPrimitives.DrawRect(canvas, bx - earW, by, earW, slabH, slabFill, subtle, 0.7);
            RevitDraftingPrimitives.DrawRect(canvas, bx + bw, by, earW, slabH, slabFill, subtle, 0.7);

            if (input.SectionDrawBreakLines)
            {
                double bOff = Math.Max(2, Math.Min(14, input.BreakLineOffsetMm * 0.1));
                DrawVerticalBreakLine(canvas, bx - earW - bOff * 0.3, by - 4, by + slabH + 4, ink, 0.8, 4);
                DrawVerticalBreakLine(canvas, bx + bw + earW + bOff * 0.3, by - 4, by + slabH + 4, ink, 0.8, 4);
            }

            // Beam rectangle & stirrup
            RevitDraftingPrimitives.DrawRect(canvas, bx, by, bw, bh, concrete, ink, 1.2);
            double cov = compact ? 4 : 7;
            RevitDraftingPrimitives.DrawRect(canvas, bx + cov, by + cov, bw - cov * 2, bh - cov * 2, Brushes.Transparent, ink, 0.9);

            // Bars
            int barCount = input.GeometryCase == BeamPreviewGeometryCase.StressWide ? 5 : 3;
            for (int i = 0; i < barCount; i++)
            {
                double dx = bx + cov + 3 + i * (bw - (cov + 3) * 2) / Math.Max(1, barCount - 1);
                RevitDraftingPrimitives.DrawCircle(canvas, dx, by + cov + 3, compact ? 1.8 : 2.6, ink, ink, 0.4);
                RevitDraftingPrimitives.DrawCircle(canvas, dx, by + bh - cov - 3, compact ? 1.8 : 2.6, ink, ink, 0.4);
            }

            bool isDeepActive = (input.AutoDeepBeam && modelH >= Math.Max(300, input.DeepBeamThresholdMm)) ||
                                input.SectionLayoutMode == BeamSectionLayoutMode.Deep;
            if (isDeepActive)
            {
                // Draw web bars
                for (int r = 1; r <= 2; r++)
                {
                    double wy = by + bh * r / 3.0;
                    RevitDraftingPrimitives.DrawCircle(canvas, bx + cov + 3, wy, compact ? 1.6 : 2.3, ink, ink, 0.4);
                    RevitDraftingPrimitives.DrawCircle(canvas, bx + bw - cov - 3, wy, compact ? 1.6 : 2.3, ink, ink, 0.4);
                }
            }

            // Spot elevation
            if (input.SectionSpotElevations)
            {
                RevitDraftingPrimitives.DrawText(canvas, bx - earW - 28, by - 14, "-0.050", compact ? 7.5 : 8.5, ink, false);
                RevitDraftingPrimitives.DrawLine(canvas, bx - earW - 26, by, bx - earW, by, ink, 0.7);
            }

            // Dimensions
            if (input.AddDimensions)
            {
                double sideOff = Math.Max(10, Math.Min(36, (input.SectionSideDimOffsetMm / 200.0) * (compact ? 14 : 24)));
                double botOff = Math.Max(10, Math.Min(36, (input.SectionBottomDimOffsetMm / 200.0) * (compact ? 14 : 22)));
                RevitDraftingPrimitives.DrawDimV(canvas, bx - earW - sideOff, by, by + bh, ((int)modelH).ToString(), true);
                RevitDraftingPrimitives.DrawDimH(canvas, bx, bx + bw, by + bh + botOff, ((int)modelB).ToString(), false);
                if (input.SectionSlabThicknessDims)
                {
                    RevitDraftingPrimitives.DrawDimV(canvas, bx + bw + earW + 8, by, by + slabH, "150", false);
                }
            }

            // Tag placement by SectionLayoutMode
            if (input.SectionTagReinforcement)
            {
                bool tagLeft = input.SectionLayoutMode == BeamSectionLayoutMode.Left || input.SectionLayoutMode == BeamSectionLayoutMode.Split;
                bool reverse = input.SectionLayoutMode == BeamSectionLayoutMode.Reverse;
                double rowGap = Math.Max(2, Math.Min(16, input.SectionTagRowGapPaperMm * 2.5));
                double rowB = input.TagRowBOffsetMm > 0 ? Math.Min(34, input.TagRowBOffsetMm * 0.12) : 14;
                double rowD = input.TagRowDOffsetMm > 0 ? Math.Min(34, input.TagRowDOffsetMm * 0.12) : 14;
                double tx = tagLeft ? bx - earW - 46 : bx + bw + earW + (compact ? 10 : 24);
                if (reverse) tx = bx + bw + earW + 28;

                DrawCircleCallout(canvas, tx, by - rowB - (input.AutoSeparateTags ? rowGap * 0.4 : 0), topText, "1", ink, concrete);
                DrawCircleCallout(canvas, tx, by + bh + rowD - (input.AutoSeparateTags ? rowGap * 0.2 : 0), botText, "2", ink, concrete);
                RevitDraftingPrimitives.DrawText(canvas, tx, by + bh * 0.46, stirrupText + " a100", compact ? 7.5 : 8.5, ink, false);
                if (isDeepActive)
                {
                    RevitDraftingPrimitives.DrawText(canvas, bx + bw + earW + 10, by + bh * 0.30, "Thép thân", compact ? 7 : 8, subtle, false);
                }
            }
        }

        private static void DrawVerticalBreakLine(Canvas canvas, double x, double y1, double y2, Brush stroke, double thickness, double zig)
        {
            double mid = (y1 + y2) * 0.5;
            RevitDraftingPrimitives.DrawLine(canvas, x, y1, x, mid - zig, stroke, thickness);
            RevitDraftingPrimitives.DrawLine(canvas, x, mid - zig, x + zig * 0.8, mid - zig * 0.35, stroke, thickness);
            RevitDraftingPrimitives.DrawLine(canvas, x + zig * 0.8, mid - zig * 0.35, x - zig * 0.8, mid + zig * 0.35, stroke, thickness);
            RevitDraftingPrimitives.DrawLine(canvas, x - zig * 0.8, mid + zig * 0.35, x, mid + zig, stroke, thickness);
            RevitDraftingPrimitives.DrawLine(canvas, x, mid + zig, x, y2, stroke, thickness);
        }

        private static void DrawCircleCallout(Canvas canvas, double x, double y, string label, string mark, Brush ink, Brush bg)
        {
            RevitDraftingPrimitives.DrawText(canvas, x, y - 9, label, 8.2, ink, false);
            double cx = x + Math.Max(24, label.Length * 5.2) + 8;
            RevitDraftingPrimitives.DrawCircle(canvas, cx, y - 2, 7.5, bg, ink, 0.8);
            RevitDraftingPrimitives.DrawText(canvas, cx - (mark.Length > 1 ? 5.2 : 2.8), y - 7.5, mark, 7.2, ink, false);
        }

        public static void RenderLayoutThumbnail(Canvas canvas, BeamSectionLayoutMode mode, bool isDark)
        {
            if (canvas == null) return;
            canvas.Children.Clear();
            Brush stroke = isDark ? RevitDraftingPrimitives.Brush("#94A3B8") : RevitDraftingPrimitives.Brush("#475569");
            Brush accent = isDark ? RevitDraftingPrimitives.Brush("#38BDF8") : RevitDraftingPrimitives.Brush("#0F766E");
            double w = canvas.Width > 0 ? canvas.Width : 44;
            double h = canvas.Height > 0 ? canvas.Height : 28;
            double bx = w * 0.38, by = h * 0.2, bw = w * 0.24, bh = h * 0.6;
            RevitDraftingPrimitives.DrawRect(canvas, bx, by, bw, bh, Brushes.Transparent, stroke, 0.9);
            RevitDraftingPrimitives.DrawLine(canvas, bx - 6, by + 2, bx, by + 2, stroke, 0.7);
            RevitDraftingPrimitives.DrawLine(canvas, bx + bw, by + 2, bx + bw + 6, by + 2, stroke, 0.7);

            bool leftTags = mode == BeamSectionLayoutMode.Left || mode == BeamSectionLayoutMode.Split;
            bool split = mode == BeamSectionLayoutMode.Split || mode == BeamSectionLayoutMode.Reverse;
            if (leftTags || split)
            {
                RevitDraftingPrimitives.DrawLine(canvas, 3, by + 2, bx, by + 2, accent, 0.9);
                RevitDraftingPrimitives.DrawLine(canvas, 3, by + bh - 2, bx, by + bh - 2, accent, 0.9);
            }
            if (!leftTags || split)
            {
                RevitDraftingPrimitives.DrawLine(canvas, bx + bw, by + 2, w - 3, by + 2, accent, 0.9);
                RevitDraftingPrimitives.DrawLine(canvas, bx + bw, by + bh - 2, w - 3, by + bh - 2, accent, 0.9);
            }
            if (mode == BeamSectionLayoutMode.Deep)
            {
                RevitDraftingPrimitives.DrawLine(canvas, bx + bw, by + bh * 0.5, w - 3, by + bh * 0.5, accent, 0.9);
            }
        }
    }
}
