using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Shapes;
using KL.SlabRebar.UI.Themes;
using KL.SlabRebar.UI.ViewModels;

namespace KL.SlabRebar.UI.Views
{
    public partial class SlabRebarWindow : Window
    {
        public SlabRebarViewModel ViewModel { get; }
        public event Action PreviewRequested;
        public event Action CreateRequested;
        public event Action DetectPanelsRequested;
        public event Action ReviewRequested;

        private bool _isDark;

        public SlabRebarWindow(SlabRebarViewModel viewModel)
        {
            _isDark = SlabModernTheme.LoadIsDark();
            SlabModernTheme.Apply(this, _isDark);

            WpfHotReloadHelper.LoadComponentSafe(this, "views/slabrebarwindow.baml", InitializeComponent);
            SlabModernTheme.Apply(this, _isDark);

            ViewModel = viewModel ?? new SlabRebarViewModel();
            DataContext = ViewModel;

            BtnPreview = (Button)FindName("BtnPreview");
            BtnCreate = (Button)FindName("BtnCreate");
            BtnDetectPanels = (Button)FindName("BtnDetectPanels");
            BtnReview = (Button)FindName("BtnReview");
            BtnClose = (Button)FindName("BtnClose");
            ShapeCanvas = (Canvas)FindName("ShapeCanvas");
            SectionCanvas = (Canvas)FindName("SectionCanvas");
            PlanCanvas = (Canvas)FindName("PlanCanvas");
            var cbTheme = FindName("CbTheme") as ComboBox;

            SlabModernTheme.StylePrimaryButton(BtnCreate);
            SlabModernTheme.StylePrimaryButton(BtnDetectPanels);

            if (cbTheme != null)
            {
                cbTheme.SelectedIndex = _isDark ? 0 : 1;
                cbTheme.SelectionChanged += (_, __) =>
                {
                    _isDark = cbTheme.SelectedIndex == 0;
                    SlabModernTheme.ApplyPalette(Resources, _isDark);
                    SlabModernTheme.SaveIsDark(_isDark);
                    RedrawAll();
                };
            }

            BtnPreview.Click += (_, __) => PreviewRequested?.Invoke();
            BtnCreate.Click += (_, __) => CreateRequested?.Invoke();
            BtnDetectPanels.Click += (_, __) => DetectPanelsRequested?.Invoke();
            BtnReview.Click += (_, __) => ReviewRequested?.Invoke();
            BtnClose.Click += (_, __) => Close();

            ViewModel.PropertyChanged += (_, __) => RedrawAll();
            Loaded += (_, __) => RedrawAll();
            SizeChanged += (_, __) => RedrawAll();
        }

        public void RedrawAll()
        {
            DrawShapeDiagram();
            DrawSectionSimulation();
            DrawPlanSimulation();
        }

