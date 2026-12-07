using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Point = System.Windows.Point;
using WpfLine = System.Windows.Shapes.Line;
using WpfRect = System.Windows.Shapes.Rectangle;
using WpfEllipse = System.Windows.Shapes.Ellipse;
using WpfPolyline = System.Windows.Shapes.Polyline;
using MediaColor = System.Windows.Media.Color;

namespace SDK_HD.KStruct.RevitPreview
{
    public sealed class ProjectTagSnapshot
    {
        public string RebarTagLabel { get; set; }
        public RebarTagPreviewKind RebarTagKind { get; set; }
        public string HostTagLabel { get; set; }
        public ElementTagPreviewShape HostTagShape { get; set; }
    }

    // Read-only inspector for Tag Families already loaded in the Revit project.
    public static class RevitProjectTagCatalog
    {
        public static ProjectTagSnapshot ReadForCategory(Document doc, BuiltInCategory hostTagCategory, string preferredRebarTagName = null)
        {
            var result = new ProjectTagSnapshot
            {
                RebarTagKind = RevitTagStyleDetector.DetectRebarTag(preferredRebarTagName),
                RebarTagLabel = preferredRebarTagName ?? ""
            };
            if (doc == null) return result;
            try
            {
                ElementType hostTag = new FilteredElementCollector(doc)
                    .OfCategory(hostTagCategory)
                    .WhereElementIsElementType()
                    .Cast<ElementType>()
                    .FirstOrDefault();
                if (hostTag != null)
                {
                    result.HostTagLabel = hostTag.FamilyName + " : " + hostTag.Name;
                    result.HostTagShape = RevitTagStyleDetector.DetectElementTag(hostTag.FamilyName, hostTag.Name);
                }

                if (string.IsNullOrWhiteSpace(preferredRebarTagName))
                {
                    ElementType rebarTag = new FilteredElementCollector(doc)
                        .OfCategory(BuiltInCategory.OST_RebarTags)
                        .WhereElementIsElementType()
                        .Cast<ElementType>()
                        .FirstOrDefault();
                    if (rebarTag != null)
                    {
                        result.RebarTagLabel = rebarTag.FamilyName + " : " + rebarTag.Name;
                        result.RebarTagKind = RevitTagStyleDetector.DetectRebarTag(rebarTag.Name, rebarTag.FamilyName, rebarTag.Name);
                    }
                }
            }
            catch
            {
                // Strictly read-only preview helper; never block or modify document on missing categories.
            }
            return result;
        }
    }

    public sealed class ProjectBreakLineItem
    {
        public string Label { get; set; }
        public List<double[]> NormalizedSegments { get; set; } = new List<double[]>();
    }

    public sealed class ProjectBreakLineSnapshot
    {
        public List<ProjectBreakLineItem> Items { get; set; } = new List<ProjectBreakLineItem>();
        public string DefaultLabel { get; set; }
    }

