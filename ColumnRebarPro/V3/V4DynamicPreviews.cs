using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SDK_HD.KStruct.RevitPreview;

namespace ColumnRebarPro.V3
{
    // Preview-only WPF drawings. No Revit transaction is created here.
    // The verified whole-route elevation remains V3VerifiedPathSnapshot-based.
    public partial class ColumnRebarV3Window
    {
        private static readonly Brush PreviewSteel = Brushes.Firebrick;
        private static readonly Brush PreviewConcrete = new SolidColorBrush(Color.FromRgb(231, 237, 244));
        private static readonly Brush PreviewNavy = new SolidColorBrush(Color.FromRgb(22, 44, 70));
        private static readonly Brush PreviewBlue = Brushes.SteelBlue;
        private static readonly Brush PreviewWarning = Brushes.DarkOrange;

        private static void PLine(Canvas canvas, double x, double y, double xx, double yy, Brush brush, double stroke = 2)
        {
            canvas.Children.Add(new Line { X1 = x, Y1 = y, X2 = xx, Y2 = yy,
                Stroke = brush, StrokeThickness = stroke });
        }

        private static void PBox(Canvas canvas, double x, double y, double w, double h, Brush fill, Brush stroke, double size = 1)
        {
            if (w <= 0 || h <= 0) return;
            var box = new Rectangle { Width = w, Height = h, Fill = fill,
                Stroke = stroke, StrokeThickness = size };
            Canvas.SetLeft(box, x); Canvas.SetTop(box, y);
            canvas.Children.Add(box);
        }

        private static void PText(Canvas canvas, string text, double x, double y, Brush color, double size = 10)
        {
            var label = new TextBlock { Text = text, Foreground = color, FontSize = size };
            Canvas.SetLeft(label, Math.Max(2, x)); Canvas.SetTop(label, Math.Max(0, y));
            canvas.Children.Add(label);
        }

        private static void PDot(Canvas canvas, double x, double y)
        {
            var dot = new Ellipse { Width = 6, Height = 6, Fill = PreviewSteel };
            Canvas.SetLeft(dot, x - 3); Canvas.SetTop(dot, y - 3);
            canvas.Children.Add(dot);
        }

        private void DrawV4DynamicPreviews()
        {
            if (_loading || ActiveConfig == null || ActiveRow == null) return;
            DrawSpliceDynamicPreview();
            DrawRoofDynamicPreview();
            DrawDrawingDynamicPreview();
        }

        private void DrawSpliceDynamicPreview()
        {
            var canvas = SpliceDetailCanvas;
            if (canvas == null) return;
            canvas.Children.Clear();
            var c = ActiveConfig;
            int i = SpliceLengthSelector == null ? 0 : Math.Max(0, SpliceLengthSelector.SelectedIndex);
            double factor = i == 1 ? 55 : i == 2 ? 60 : 50;
            double lap = Math.Max(600, factor * c.MainDiameter);
            bool enabled = c.StarterBars;
            PBox(canvas, 62, 7, 80, 112, PreviewConcrete, Brushes.SlateGray);
            double visible = Math.Max(25, Math.Min(83,
                lap / Math.Max(1, ActiveRow.Segment.TopMm - ActiveRow.Segment.BottomMm) * 110));
            double top = 61 - visible / 2, bottom = 61 + visible / 2;
            Brush steel = enabled ? PreviewSteel : Brushes.LightGray;
            PLine(canvas, 91, top, 91, 117, steel, 3);
            PLine(canvas, 112, 9, 112, bottom, steel, 3);
            PBox(canvas, 84, top, 35, visible, Brushes.Transparent,
                enabled ? PreviewWarning : Brushes.LightGray);
            PText(canvas, enabled ? "Lₛ " + Math.Round(lap) : "TẮT NỐI", 148, 47,
                enabled ? PreviewNavy : PreviewWarning);
            PText(canvas, "D" + c.MainDiameter.ToString("0.#"), 7, 8, PreviewSteel);
            PText(canvas, "MÔ PHỎNG", 6, 108, PreviewWarning, 9);
        }