        private void DrawShapeDiagram()
        {
            ShapeCanvas.Children.Clear();
            double w = ShapeCanvas.ActualWidth > 40 ? ShapeCanvas.ActualWidth : 380;
            double h = ShapeCanvas.ActualHeight > 40 ? ShapeCanvas.ActualHeight : 100;

            var def = ShapeCatalog.Get(ViewModel.SelectedShape);
            bool isTop = def.DefaultPosition == BarPosition.Top;
            string topHex = _isDark ? "#F472B6" : "#DC2626";
            string botHex = _isDark ? "#38BDF8" : "#2563EB";
            string extHex = _isDark ? "#FBBF24" : "#B45309";
            string inkHex = _isDark ? "#E2E8F0" : "#1E293B";
            string headHex = _isDark ? "#F8FAFC" : "#16324F";

            var barColor = SlabModernTheme.BrushFromHex(isTop ? topHex : botHex);
            var extColor = SlabModernTheme.BrushFromHex(extHex);

            double x0 = 56, x1 = w - 56;
            double yBar = isTop ? 36 : h - 36;
            double legDir = isTop ? 1 : -1;
            double legPx = 32;

            // Main horizontal span
            AddLine(ShapeCanvas, x0, yBar, x1, yBar, barColor, 3.0);

            // L1 / L2 legs or M_01 180-deg folded-back hooks
            if (def.UsesHook)
            {
                double r = 7.0;
                double returnLen = 28.0;
                var leftArc = new Path
                {
                    Stroke = barColor,
                    StrokeThickness = 3.0,
                    Data = Geometry.Parse($"M {x0:F1},{yBar:F1} A {r:F1},{r:F1} 0 1 1 {x0:F1},{yBar - 2 * r:F1} L {x0 + returnLen:F1},{yBar - 2 * r:F1}")
                };
                var rightArc = new Path
                {
                    Stroke = barColor,
                    StrokeThickness = 3.0,
                    Data = Geometry.Parse($"M {x1:F1},{yBar:F1} A {r:F1},{r:F1} 0 1 0 {x1:F1},{yBar - 2 * r:F1} L {x1 - returnLen:F1},{yBar - 2 * r:F1}")
                };
                ShapeCanvas.Children.Add(leftArc);
                ShapeCanvas.Children.Add(rightArc);
                AddText(ShapeCanvas, "Móc 180°", x0 - 10, yBar - 30, inkHex, 9.5);
                AddText(ShapeCanvas, "Móc 180°", x1 - 36, yBar - 30, inkHex, 9.5);
            }
            else if (def.UsesL1L2)
            {
                if (ViewModel.L1Mm > 0)
                {
                    AddLine(ShapeCanvas, x0, yBar, x0, yBar + legDir * legPx, barColor, 3.0);
                    AddText(ShapeCanvas, $"L1={ViewModel.L1Mm:0}", x0 - 44, yBar + legDir * 12, inkHex, 10);
                }
                if (ViewModel.L2Mm > 0)
                {
                    AddLine(ShapeCanvas, x1, yBar, x1, yBar + legDir * legPx, barColor, 3.0);
                    AddText(ShapeCanvas, $"L2={ViewModel.L2Mm:0}", x1 + 6, yBar + legDir * 12, inkHex, 10);
                }
            }

            if (def.UsesEL1)
            {
                AddLine(ShapeCanvas, x0 - 26, yBar, x0, yBar, extColor, 2.5, dashed: true);
                AddText(ShapeCanvas, $"EL1={ViewModel.EL1Mm:0}", x0 - 40, yBar - 18, extHex, 9.5);
            }
            if (def.UsesEL2)
            {
                AddLine(ShapeCanvas, x1, yBar, x1 + 26, yBar, extColor, 2.5, dashed: true);
                AddText(ShapeCanvas, $"EL2={ViewModel.EL2Mm:0}", x1 - 4, yBar - 18, extHex, 9.5);
            }

            string projShape = string.IsNullOrWhiteSpace(ViewModel.SelectedProjectRebarShape)
                ? ""
                : $" [{ViewModel.SelectedProjectRebarShape}]";
            AddText(ShapeCanvas, $"{def.DisplayNameVi}{projShape} — Ø{ViewModel.DiameterMm:0}a{ViewModel.SpacingMm:0}", 12, 6, headHex, 10.5, bold: true);
            string posBadge = isTop ? "LỚP TRÊN (TOP)" : "LỚP DƯỚI (BOTTOM)";
            AddText(ShapeCanvas, posBadge, w - 120, h - 18, isTop ? topHex : botHex, 9.5, bold: true);
        }

        private void DrawSectionSimulation()
        {
            SectionCanvas.Children.Clear();
            double w = SectionCanvas.ActualWidth > 40 ? SectionCanvas.ActualWidth : 380;
            double h = SectionCanvas.ActualHeight > 40 ? SectionCanvas.ActualHeight : 100;

            double padX = 28, padY = 22;
            double slabW = w - padX * 2;
            double slabH = h - padY * 2 - 12;

            var concrete = new Rectangle
            {
                Width = slabW,
                Height = slabH,
                Fill = SlabModernTheme.BrushFromHex(_isDark ? "#1E293B" : "#E2E8F0"),
                Stroke = SlabModernTheme.BrushFromHex(_isDark ? "#CBD5E1" : "#475569"),
                StrokeThickness = 1.5
            };
            Canvas.SetLeft(concrete, padX);
            Canvas.SetTop(concrete, padY);
            SectionCanvas.Children.Add(concrete);

            bool isTop = ViewModel.SelectedPosition == BarPosition.Top;
            var mainBrush = SlabModernTheme.BrushFromHex(isTop ? (_isDark ? "#F472B6" : "#DC2626") : (_isDark ? "#38BDF8" : "#2563EB"));
            string yHex = _isDark ? "#34D399" : "#059669";
            var yBrush = SlabModernTheme.BrushFromHex(yHex);

            double coverPx = Math.Max(10, Math.Min(20, ViewModel.CoverBottomMm * 0.45));
            double yPrimary = isTop ? padY + coverPx : padY + slabH - coverPx;
            double ySecondary = isTop ? yPrimary + 9 : yPrimary - 9;

            if (ViewModel.DirectionOption == SlabDirectionOption.X || ViewModel.DirectionOption == SlabDirectionOption.BothXY)
                AddLine(SectionCanvas, padX + 10, yPrimary, padX + slabW - 10, yPrimary, mainBrush, 3.0);

            if (ViewModel.DirectionOption == SlabDirectionOption.Y || ViewModel.DirectionOption == SlabDirectionOption.BothXY)
            {
                double dotY = ViewModel.DirectionOption == SlabDirectionOption.BothXY ? ySecondary : yPrimary;
                int dots = 9;
                for (int i = 0; i < dots; i++)
                {
                    double cx = padX + 18 + i * (slabW - 36) / (dots - 1);
                    var ell = new Ellipse { Width = 7, Height = 7, Fill = yBrush };
                    Canvas.SetLeft(ell, cx - 3.5);
                    Canvas.SetTop(ell, dotY - 3.5);
                    SectionCanvas.Children.Add(ell);
                }
            }

            AddText(SectionCanvas, $"H≈{ViewModel.PreviewSlabThicknessMm:0} mm | Cover trên/dưới: {ViewModel.CoverTopMm:0}/{ViewModel.CoverBottomMm:0} mm",
                padX, 4, _isDark ? "#CBD5E1" : "#334155", 9.5);
            AddText(SectionCanvas, "X (line) • Y (chấm tròn)", padX, padY + slabH + 2, yHex, 9.5);
        }