    // Read-only inspector for Break Line Detail Item families already loaded in the Revit project.
    public static class RevitProjectBreakLineCatalog
    {
        public static ProjectBreakLineSnapshot Read(Document doc)
        {
            var result = new ProjectBreakLineSnapshot();
            if (doc == null) return result;
            try
            {
                var detailTypes = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_DetailComponents)
                    .WhereElementIsElementType()
                    .Cast<ElementType>()
                    .Where(t => t != null)
                    .ToList();

                var candidates = detailTypes
                    .Where(t => IsBreakLineName(t.FamilyName) || IsBreakLineName(t.Name))
                    .OrderByDescending(t => ScoreBreakLineName(t.FamilyName, t.Name))
                    .ThenBy(t => t.FamilyName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (ElementType sym in candidates)
                {
                    string label = string.IsNullOrWhiteSpace(sym.FamilyName)
                        ? sym.Name
                        : sym.FamilyName + " : " + sym.Name;
                    if (result.Items.Any(i => string.Equals(i.Label, label, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    result.Items.Add(new ProjectBreakLineItem
                    {
                        Label = label,
                        NormalizedSegments = ExtractNormalized2DSegments(sym)
                    });
                }
                if (result.Items.Count > 0)
                    result.DefaultLabel = result.Items[0].Label;
            }
            catch
            {
                // Strictly read-only preview helper; never block or modify document.
            }
            return result;
        }

        public static bool IsBreakLineName(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.ToLowerInvariant();
            return s.Contains("break") || s.Contains("ngat") || s.Contains("ngắt") ||
                s.Contains("cat net") || s.Contains("net cat") || s.Contains("nét cắt");
        }

        private static int ScoreBreakLineName(string familyName, string typeName)
        {
            string combined = ((familyName ?? "") + " " + (typeName ?? "")).ToLowerInvariant();
            int score = 0;
            if (combined.Contains("break line") || combined.Contains("breakline")) score += 20;
            if (combined.Contains("m_break")) score += 10;
            if (combined.Contains("detail") || combined.Contains("mask")) score += 4;
            return score;
        }

        private static List<double[]> ExtractNormalized2DSegments(ElementType symbol)
        {
            var segments = new List<double[]>();
            try
            {
                var raw = new List<double[]>();
                var geom = symbol.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine });
                if (geom != null) Collect2DCurves(geom, raw);
                if (raw.Count == 0) return segments;

                double minX = raw.Min(s => Math.Min(s[0], s[2]));
                double maxX = raw.Max(s => Math.Max(s[0], s[2]));
                double minY = raw.Min(s => Math.Min(s[1], s[3]));
                double maxY = raw.Max(s => Math.Max(s[1], s[3]));
                double spanX = maxX - minX;
                double spanY = maxY - minY;
                if (spanX < 1e-6 && spanY < 1e-6) return segments;

                // Orient longest span horizontally so the breakline fits horizontal column cuts.
                bool transpose = spanY > spanX * 1.2;
                double uMin = transpose ? minY : minX;
                double uSpan = Math.Max(1e-6, transpose ? spanY : spanX);
                double vMid = transpose ? (minX + maxX) * 0.5 : (minY + maxY) * 0.5;
                double vSpan = Math.Max(1e-6, transpose ? spanX : spanY);

                foreach (double[] s in raw.Take(48))
                {
                    double u1 = ((transpose ? s[1] : s[0]) - uMin) / uSpan;
                    double v1 = ((transpose ? s[0] : s[1]) - vMid) / vSpan;
                    double u2 = ((transpose ? s[3] : s[2]) - uMin) / uSpan;
                    double v2 = ((transpose ? s[2] : s[3]) - vMid) / vSpan;
                    segments.Add(new[] { u1, v1, u2, v2 });
                }
            }
            catch
            {
                // Some detail item symbols only produce geometry when placed; fallback to standard Revit zigzag.
            }
            return segments;
        }

        private static void Collect2DCurves(GeometryElement geom, List<double[]> target)
        {
            foreach (GeometryObject obj in geom)
            {
                if (obj is Curve curve && curve.IsBound)
                {
                    IList<XYZ> pts = curve.Tessellate();
                    for (int i = 1; i < pts.Count; i++)
                    {
                        target.Add(new[] { pts[i - 1].X, pts[i - 1].Y, pts[i].X, pts[i].Y });
                        if (target.Count >= 48) return;
                    }
                }
                else if (obj is GeometryInstance inst)
                {
                    GeometryElement symGeom = inst.GetSymbolGeometry();
                    if (symGeom != null) Collect2DCurves(symGeom, target);
                }
            }
        }
    }

    // Shared Revit-style WPF drafting primitives for Sheet, Plan, Elevation, and Section simulation.
    public static class RevitDraftingPrimitives
    {
        public static SolidColorBrush Brush(string hex) =>
            new SolidColorBrush((MediaColor)ColorConverter.ConvertFromString(hex));

        public static WpfRect DrawRect(Canvas canvas, double x, double y, double w, double h,
            Brush fill, Brush stroke, double thickness = 1.0, DoubleCollection dash = null)
        {
            if (w <= 0 || h <= 0) return null;
            var rect = new WpfRect
            {
                Width = w,
                Height = h,
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = thickness
            };
            if (dash != null) rect.StrokeDashArray = dash;
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            canvas.Children.Add(rect);
            return rect;
        }

