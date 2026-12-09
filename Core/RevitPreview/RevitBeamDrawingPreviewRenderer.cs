using System;
using System.Windows.Controls;
using System.Windows.Media;

namespace SDK_HD.KStruct.RevitPreview
{
    public sealed class BeamDrawingPreviewInput
    {
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public string TitleBlockLabel { get; set; }
        public bool CreateLongitudinal { get; set; }
        public bool CreateCross { get; set; }
        public bool AddDimensions { get; set; }
        public double ElevationOffsetMm { get; set; }
        public ProjectTagSnapshot ProjectTags { get; set; }
        public bool IsDark { get; set; }
    }

    // Shared Revit Sheet simulation renderer for Beam Documentation UI.
    public static class RevitBeamDrawingPreviewRenderer
    {
        public static void Render(Canvas canvas, BeamDrawingPreviewInput input)
        {
            if (canvas == null || input == null) return;
            canvas.Children.Clear();
            canvas.Background = input.IsDark ? RevitDraftingPrimitives.Brush("#0F172A") : RevitDraftingPrimitives.Brush("#E2E8F0");
            double w = Math.Max(420, canvas.ActualWidth);
            double h = Math.Max(320, canvas.ActualHeight);

            double pad = 16;
            double sheetW = w - pad * 2;
            double sheetH = h - pad * 2;
            RevitDraftingPrimitives.DrawSheetFrame(canvas, pad, pad, sheetW, sheetH,
                input.SheetNumber, input.SheetName, "1:25 / 1:15");

            double usableW = sheetW - Math.Min(94, sheetW * 0.16) - 22;
            double left = pad + 18;
            Brush concrete = RevitDraftingPrimitives.Brush("#F8FAFC");
            Brush supportBrush = RevitDraftingPrimitives.Brush("#E2E8F0");
            Brush topBar = RevitDraftingPrimitives.Brush("#1D4ED8");
            Brush botBar = RevitDraftingPrimitives.Brush("#B91C1C");
            Brush stirrup = RevitDraftingPrimitives.Brush("#475569");

            if (!input.CreateLongitudinal && !input.CreateCross)
            {
                RevitDraftingPrimitives.DrawText(canvas, left + 20, pad + 40,
                    "Chọn ít nhất Mặt cắt dọc hoặc Mặt cắt ngang để xem bản vẽ giả lập Revit.",
                    11, RevitDraftingPrimitives.Brush("#64748B"));
                return;
            }

            int vpNum = 1;
            if (input.CreateLongitudinal)
            {
                double vpTop = pad + 26;
                double vpH = input.CreateCross ? sheetH * 0.42 : sheetH * 0.72;
                RevitDraftingPrimitives.DrawCropBox(canvas, left, vpTop, usableW, vpH);

                double beamX = left + 42;
                double beamW = Math.Max(140, usableW - 84);
                double beamH = Math.Min(56, vpH * 0.34);
                double beamY = vpTop + (vpH - beamH) * 0.48;

                // Supports (columns at both ends) with Revit breaklines
                double colW = 24;
                double colTop = beamY - 14;
                double colBottom = beamY + beamH + 20;
                Brush colStroke = RevitDraftingPrimitives.Brush("#0F172A");
                foreach (double colX in new[] { beamX - colW, beamX + beamW })
                {
                    RevitDraftingPrimitives.DrawRect(canvas, colX, colTop, colW, colBottom - colTop, supportBrush, null, 0);
                    RevitDraftingPrimitives.DrawLine(canvas, colX, colTop, colX, colBottom, colStroke, 1.2);
                    RevitDraftingPrimitives.DrawLine(canvas, colX + colW, colTop, colX + colW, colBottom, colStroke, 1.2);
                    RevitDraftingPrimitives.DrawBreakLineH(canvas, colX, colX + colW, colTop, colStroke, 1.1, 4.0, 3.5, 3.5);
                    RevitDraftingPrimitives.DrawBreakLineH(canvas, colX, colX + colW, colBottom, colStroke, 1.1, 4.0, 3.5, 3.5);
                }

                // Beam body
                RevitDraftingPrimitives.DrawRect(canvas, beamX, beamY, beamW, beamH, concrete, RevitDraftingPrimitives.Brush("#0F172A"), 1.6);

                // Top & bottom longitudinal rebars with anchorage into columns
                RevitDraftingPrimitives.DrawLine(canvas, beamX - colW + 6, beamY + 7, beamX + beamW + colW - 6, beamY + 7, topBar, 1.8);
                RevitDraftingPrimitives.DrawLine(canvas, beamX - colW + 6, beamY + beamH - 7, beamX + beamW + colW - 6, beamY + beamH - 7, botBar, 1.8);

                // Stirrups (denser near supports, wider at midspan)
                int count = Math.Max(12, Math.Min(28, (int)(beamW / 14)));
                for (int i = 1; i < count; i++)
                {
                    double t = (double)i / count;
                    bool dense = t < 0.25 || t > 0.75;
                    if (!dense && i % 2 == 1) continue;
                    double sx = beamX + beamW * t;
                    RevitDraftingPrimitives.DrawLine(canvas, sx, beamY + 5, sx, beamY + beamH - 5, stirrup, 0.85);
                }

                // Section cut lines 1-1 (support) and 2-2 (midspan)
                if (input.CreateCross)
                {
                    RevitDraftingPrimitives.DrawSectionCutLine(canvas, beamX + beamW * 0.16, beamY - 16, beamX + beamW * 0.16, beamY + beamH + 16, "1", true);
                    RevitDraftingPrimitives.DrawSectionCutLine(canvas, beamX + beamW * 0.50, beamY - 16, beamX + beamW * 0.50, beamY + beamH + 16, "2", true);
                }

                if (input.AddDimensions)
                {
                    RevitDraftingPrimitives.DrawDimH(canvas, beamX, beamX + beamW, beamY + beamH + 26, "L (model)", false);
                    RevitDraftingPrimitives.DrawDimV(canvas, beamX - colW - 14, beamY, beamY + beamH, "h", true);
                }

                if (input.ProjectTags != null)
                {
                    var rk = input.ProjectTags.RebarTagKind == RebarTagPreviewKind.None ? RebarTagPreviewKind.Standard : input.ProjectTags.RebarTagKind;
                    RevitDraftingPrimitives.DrawRebarTagLeader(canvas, beamX + beamW * 0.32, beamY + 7, beamX + beamW * 0.36, beamY - 12, "Thép trên", topBar, rk);
                    RevitDraftingPrimitives.DrawRebarTagLeader(canvas, beamX + beamW * 0.62, beamY + beamH - 7, beamX + beamW * 0.66, beamY + beamH + 14, "Thép dưới", botBar, rk);
                }

                RevitDraftingPrimitives.DrawViewportTitleRef(canvas, left + 10, vpTop + vpH + 14, vpNum++, "MẶT CẮT DỌC DẦM", "25", Math.Min(200, usableW - 24));
            }

            if (input.CreateCross)
            {
                double secTop = input.CreateLongitudinal ? pad + sheetH * 0.54 : pad + 32;
                double secH = Math.Max(90, sheetH - (secTop - pad) - 42);
                double secW = Math.Min(150, (usableW - 20) * 0.45);
                string[] titles = { "MẶT CẮT 1-1 (GỐI)", "MẶT CẮT 2-2 (NHỊP)" };
                for (int i = 0; i < 2; i++)
                {
                    double sx = left + i * (secW + 24);
                    RevitDraftingPrimitives.DrawCropBox(canvas, sx, secTop, secW, secH);
                    double bw = Math.Min(48, secW * 0.36);
                    double bh = Math.Min(82, secH * 0.62);
                    double bx = sx + (secW - bw) * 0.5;
                    double by = secTop + (secH - bh) * 0.5;
                    RevitDraftingPrimitives.DrawRect(canvas, bx, by, bw, bh, concrete, RevitDraftingPrimitives.Brush("#0F172A"), 1.5);
                    RevitDraftingPrimitives.DrawRect(canvas, bx + 5, by + 5, bw - 10, bh - 10, Brushes.Transparent, stirrup, 1.1);
                    for (int k = 0; k < 3; k++)
                    {
                        double dx = bx + 8 + k * (bw - 16) / 2.0;
                        RevitDraftingPrimitives.DrawCircle(canvas, dx, by + 8, 2.2, topBar, topBar, 0.4);
                        RevitDraftingPrimitives.DrawCircle(canvas, dx, by + bh - 8, 2.2, botBar, botBar, 0.4);
                    }
                    if (input.AddDimensions)
                    {
                        RevitDraftingPrimitives.DrawDimH(canvas, bx, bx + bw, by - 12, "b", true);
                        RevitDraftingPrimitives.DrawDimV(canvas, bx - 12, by, by + bh, "h", true);
                    }
                    RevitDraftingPrimitives.DrawViewportTitleRef(canvas, sx + 8, secTop + secH + 14, vpNum++, titles[i], "15", Math.Max(90, secW - 14));
                }
            }

            if (input.ProjectTags != null && !string.IsNullOrWhiteSpace(input.ProjectTags.RebarTagLabel))
            {
                RevitDraftingPrimitives.DrawText(canvas, left, pad + sheetH - 18,
                    "Tag project (chỉ đọc): " + input.ProjectTags.RebarTagLabel,
                    8.5, RevitDraftingPrimitives.Brush("#0369A1"), true);
            }
        }
    }
}