        private void DrawRoofDynamicPreview()
        {
            var canvas = RoofDetailCanvas;
            if (canvas == null) return;
            canvas.Children.Clear();
            var seg = _segments[_segments.Count - 1];
            var c = _configs[seg.Id.Value];
            bool enabled = c.TerminalInwardHook90;
            double width = Math.Max(1, seg.WidthMm);
            double free = Math.Max(0, width - 2 * c.Cover - c.MainDiameter);
            double leg = Math.Max(0, c.TerminalHookLegMm);
            PBox(canvas, 38, 8, 76, 87, PreviewConcrete, Brushes.SlateGray);
            PLine(canvas, 53, 92, 53, 21, PreviewSteel, 3);
            PLine(canvas, 99, 92, 99, 21, PreviewSteel, 3);
            if (enabled)
            {
                double px = Math.Min(35, leg / width * 76);
                PLine(canvas, 53, 21, 53 + px, 21, PreviewSteel, 3);
                PLine(canvas, 99, 21, 99 - px, 21, PreviewSteel, 3);
            }
            PText(canvas, enabled ? "90°" : "THẲNG", 4, 5, PreviewNavy);
            PText(canvas, "Lm " + Math.Round(leg), 114, 28, PreviewBlue, 9);
            PText(canvas, enabled && leg > free ? "! COVER" : "SƠ BỘ", 107, 69,
                enabled && leg > free ? PreviewWarning : PreviewNavy, 9);
        }

        private void DrawDrawingDynamicPreview()
        {
            var canvas = DrawingPreviewCanvas;
            if (canvas == null) return;
            bool requested = _deployment != null && _deployment.IsDeploymentEnabled;
            var settings = _deployment == null ? null : _deployment.Capture();
            Func<string, string> value = key => settings == null ? "" :
                (settings.Entries.FirstOrDefault(entry => entry.Name == key)?.Value ?? "");
            Func<string, bool> flag = key => !string.Equals(value(key), "false", StringComparison.OrdinalIgnoreCase);

            string sheet = value("SheetNumber"), sheetName = value("SheetName");
            string crossScale = value("CrossScale"), longScale = value("LongScale");
            string selectedRebarTag = !string.IsNullOrWhiteSpace(value("CrossMainTag"))
                ? value("CrossMainTag") : value("LongMainTag");

            ProjectTagSnapshot projectTags = RevitProjectTagCatalog.ReadForCategory(
                _document, Autodesk.Revit.DB.BuiltInCategory.OST_StructuralColumnTags, selectedRebarTag);

            var previewInput = new ColumnDrawingPreviewInput
            {
                Segments = _segments.Select(seg => new ColumnPreviewSegmentInput
                {
                    LevelName = seg.LevelName,
                    BottomMm = seg.BottomMm,
                    TopMm = seg.TopMm,
                    WidthMm = seg.WidthMm,
                    DepthMm = seg.DepthMm,
                    IsActive = _activeId.HasValue && seg.Id.Value == _activeId.Value
                }).ToList(),
                ActiveWidthMm = ActiveRow.Segment.WidthMm,
                ActiveDepthMm = ActiveRow.Segment.DepthMm,
                Cx = ActiveConfig.Cx,
                Cy = ActiveConfig.Cy,
                MainDiameterMm = ActiveConfig.MainDiameter,
                TieDiameterMm = ActiveConfig.TieDiameter,
                EndSpacingMm = ActiveConfig.EndSpacing,
                MidSpacingMm = ActiveConfig.MidSpacing,
                CrossTies = ActiveConfig.CrossTies,
                ShowDimensions = flag("CrossDimensionEnabled") || flag("LongDimensionEnabled"),
                ShowTags = flag("CrossShowTag") || flag("LongShowTag"),
                SheetNumber = sheet,
                SheetName = sheetName,
                CrossScale = crossScale,
                LongScale = longScale,
                ProjectTags = projectTags
            };
            RevitColumnDrawingPreviewRenderer.Render(canvas, previewInput);

            if (DrawingPreviewStatus != null)
                DrawingPreviewStatus.Text = (requested ? "Đã chọn triển khai · " : "Chưa chọn triển khai · ") +
                    _segments.Count + " tầng · " + ActiveRow.Segment.LevelName +
                    " · MC 1:" + crossScale + " · MD 1:" + longScale +
                    " · Tag: " + RevitTagStyleDetector.DescribeRebarKind(projectTags.RebarTagKind) +
                    " (chỉ đọc từ project).";
        }
    }
}