        public static WpfLine DrawLine(Canvas canvas, double x1, double y1, double x2, double y2,
            Brush stroke, double thickness = 1.0, DoubleCollection dash = null)
        {
            var line = new WpfLine
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = stroke,
                StrokeThickness = thickness
            };
            if (dash != null) line.StrokeDashArray = dash;
            canvas.Children.Add(line);
            return line;
        }

        public static TextBlock DrawText(Canvas canvas, double x, double y, string text,
            double size, Brush brush, bool bold = false)
        {
            var tb = new TextBlock
            {
                Text = text ?? "",
                FontSize = size,
                Foreground = brush,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
            };
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            canvas.Children.Add(tb);
            return tb;
        }

        public static WpfEllipse DrawCircle(Canvas canvas, double cx, double cy, double r,
            Brush fill, Brush stroke, double thickness = 1.0, DoubleCollection dash = null)
        {
            var c = new WpfEllipse
            {
                Width = r * 2,
                Height = r * 2,
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = thickness
            };
            if (dash != null) c.StrokeDashArray = dash;
            Canvas.SetLeft(c, cx - r);
            Canvas.SetTop(c, cy - r);
            canvas.Children.Add(c);
            return c;
        }

        public static void DrawSheetFrame(Canvas canvas, double x, double y, double width, double height,
            string sheetNumber, string sheetName, string scaleText, string subtitle = "REVIT 2024")
        {
            DrawRect(canvas, x, y, width, height, Brushes.White, Brush("#0F172A"), 1.5);
            DrawRect(canvas, x + 6, y + 6, width - 12, height - 12, Brushes.Transparent, Brush("#334155"), 0.7);
            double tbW = Math.Min(94, width * 0.16);
            double tbX = x + width - 6 - tbW;
            double tbH = height - 12;
            DrawRect(canvas, tbX, y + 6, tbW, tbH, Brush("#F8FAFC"), Brush("#0F172A"), 1.0);
            DrawLine(canvas, tbX, y + height - 125, tbX + tbW, y + height - 125, Brush("#0F172A"), 0.8);
            DrawLine(canvas, tbX, y + height - 72, tbX + tbW, y + height - 72, Brush("#0F172A"), 0.8);
            DrawLine(canvas, tbX, y + height - 36, tbX + tbW, y + height - 36, Brush("#0F172A"), 0.8);
            DrawText(canvas, tbX + 10, y + 18, "KSTRUCT", 10.5, Brush("#0369A1"), true);
            DrawText(canvas, tbX + 10, y + 33, subtitle, 8, Brush("#64748B"));
            DrawText(canvas, tbX + 8, y + height - 120, "TÊN BẢN VẼ", 7.5, Brush("#64748B"));
            string safeName = string.IsNullOrWhiteSpace(sheetName) ? "KSTRUCT SHEET" : sheetName.Trim();
            if (safeName.Length > 14) safeName = safeName.Substring(0, 14);
            DrawText(canvas, tbX + 8, y + height - 106, safeName, 8.5, Brush("#0F172A"), true);
            DrawText(canvas, tbX + 8, y + height - 67, "TỶ LỆ", 7.5, Brush("#64748B"));
            DrawText(canvas, tbX + 8, y + height - 54, string.IsNullOrWhiteSpace(scaleText) ? "1:20" : scaleText, 8.5, Brush("#0F172A"), true);
            string safeNum = string.IsNullOrWhiteSpace(sheetNumber) ? "KC-01" : sheetNumber.Trim();
            DrawText(canvas, tbX + 8, y + height - 28, safeNum, 9.5, Brush("#0F172A"), true);
        }

