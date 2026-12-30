using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using KL.SlabRebar.Core.Section;
using SDK_HD.KStruct.RevitPreview;

namespace SDK_HD.KStruct.NativeDocumentation
{
    public sealed class SlabLongSectionPreviewInput
    {
        public string ViewTitle { get; set; } = "MẶT CẮT THÉP SÀN";
        public string DetailViewTypeName { get; set; } = string.Empty;
        public string ViewTemplateName { get; set; } = string.Empty;
        public int ViewScale { get; set; } = 50;
        public bool IsDark { get; set; }
        public SlabLongSectionMasterPlan Plan { get; set; }
    }

    /// <summary>
    /// Interactive Revit-style Detail Section simulation renderer for Slab Longitudinal Section UI.
    /// Draws live stepped concrete profile, beams/columns, top/bottom longitudinal bars + transverse bar dots,
    /// 2-tier grid dimensions, vertical step-change dimensions, spot elevations, and 90-degree L-leader rebar tags.
    /// </summary>
    internal static class SlabLongSectionPreviewRenderer
    {
        public static void Render(Canvas canvas, SlabLongSectionPreviewInput input)
        {
            if (canvas == null || input == null) return;
            canvas.Children.Clear();

            bool dark = input.IsDark;
            Brush bg = dark ? RevitDraftingPrimitives.Brush("#090E1A") : RevitDraftingPrimitives.Brush("#FFFFFF");
            Brush ink = dark ? RevitDraftingPrimitives.Brush("#E2E8F0") : RevitDraftingPrimitives.Brush("#1E293B");
            Brush muted = dark ? RevitDraftingPrimitives.Brush("#94A3B8") : RevitDraftingPrimitives.Brush("#64748B");
            Brush gridBrush = dark ? RevitDraftingPrimitives.Brush("#475569") : RevitDraftingPrimitives.Brush("#94A3B8");
            Brush concreteFill = dark ? RevitDraftingPrimitives.Brush("#1E293B") : RevitDraftingPrimitives.Brush("#F1F5F9");
            Brush supportFill = dark ? RevitDraftingPrimitives.Brush("#172033") : RevitDraftingPrimitives.Brush("#E2E8F0");
            Brush topBarBrush = dark ? RevitDraftingPrimitives.Brush("#F472B6") : RevitDraftingPrimitives.Brush("#BE185D");
            Brush botBarBrush = dark ? RevitDraftingPrimitives.Brush("#38BDF8") : RevitDraftingPrimitives.Brush("#0369A1");
            Brush dimBrush = dark ? RevitDraftingPrimitives.Brush("#CBD5E1") : RevitDraftingPrimitives.Brush("#0F172A");
            Brush spotBrush = dark ? RevitDraftingPrimitives.Brush("#34D399") : RevitDraftingPrimitives.Brush("#047857");
            Brush stepDimBrush = dark ? RevitDraftingPrimitives.Brush("#FBBF24") : RevitDraftingPrimitives.Brush("#B45309");

            canvas.Background = bg;

            double w = Math.Max(460, canvas.ActualWidth > 10 ? canvas.ActualWidth : 640);
            double h = Math.Max(320, canvas.ActualHeight > 10 ? canvas.ActualHeight : 420);

            // Outer drafting border
            RevitDraftingPrimitives.DrawRect(canvas, 8, 8, w - 16, h - 16, Brushes.Transparent,
                dark ? RevitDraftingPrimitives.Brush("#334155") : RevitDraftingPrimitives.Brush("#CBD5E1"), 1.0);

            var plan = input.Plan;
            if (plan == null || plan.Segments == null || plan.Segments.Count == 0)
            {
                RevitDraftingPrimitives.DrawText(canvas, 28, 36,
                    "Chưa có sàn hợp lệ để mô phỏng mặt cắt. Hãy chọn Tầng có sàn hoặc bấm 'Chọn sàn trên mô hình...'.",
                    11, muted);
                return;
            }

            // Header badge (View Type + Template + Scale)
            string tplBadge = string.IsNullOrWhiteSpace(input.ViewTemplateName) ? "Không Template" : input.ViewTemplateName;
            string vftBadge = string.IsNullOrWhiteSpace(input.DetailViewTypeName) ? "Detail" : input.DetailViewTypeName;
            RevitDraftingPrimitives.DrawText(canvas, 18, 14,
                $"REVIT DETAIL PREVIEW  ·  {vftBadge}  ·  Template: {tplBadge}  ·  Tỷ lệ 1:{Math.Max(1, input.ViewScale)}",
                9.0, muted, true);

            // Compute world-to-canvas transform with comfortable vertical exaggeration on thin slabs so bars/steps/tags read crisply
            double minU = plan.RecommendedCropMinUMm;
            double maxU = plan.RecommendedCropMaxUMm;
            if (maxU - minU < 500) { minU -= 1000; maxU += 1000; }

            double slabMinV = plan.Segments.Min(s => s.BottomVMm);
            double slabMaxV = plan.Segments.Max(s => s.TopVMm);
            if (plan.Supports != null && plan.Supports.Count > 0)
                slabMinV = Math.Min(slabMinV, plan.Supports.Min(s => s.BottomVMm));

            double minV = Math.Min(plan.RecommendedCropMinVMm, slabMinV - 800);
            double maxV = Math.Max(plan.RecommendedCropMaxVMm, slabMaxV + 800);
            if (maxV - minV < 800) { minV -= 500; maxV += 500; }

            double padL = 56, padR = 46, padT = 46, padB = 46;
            double availW = Math.Max(200, w - padL - padR);
            double availH = Math.Max(160, h - padT - padB);

            double scaleU = availW / (maxU - minU);
            double rawScaleV = availH / (maxV - minV);
            // Gentle vertical magnification (up to 2.4x) when building span >> section height so thin 100mm slabs & rebar dots are clearly legible
            double scaleV = Math.Min(rawScaleV, Math.Max(scaleU, Math.Min(rawScaleV, scaleU * 2.4)));
            double usedW = (maxU - minU) * scaleU;
            double usedH = (maxV - minV) * scaleV;
            double originX = padL + (availW - usedW) * 0.5;
            double originY = padT + (availH - usedH) * 0.5;

            Func<double, double> X = u => originX + (u - minU) * scaleU;
            Func<double, double> Y = v => originY + (maxV - v) * scaleV;

            // 1. Draw vertical Grid lines + Grid bubbles outside outer dimensions
            double gridTopY = Math.Max(34, Y(maxV) - 6);
            double gridBotY = Math.Min(h - 32, Y(minV) + 6);
            foreach (var g in plan.Grids)
            {
                double gx = X(g.CoordUMm);
                RevitDraftingPrimitives.DrawLine(canvas, gx, gridTopY, gx, gridBotY,
                    gridBrush, 0.75, new DoubleCollection { 6, 3, 1.5, 3 });
                double r = 8.5;
                RevitDraftingPrimitives.DrawCircle(canvas, gx, gridBotY + r + 1, r, bg, ink, 1.0);
                string gName = string.IsNullOrWhiteSpace(g.Name) ? "?" : g.Name;
                RevitDraftingPrimitives.DrawText(canvas, gx - (gName.Length * 2.6), gridBotY + r - 5.5, gName, 8.5, ink, true);
            }

            // 2. Draw intersecting Beams / Column supports
            if (plan.Supports != null)
            {
                foreach (var sup in plan.Supports)
                {
                    double sx1 = X(sup.MinUMm);
                    double sx2 = X(sup.MaxUMm);
                    double syTop = Y(sup.TopVMm);
                    double syBot = Y(sup.BottomVMm);
                    RevitDraftingPrimitives.DrawRect(canvas, Math.Min(sx1, sx2), Math.Min(syTop, syBot),
                        Math.Max(3, Math.Abs(sx2 - sx1)), Math.Max(4, Math.Abs(syBot - syTop)),
                        supportFill, ink, 0.9);
                }
            }

            // 3. Draw stepped concrete Floor segments + step vertical connector walls if adjacent slabs step
            var orderedSegs = plan.Segments.OrderBy(s => s.MinUMm).ToList();
            for (int i = 0; i < orderedSegs.Count; i++)
            {
                var seg = orderedSegs[i];
                double sx1 = X(seg.MinUMm);
                double sx2 = X(seg.MaxUMm);
                double syTop = Y(seg.TopVMm);
                double syBot = Y(seg.BottomVMm);
                double rectH = Math.Max(8.0, syBot - syTop);
                RevitDraftingPrimitives.DrawRect(canvas, sx1, syTop, Math.Max(6, sx2 - sx1), rectH, concreteFill, ink, 1.35);

                // Draw top/bottom longitudinal rebar lines + transverse rebar dots inside each slab segment
                double coverPx = Math.Min(3.0, rectH * 0.24);
                double yTopBar = syTop + coverPx;
                double yBotBar = syTop + rectH - coverPx;
                if (sx2 - sx1 > 10)
                {
                    RevitDraftingPrimitives.DrawLine(canvas, sx1 + 2, yTopBar, sx2 - 2, yTopBar, topBarBrush, 1.25);
                    RevitDraftingPrimitives.DrawLine(canvas, sx1 + 2, yBotBar, sx2 - 2, yBotBar, botBarBrush, 1.35);

                    int dotCount = Math.Max(3, Math.Min(26, (int)((sx2 - sx1) / 14.0)));
                    double stepPx = (sx2 - sx1 - 8) / Math.Max(1, dotCount - 1);
                    for (int d = 0; d < dotCount; d++)
                    {
                        double dx = sx1 + 4 + d * stepPx;
                        RevitDraftingPrimitives.DrawCircle(canvas, dx, yTopBar + 1.4, 1.3, topBarBrush, topBarBrush, 0.4);
                        RevitDraftingPrimitives.DrawCircle(canvas, dx, yBotBar - 1.4, 1.3, botBarBrush, botBarBrush, 0.4);
                    }
                }
            }

            // 4. Draw 2-tier Grid Dimensions (span-by-span + overall)
            if (plan.GridDimChains != null && plan.Grids.Count >= 2)
            {
                var gridCoordById = plan.Grids.ToDictionary(g => g.Id, g => g.CoordUMm, StringComparer.Ordinal);
                foreach (var chain in plan.GridDimChains)
                {
                    double dy = Y(chain.LineVMm);
                    for (int i = 0; i < chain.GridIds.Count - 1; i++)
                    {
                        if (!gridCoordById.TryGetValue(chain.GridIds[i], out double uA) ||
                            !gridCoordById.TryGetValue(chain.GridIds[i + 1], out double uB))
                            continue;
                        double lenMm = Math.Abs(uB - uA);
                        DrawThemedDimH(canvas, X(uA), X(uB), dy, Math.Round(lenMm).ToString("0", CultureInfo.InvariantCulture), dimBrush);
                    }
                }
            }

            // 5. Draw Step-Change & Slab Thickness Vertical Dimensions ("Dim giật cấp sàn thay đổi")
            if (plan.StepDims != null)
            {
                foreach (var sd in plan.StepDims)
                {
                    if (sd.ElevationsVMm == null || sd.ElevationsVMm.Count < 2) continue;
                    double dx = X(sd.DimLineUMm);
                    Brush b = sd.IsStepTransition ? stepDimBrush : dimBrush;
                    for (int i = 0; i < sd.ElevationsVMm.Count - 1; i++)
                    {
                        double vA = sd.ElevationsVMm[i];
                        double vB = sd.ElevationsVMm[i + 1];
                        double dMm = Math.Abs(vB - vA);
                        DrawThemedDimV(canvas, dx, Y(vB), Y(vA), Math.Round(dMm).ToString("0", CultureInfo.InvariantCulture), b);
                    }
                }
            }

            // 6. Draw Spot Elevations ("Có cao độ") on each distinct slab top level
            if (plan.SpotElevations != null)
            {
                foreach (var sp in plan.SpotElevations)
                {
                    double ox = X(sp.AtUMm);
                    double oy = Y(sp.TopVMm);
                    double bx = X(sp.BendUMm);
                    double by = Math.Min(oy - 14, Y(sp.BendVMm));
                    double dir = sp.EndUMm >= sp.BendUMm ? 1.0 : -1.0;
                    double ex = bx + dir * 38;

                    // Triangle pointer + leader shoulder
                    var tri = new Polygon
                    {
                        Stroke = spotBrush,
                        Fill = Brushes.Transparent,
                        StrokeThickness = 1.0,
                        Points = new PointCollection
                        {
                            new Point(ox, oy),
                            new Point(ox - 4, oy - 7),
                            new Point(ox + 4, oy - 7)
                        }
                    };
                    canvas.Children.Add(tri);
                    RevitDraftingPrimitives.DrawLine(canvas, ox, oy - 7, bx, by, spotBrush, 0.85);
                    RevitDraftingPrimitives.DrawLine(canvas, bx, by, ex, by, spotBrush, 0.85);
                    RevitDraftingPrimitives.DrawText(canvas, dir > 0 ? bx + 3 : ex + 2, by - 12, sp.FormattedMeters, 8.2, spotBrush, true);
                }
            }

            // 7. Draw 90-degree L-leader Rebar Tags following longitudinal beam rule
            if (plan.RebarTags != null)
            {
                foreach (var tag in plan.RebarTags)
                {
                    Brush tb = tag.PlaceAbove ? topBarBrush : botBarBrush;
                    double ax = X(tag.AnchorUMm);
                    double ay = Y(tag.AnchorVMm);
                    double ey = Y(tag.ElbowVMm);
                    // Clamp visual vertical leader length neatly in schematic canvas
                    if (tag.PlaceAbove && ey > ay - 14) ey = ay - 16 - tag.RailIndex * 14;
                    if (!tag.PlaceAbove && ey < ay + 14) ey = ay + 16 + tag.RailIndex * 14;

                    double hLegPx = Math.Max(26, Math.Abs(X(tag.HeadUMm) - ax));
                    double hx = ax + (tag.Side >= 0 ? hLegPx : -hLegPx);

                    // Exact 90-degree L-leader: (ax, ay) -> (ax, ey) -> (hx, ey)
                    RevitDraftingPrimitives.DrawCircle(canvas, ax, ay, 1.8, tb, tb, 0.5);
                    RevitDraftingPrimitives.DrawLine(canvas, ax, ay, ax, ey, tb, 0.9);
                    RevitDraftingPrimitives.DrawLine(canvas, ax, ey, hx, ey, tb, 0.9);

                    string lbl = string.IsNullOrWhiteSpace(tag.PreviewLabel) ? "\u00D810a150" : tag.PreviewLabel;
                    double textW = lbl.Length * 5.0;
                    double tx = tag.Side >= 0 ? (ax + 4) : (hx + 2);
                    if (tag.Side < 0 && ax - hx < textW)
                        tx = ax - textW - 3;
                    RevitDraftingPrimitives.DrawText(canvas, tx, ey - 12, lbl, 8.2, tb, true);
                }
            }

            // Footer View Title matching Revit viewport title (theme-aware for negative/dark mode)
            string title = string.IsNullOrWhiteSpace(input.ViewTitle) ? "MẶT CẮT THÉP SÀN" : input.ViewTitle;
            string scaleStr = "Tỷ lệ 1:" + Math.Max(1, input.ViewScale);
            double fy = h - 22;
            double fx = 24;
            double lineW = Math.Min(290, w * 0.48);
            Brush accentRing = dark ? RevitDraftingPrimitives.Brush("#38BDF8") : ink;
            RevitDraftingPrimitives.DrawCircle(canvas, fx, fy, 7.5, bg, accentRing, 1.1);
            RevitDraftingPrimitives.DrawText(canvas, fx - 3, fy - 6.5, "1", 8.5, ink, true);
            RevitDraftingPrimitives.DrawLine(canvas, fx + 9.5, fy, fx + lineW, fy, accentRing, 0.9);
            RevitDraftingPrimitives.DrawText(canvas, fx + 13, fy - 12, title, 8.5, ink, true);
            RevitDraftingPrimitives.DrawText(canvas, fx + 13, fy + 1.5, scaleStr, 7.5, muted, false);
        }