        private void DrawPlanSimulation()
        {
            PlanCanvas.Children.Clear();
            double w = PlanCanvas.ActualWidth > 40 ? PlanCanvas.ActualWidth : 380;
            double h = PlanCanvas.ActualHeight > 40 ? PlanCanvas.ActualHeight : 140;

            double padX = 28, padY = 20;
            double rw = w - padX * 2;
            double rh = h - padY * 2 - 14;

            var rect = new Rectangle
            {
                Width = rw,
                Height = rh,
                Fill = SlabModernTheme.BrushFromHex(_isDark ? "#131C2E" : "#F8FAFC"),
                Stroke = SlabModernTheme.BrushFromHex(_isDark ? "#CBD5E1" : "#334155"),
                StrokeThickness = 1.5
            };
            Canvas.SetLeft(rect, padX);
            Canvas.SetTop(rect, padY);
            PlanCanvas.Children.Add(rect);

            bool drawX = ViewModel.DirectionOption == SlabDirectionOption.X || ViewModel.DirectionOption == SlabDirectionOption.BothXY;
            bool drawY = ViewModel.DirectionOption == SlabDirectionOption.Y || ViewModel.DirectionOption == SlabDirectionOption.BothXY;
            bool isTop = ViewModel.SelectedPosition == BarPosition.Top;

            var xBrush = SlabModernTheme.BrushFromHex(isTop ? (_isDark ? "#F472B6" : "#DC2626") : (_isDark ? "#38BDF8" : "#2563EB"));
            var yBrush = SlabModernTheme.BrushFromHex(_isDark ? "#34D399" : "#059669");

            if (drawX)
            {
                int count = 6;
                for (int i = 0; i < count; i++)
                {
                    double y = padY + 12 + i * (rh - 24) / (count - 1);
                    AddLine(PlanCanvas, padX + 8, y, padX + rw - 8, y, xBrush, 1.8);
                }
            }

            if (drawY)
            {
                int count = 9;
                for (int i = 0; i < count; i++)
                {
                    double x = padX + 12 + i * (rw - 24) / (count - 1);
                    AddLine(PlanCanvas, x, padY + 8, x, padY + rh - 8, yBrush, 1.8);
                }
            }

            string dirLabel = ViewModel.DirectionOption == SlabDirectionOption.BothXY
                ? "Phương X + Y (2 lớp không chồng)"
                : ViewModel.DirectionOption == SlabDirectionOption.Y ? "Chỉ phương Y" : "Chỉ phương X";
            AddText(PlanCanvas, $"{dirLabel} — a={ViewModel.SpacingMm:0} mm", padX, padY + rh + 4,
                _isDark ? "#F8FAFC" : "#16324F", 10, bold: true);
        }

        private static void AddLine(Canvas canvas, double x1, double y1, double x2, double y2, Brush stroke, double thickness, bool dashed = false)
        {
            var line = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = thickness };
            if (dashed) line.StrokeDashArray = new DoubleCollection { 4, 2 };
            canvas.Children.Add(line);
        }

        private static void AddText(Canvas canvas, string text, double x, double y, string colorHex, double size, bool bold = false)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = (Brush)new BrushConverter().ConvertFromString(colorHex)
            };
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            canvas.Children.Add(tb);
        }
    }
}