        public static void DrawViewportTitleRef(Canvas canvas, double x, double y, int number, string title, string scale, double lineWidth = 148)
        {
            DrawCircle(canvas, x, y, 7, Brushes.White, Brush("#0F172A"), 1.0);
            DrawText(canvas, x - 3, y - 6, number.ToString(), 8.5, Brush("#0F172A"), true);
            DrawLine(canvas, x + 9, y, x + lineWidth, y, Brush("#0F172A"), 0.9);
            DrawText(canvas, x + 12, y - 11, title, 8, Brush("#0F172A"), true);
            DrawText(canvas, x + 12, y + 1, "Tỷ lệ " + (scale.StartsWith("1:") ? scale : "1:" + scale), 7.5, Brush("#475569"));
        }

        public static void DrawCropBox(Canvas canvas, double x, double y, double w, double h)
        {
            DrawRect(canvas, x, y, w, h, Brushes.Transparent, Brush("#2563EB"), 0.85, new DoubleCollection { 4, 2 });
        }

        public static void DrawDimH(Canvas canvas, double x1, double x2, double y, string label, bool compact = false)
        {
            double tick = compact ? 2.5 : 3.8;
            DrawLine(canvas, x1 - 4, y, x2 + 4, y, Brush("#1E293B"), 0.8);
            DrawLine(canvas, x1 - tick, y + tick, x1 + tick, y - tick, Brush("#1E293B"), 1.25);
            DrawLine(canvas, x2 - tick, y + tick, x2 + tick, y - tick, Brush("#1E293B"), 1.25);
            DrawText(canvas, (x1 + x2) * 0.5 - 12, y - (compact ? 10 : 13), label, compact ? 7.5 : 9.5, Brush("#0F172A"), true);
        }

        public static void DrawDimV(Canvas canvas, double x, double y1, double y2, string label, bool compact = false)
        {
            double tick = compact ? 2.5 : 3.8;
            DrawLine(canvas, x, y1 - 4, x, y2 + 4, Brush("#1E293B"), 0.8);
            DrawLine(canvas, x - tick, y1 + tick, x + tick, y1 - tick, Brush("#1E293B"), 1.25);
            DrawLine(canvas, x - tick, y2 + tick, x + tick, y2 - tick, Brush("#1E293B"), 1.25);
            DrawText(canvas, x - (compact ? 22 : 28), (y1 + y2) * 0.5 - 6, label, compact ? 7.5 : 9.5, Brush("#0F172A"), true);
        }

        public static void DrawSectionCutLine(Canvas canvas, double x1, double y1, double x2, double y2, string label, bool compact = false)
        {
            DrawLine(canvas, x1, y1, x2, y2, Brush("#0284C7"), 1.1, new DoubleCollection { 6, 2, 1.5, 2 });
            double r = compact ? 5.5 : 7.5;
            DrawCircle(canvas, x1, y1, r, Brushes.White, Brush("#0284C7"), 1.1);
            DrawText(canvas, x1 - (compact ? 3 : 4), y1 - (compact ? 5.5 : 6.5), label, compact ? 7 : 9, Brush("#0369A1"), true);
            DrawCircle(canvas, x2, y2, r, Brushes.White, Brush("#0284C7"), 1.1);
            DrawText(canvas, x2 - (compact ? 3 : 4), y2 - (compact ? 5.5 : 6.5), label, compact ? 7 : 9, Brush("#0369A1"), true);
        }

        public static void DrawLevelDatumLine(Canvas canvas, double x1, double x2, double y, string levelName, double elevationMm)
        {
            DrawLine(canvas, x1, y, x2, y, Brush("#0369A1"), 0.7, new DoubleCollection { 6, 3 });
            DrawCircle(canvas, x2 + 6, y, 4.5, Brushes.White, Brush("#0369A1"), 0.9);
            string elev = (elevationMm >= 0 ? "+" : "") + (elevationMm / 1000.0).ToString("0.00");
            DrawText(canvas, x2 + 13, y - 7, levelName + " (" + elev + ")", 7.5, Brush("#0369A1"));
        }