        private static void DrawThemedDimH(Canvas canvas, double x1, double x2, double y, string label, Brush brush)
        {
            double lo = Math.Min(x1, x2);
            double hi = Math.Max(x1, x2);
            if (hi - lo < 4) return;
            const double tick = 3.0;
            RevitDraftingPrimitives.DrawLine(canvas, lo - 3, y, hi + 3, y, brush, 0.8);
            RevitDraftingPrimitives.DrawLine(canvas, lo - tick, y + tick, lo + tick, y - tick, brush, 1.2);
            RevitDraftingPrimitives.DrawLine(canvas, hi - tick, y + tick, hi + tick, y - tick, brush, 1.2);
            RevitDraftingPrimitives.DrawText(canvas, (lo + hi) * 0.5 - (label.Length * 2.4), y - 12, label, 8.2, brush, true);
        }

        private static void DrawThemedDimV(Canvas canvas, double x, double yTop, double yBot, string label, Brush brush)
        {
            double lo = Math.Min(yTop, yBot);
            double hi = Math.Max(yTop, yBot);
            if (hi - lo < 3) return;
            const double tick = 2.8;
            RevitDraftingPrimitives.DrawLine(canvas, x, lo - 3, x, hi + 3, brush, 0.85);
            RevitDraftingPrimitives.DrawLine(canvas, x - tick, lo + tick, x + tick, lo - tick, brush, 1.2);
            RevitDraftingPrimitives.DrawLine(canvas, x - tick, hi + tick, x + tick, hi - tick, brush, 1.2);
            RevitDraftingPrimitives.DrawText(canvas, x - (label.Length * 5.2) - 4, (lo + hi) * 0.5 - 5.5, label, 8.0, brush, true);
        }
    }
}