        public static void DrawElementTag(Canvas canvas, double x, double y, string text, ElementTagPreviewShape shape, bool compact = false)
        {
            if (shape == ElementTagPreviewShape.None) return;
            double fs = compact ? 8 : 9.5;
            if (shape == ElementTagPreviewShape.Circle)
            {
                double r = compact ? 9 : 12;
                DrawCircle(canvas, x, y, r, Brushes.White, Brush("#0F172A"), 1.0);
                DrawText(canvas, x - r + 4, y - fs * 0.65, text, fs, Brush("#0F172A"), true);
            }
            else if (shape == ElementTagPreviewShape.Leader)
            {
                double lx = x + 16, ly = y - 14;
                canvas.Children.Add(new WpfPolyline
                {
                    Stroke = Brush("#0F172A"),
                    StrokeThickness = 0.9,
                    Points = new PointCollection { new Point(x, y), new Point(lx, ly), new Point(lx + 28, ly) }
                });
                DrawText(canvas, lx + 2, ly - fs - 2, text, fs, Brush("#0F172A"), true);
            }
            else if (shape == ElementTagPreviewShape.Plain)
            {
                DrawText(canvas, x - 12, y - fs * 0.65, text, fs + 0.5, Brush("#0F172A"), true);
            }
            else
            {
                double w = compact ? 28 : 38, h = compact ? 13 : 16;
                DrawRect(canvas, x - w / 2, y - h / 2, w, h, Brushes.White, Brush("#0F172A"), 1.0);
                DrawText(canvas, x - w / 2 + 5, y - h / 2 + 1, text, fs, Brush("#0F172A"), true);
            }
        }

        public static void DrawBreakLineH(Canvas canvas, double x1, double x2, double y,
            Brush stroke = null, double thickness = 1.0, double overhang = 4.0, double zigzagHalfW = 3.5, double zigzagAmp = 3.5,
            IList<double[]> normalizedFamilySegments = null)
        {
            double left = Math.Min(x1, x2) - overhang;
            double right = Math.Max(x1, x2) + overhang;
            Brush pen = stroke ?? Brush("#0F172A");
            if (normalizedFamilySegments != null && normalizedFamilySegments.Count > 0)
            {
                double span = Math.Max(4.0, right - left);
                double amp = zigzagAmp * 2.0;
                foreach (double[] seg in normalizedFamilySegments)
                {
                    if (seg == null || seg.Length < 4) continue;
                    DrawLine(canvas,
                        left + seg[0] * span, y - seg[1] * amp,
                        left + seg[2] * span, y - seg[3] * amp,
                        pen, thickness);
                }
                return;
            }
            double mid = (left + right) * 0.5;
            double zw = Math.Min(zigzagHalfW, Math.Max(2.0, (right - left) * 0.2));
            canvas.Children.Add(new WpfPolyline
            {
                Stroke = pen,
                StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Miter,
                Points = new PointCollection
                {
                    new Point(left, y),
                    new Point(mid - zw, y),
                    new Point(mid - zw * 0.35, y - zigzagAmp),
                    new Point(mid + zw * 0.35, y + zigzagAmp),
                    new Point(mid + zw, y),
                    new Point(right, y)
                }
            });
        }

        public static void DrawRebarTagLeader(Canvas canvas, double anchorX, double anchorY, double textX, double textY,
            string label, Brush brush, RebarTagPreviewKind kind)
        {
            if (kind == RebarTagPreviewKind.None) return;
            double dir = textX >= anchorX ? 1 : -1;
            canvas.Children.Add(new WpfPolyline
            {
                Stroke = brush,
                StrokeThickness = 0.9,
                Points = new PointCollection { new Point(anchorX, anchorY), new Point(textX, textY), new Point(textX + dir * 48, textY) }
            });
            DrawCircle(canvas, anchorX, anchorY, 1.8, brush, brush, 0.5);
            if (kind == RebarTagPreviewKind.Bubble)
            {
                DrawCircle(canvas, textX + dir * 8, textY - 6, 5.5, Brushes.White, brush, 0.9);
                DrawText(canvas, textX + dir * 8 - 2.5, textY - 11.5, "1", 7.5, brush, true);
                DrawText(canvas, textX + dir * 16, textY - 11.5, label, 8, brush, true);
            }
            else
            {
                DrawText(canvas, dir > 0 ? textX + 3 : textX - 46, textY - 11.5, label, 8, brush, true);
            }
        }
    }
}
