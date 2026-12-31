using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using SDK_HD.KStruct.RevitPreview;
using Grid = System.Windows.Controls.Grid;
using Color = System.Windows.Media.Color;
using Rectangle = System.Windows.Shapes.Rectangle;
using Ellipse = System.Windows.Shapes.Ellipse;
using Line = System.Windows.Shapes.Line;
using WpfControl = System.Windows.Controls.Control;
using Point = System.Windows.Point;

namespace SDK_HD.KStruct.NativeRebar
{
    internal static class BeamRebarEditorWindow
    {
        private sealed class BarGeometry
        {
            public RebarBarType Type;
            public double StartMm;
            public double EndMm;
            public double Position = 1;
            public double LeftHookMm;
            public double RightHookMm;
            public double HookDownMm;
            public RebarHookType StartHook;
            public RebarHookType EndHook;
            public int StartPointIndex = -1;
            public int EndPointIndex = -1;
            public double LeftRatio = 0.25;
            public double RightRatio = 0.25;
            public BarGeometry Clone() => (BarGeometry)MemberwiseClone();
        }

        private sealed class BarRow
        {
            public string Key;
            public string Caption { get; set; }
            public int Count;
            public RebarBarType Type;
            public bool Optional;
            public double StartMm;
            public double EndMm = 4000;
            public double Position = 1;
            public double LeftHookMm;
            public double RightHookMm;
            public double HookDownMm;
            public int StartPointIndex = -1;
            public int EndPointIndex = -1;
            public double LeftRatio = 0.25;
            public double RightRatio = 0.25;
            public List<BarGeometry> Bars = new List<BarGeometry>();
            public int SelectedBarIndex;
            public bool HasMultipleIntervals;
            public bool QuickTypeChanged;
            public BarRow Clone()
            {
                var copy = (BarRow)MemberwiseClone();
                copy.Bars = Bars.Select(bar => bar.Clone()).ToList();
                return copy;
            }
            public void Restore(BarRow source)
            {
                Key = source.Key;
                Caption = source.Caption;
                Count = source.Count;
                Type = source.Type;
                Optional = source.Optional;
                StartMm = source.StartMm;
                EndMm = source.EndMm;
                Position = source.Position;
                LeftHookMm = source.LeftHookMm;
                RightHookMm = source.RightHookMm;
                HookDownMm = source.HookDownMm;
                StartPointIndex = source.StartPointIndex;
                EndPointIndex = source.EndPointIndex;
                LeftRatio = source.LeftRatio;
                RightRatio = source.RightRatio;
                SelectedBarIndex = source.SelectedBarIndex;
                HasMultipleIntervals = source.HasMultipleIntervals;
                QuickTypeChanged = source.QuickTypeChanged;
                Bars = source.Bars.Select(bar => bar.Clone()).ToList();
            }
        }
        private sealed class SectionMarker
        {
            public double Station;
            public string Label;
        }

        private sealed class RenderedBarInfo
        {
            public BarRow Row;
            public int BarIndex;
            public double StartX;
            public double EndX;
            public double Y;
            public double Left;
            public double Scale;
            public double BeamLengthMm;
            public bool HasStartHandle;
            public bool HasEndHandle;
        }

        private sealed class QuickEditorSnapshot
        {
            public List<BarRow> Rows;
            public string[] Inputs;
            public bool Zoned;
            public bool Preset;
            public List<string> Deleted;
            public string Signature;
            public void ComputeSignature()
            {
                Signature = string.Join("|", Inputs) + "/" + Zoned + "/" + Preset + "/" +
                    string.Join(",", Deleted.OrderBy(x => x)) + "/" +
                    string.Join(";", Rows.Select(row => string.Join(",", new object[] {
                        row.Key, row.Count, row.Type?.Id, row.StartMm, row.EndMm, row.Position,
                        row.LeftHookMm, row.RightHookMm, row.HookDownMm, row.HasMultipleIntervals,
                        row.QuickTypeChanged, row.StartPointIndex, row.EndPointIndex, row.LeftRatio, row.RightRatio
                    }) + ":" + string.Join(";", row.Bars.Select(bar => string.Join(",", new object[] {
                        bar.Type?.Id, bar.StartMm, bar.EndMm, bar.Position, bar.LeftHookMm,
                        bar.RightHookMm, bar.HookDownMm, bar.StartHook?.Id, bar.EndHook?.Id,
                        bar.StartPointIndex, bar.EndPointIndex, bar.LeftRatio, bar.RightRatio
                    })))));
            }
        }

        // Shared KStruct visual identity: Navy / Earth / Ivory.
        private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(23, 48, 71));
        private static readonly Brush Earth = new SolidColorBrush(Color.FromRgb(176, 111, 76));
        private static readonly Brush Teal = new SolidColorBrush(Color.FromRgb(151, 91, 61));
        private static readonly Brush MutedBlue = new SolidColorBrush(Color.FromRgb(135, 159, 175));
        private static readonly Brush Page = new SolidColorBrush(Color.FromRgb(248, 244, 235));
        private static readonly Brush Ivory = new SolidColorBrush(Color.FromRgb(255, 251, 246));
        private static readonly Brush PaleNavy = new SolidColorBrush(Color.FromRgb(234, 241, 244));
        private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromRgb(207, 214, 211));

        internal static ReinforceStraightBeamsCommand.Options Show(IntPtr owner, IList<RebarBarType> types,
            IList<RebarHookType> hookTypes, ReinforceStraightBeamsCommand.Options defaults,
            bool settingsOnly, string titleOverride)
        {
            bool isDark = BeamUiTheme.LoadIsDark();
            var window = new Window
            {
                Title = titleOverride ?? "Thép dầm",
                Width = Math.Max(900, SystemParameters.WorkArea.Width * 0.65),
                Height = Math.Max(500, SystemParameters.WorkArea.Height * 0.65),
                MinWidth = 900,
                MinHeight = 500,
                ResizeMode = ResizeMode.CanResizeWithGrip,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.SingleBorderWindow,
                ShowInTaskbar = false
            };
            BeamUiTheme.ApplyPalette(window.Resources, isDark);
            BeamUiTheme.RegisterStyles(window.Resources);
            window.SetResourceReference(Window.BackgroundProperty, "ThemeWindow");
            window.SetResourceReference(Window.ForegroundProperty, "ThemeText");

            List<BarRow> rows = BuildRows(types, defaults);
            var nav = new ListBox
            {
                Width = 208,
                Margin = new Thickness(8, 0, 8, 0),
                ItemsSource = new[] { "Hình học", "Thép chủ (trên)", "Thép chủ (dưới)", "Gia cường (trên)", "Gia cường (dưới)", "Thép đai", "Thép chống phình", "Cắt thép · TCVN 5574:2018" },
                SelectedIndex = 1
            };
            var navItemStyle = new Style(typeof(ListBoxItem));
            navItemStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(12, 12, 8, 12)));
            navItemStyle.Setters.Add(new Setter(WpfControl.MarginProperty, new Thickness(3, 2, 3, 2)));
            navItemStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            navItemStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, Brushes.Transparent));
            navItemStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeText")));
            var navSelected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            navSelected.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeBlueSurface")));
            navSelected.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeBlueHeading")));
            navSelected.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeAccent")));
            navItemStyle.Triggers.Add(navSelected);
            nav.ItemContainerStyle = navItemStyle;
            var pageTitle = new TextBlock { Text = "Thép chủ (trên)", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 8) };
            pageTitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            var editorHost = new ContentControl();
            // Keep one visual tree per tab. Rebuilding the selected page on every click
            // used to re-parent shared WPF controls (notably the hook ComboBoxes), which
            // throws "already the logical child of another element" during fast tab changes.
            var editorPages = new Dictionary<string, FrameworkElement>(StringComparer.Ordinal);
            var editorPageRows = new Dictionary<string, BarRow>(StringComparer.Ordinal);
            var editorPageSyncers = new Dictionary<string, Action<BarRow>>(StringComparer.Ordinal);
            var sectionCanvas = new Canvas { Height = 244 };
            sectionCanvas.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeCanvasBg");
            var beamCanvas = new Canvas { MinHeight = 244, ClipToBounds = false, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            beamCanvas.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeCanvasBg");
            var beamViewport = new Grid { ClipToBounds = true, Cursor = Cursors.Hand };
            beamViewport.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeCanvasBg");
            beamViewport.Children.Add(beamCanvas);
            double beamLengthMm = defaults?.PreviewBeamLengthMm > 0 ? defaults.PreviewBeamLengthMm : 4000.0;
            double beamWidthMm = defaults?.PreviewBeamWidthMm > 0 ? defaults.PreviewBeamWidthMm : 200.0;
            double beamHeightMm = defaults?.PreviewBeamHeightMm > 0 ? defaults.PreviewBeamHeightMm : 400.0;
            NormalizeRanges(rows, beamLengthMm);
            double beamZoom = 1.0, beamOffsetX = 0.0, beamOffsetY = 0.0;
            bool panning = false, draggingStart = false, draggingEnd = false, tiesVisible = true;
            BarRow dragBarRow = null;
            int dragBarIndex = -1;
            double dragLeft = 68, dragScale = 1.0;
            Point panStart = new Point();
            double panStartX = 0, panStartY = 0;
            void ApplyBeamTransform()
            {
                beamCanvas.RenderTransform = new MatrixTransform(new Matrix(beamZoom, 0, 0, beamZoom, beamOffsetX, beamOffsetY));
            }
            void ZoomAt(Point anchor, double factor)
            {
                double next = Math.Max(0.45, Math.Min(8.0, beamZoom * factor));
                double ratio = next / beamZoom;
                beamOffsetX = anchor.X - (anchor.X - beamOffsetX) * ratio;
                beamOffsetY = anchor.Y - (anchor.Y - beamOffsetY) * ratio;
                beamZoom = next;
                ApplyBeamTransform();
            }
            beamViewport.PreviewMouseWheel += (s, e) =>
            {
                ZoomAt(e.GetPosition(beamViewport), e.Delta > 0 ? 1.15 : 1.0 / 1.15);
                e.Handled = true;
            };
            BarRow activeRowRef = null;
            Action<BarRow, int> selectBarFromCanvas = null;
            Action deleteSelectedBarAction = () => { };
            Action updateDeleteBarStateAction = () => { };
            beamViewport.MouseLeftButtonDown += (s, e) =>
            {
                Point canvasPoint = e.GetPosition(beamCanvas);
                // 1) Check endpoint handles of the currently selected bar first so users can drag to extend/shorten.
                RenderedBarInfo hitHandle = null;
                bool hitStart = false;
                double bestHandleDist = 11;
                foreach (UIElement child in beamCanvas.Children)
                {
                    if (!(child is Polyline poly) || !(poly.Tag is RenderedBarInfo info)) continue;
                    if (info.Row != activeRowRef || info.BarIndex != info.Row.SelectedBarIndex) continue;
                    if (info.HasStartHandle)
                    {
                        double d = Math.Sqrt(Math.Pow(canvasPoint.X - info.StartX, 2) + Math.Pow(canvasPoint.Y - info.Y, 2));
                        if (d <= bestHandleDist) { bestHandleDist = d; hitHandle = info; hitStart = true; }
                    }
                    if (info.HasEndHandle)
                    {
                        double d = Math.Sqrt(Math.Pow(canvasPoint.X - info.EndX, 2) + Math.Pow(canvasPoint.Y - info.Y, 2));
                        if (d <= bestHandleDist) { bestHandleDist = d; hitHandle = info; hitStart = false; }
                    }
                }
                if (hitHandle != null && hitHandle.Scale > 1e-9 && hitHandle.BarIndex >= 0 && hitHandle.BarIndex < hitHandle.Row.Bars.Count)
                {
                    draggingStart = hitStart;
                    draggingEnd = !hitStart;
                    dragBarRow = hitHandle.Row;
                    dragBarIndex = hitHandle.BarIndex;
                    dragLeft = hitHandle.Left;
                    dragScale = hitHandle.Scale;
                    beamViewport.Cursor = Cursors.SizeWE;
                    beamViewport.CaptureMouse();
                    e.Handled = true;
                    return;
                }
                // 2) Otherwise try selecting an individual bar under the cursor.
                RenderedBarInfo bestBar = null;
                double bestDist = 9;
                foreach (UIElement child in beamCanvas.Children)
                {
                    if (!(child is Polyline poly) || !(poly.Tag is RenderedBarInfo info)) continue;
                    if (canvasPoint.X < info.StartX - 6 || canvasPoint.X > info.EndX + 6) continue;
                    double dy = Math.Abs(canvasPoint.Y - info.Y);
                    if (dy <= bestDist)
                    {
                        bestDist = dy;
                        bestBar = info;
                    }
                }
                if (bestBar != null)
                {
                    selectBarFromCanvas?.Invoke(bestBar.Row, bestBar.BarIndex);
                    e.Handled = true;
                    return;
                }
                // 3) Empty area: pan the review viewport.
                panning = true; panStart = e.GetPosition(beamViewport); panStartX = beamOffsetX; panStartY = beamOffsetY;
                beamViewport.Cursor = Cursors.SizeAll; beamViewport.CaptureMouse(); e.Handled = true;
            };
            beamViewport.MouseMove += (s, e) =>
            {
                if ((draggingStart || draggingEnd) && dragBarRow != null && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
                {
                    if (dragBarIndex >= 0 && dragBarIndex < dragBarRow.Bars.Count && dragScale > 1e-9)
                    {
                        Point canvasPoint = e.GetPosition(beamCanvas);
                        double mm = Math.Max(0, Math.Min(beamLengthMm, (canvasPoint.X - dragLeft) / dragScale));
                        BarGeometry bar = dragBarRow.Bars[dragBarIndex];
                        if (draggingStart) bar.StartMm = Math.Min(mm, bar.EndMm - 25);
                        else bar.EndMm = Math.Max(mm, bar.StartMm + 25);
                        bar.StartMm = Math.Max(0, bar.StartMm);
                        bar.EndMm = Math.Min(beamLengthMm, bar.EndMm);
                        dragBarRow.SelectedBarIndex = dragBarIndex;
                        SyncRowSummary(dragBarRow, bar);
                        selectBarFromCanvas?.Invoke(dragBarRow, dragBarIndex);
                    }
                    e.Handled = true;
                    return;
                }
                if (!panning || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
                Point current = e.GetPosition(beamViewport);
                beamOffsetX = panStartX + current.X - panStart.X; beamOffsetY = panStartY + current.Y - panStart.Y;
                ApplyBeamTransform();
            };
            beamViewport.MouseLeftButtonUp += (s, e) =>
            {
                draggingStart = draggingEnd = panning = false;
                dragBarRow = null; dragBarIndex = -1;
                beamViewport.Cursor = Cursors.Hand;
                if (beamViewport.IsMouseCaptured) beamViewport.ReleaseMouseCapture();
            };
            beamViewport.LostMouseCapture += (s, e) =>
            {
                draggingStart = draggingEnd = panning = false;
                dragBarRow = null; dragBarIndex = -1;
                beamViewport.Cursor = Cursors.Hand;
            };
            var status = new TextBlock { Text = beamWidthMm.ToString("0") + "×" + beamHeightMm.ToString("0") + " mm   ·   L=" + beamLengthMm.ToString("0") + " mm", Margin = new Thickness(10, 10, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(67, 91, 130)) };
            var spanCombo = new ComboBox { Width = 90, ItemsSource = new[] { "0" }, SelectedIndex = 0, Margin = new Thickness(8, 0, 8, 0) };
            var showImage = new CheckBox { Content = "Toggle hình ảnh", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            var zoneRadio = new RadioButton { Content = "Chia vùng", GroupName = "TieMode", IsChecked = defaults == null || defaults.UseZonedTies, Margin = new Thickness(6, 0, 0, 0) };
            var uniformRadio = new RadioButton { Content = "Phân bố đều", GroupName = "TieMode", IsChecked = defaults != null && !defaults.UseZonedTies, Margin = new Thickness(6, 0, 0, 0) };
            var coverBox = Input(defaults?.CoverMm > 0 ? defaults.CoverMm : 30, 74);
            var layerGapBox = Input(defaults?.LongitudinalLayerSpacingMm > 0 ? defaults.LongitudinalLayerSpacingMm : 30, 74);
            var tieSpacingBox = Input(defaults?.TieSpacingMm ?? 150, 74);
            var stirrupOffsetBox = Input(defaults?.StirrupSupportOffsetMm > 0 ? defaults.StirrupSupportOffsetMm : 50, 74);
            var sideMinimumHeightBox = Input(defaults?.SideBarMinimumHeightMm > 0 ? defaults.SideBarMinimumHeightMm : 700, 74);
            var sideSpacingBox = Input(defaults?.SideBarSpacingMm > 0 ? defaults.SideBarSpacingMm : 400, 74);
            var sideAnchorageBox = Input(defaults?.SideBarAnchorageMm > 0 ? defaults.SideBarAnchorageMm : 100, 74);
            var tcvnCutoffCheck = new CheckBox { Content = "Tự kéo dài thanh qua điểm cắt theo chiều dài neo TCVN", IsChecked = defaults == null || defaults.TcvnCutoffEnabled, Margin = new Thickness(4) };
            var tcvnRbtBox = Input(defaults?.TcvnConcreteRbtMpa > 0 ? defaults.TcvnConcreteRbtMpa : 1.05, 90);
            var tcvnRsBox = Input(defaults?.TcvnSteelRsMpa > 0 ? defaults.TcvnSteelRsMpa : 350.0, 90);
            var tcvnEta1Box = Input(defaults?.TcvnBondEta1 > 0 ? defaults.TcvnBondEta1 : 2.5, 90);
            var tcvnAreaRatioBox = Input(defaults?.TcvnAreaRatio > 0 ? defaults.TcvnAreaRatio : 1.0, 90);
            var tcvnAlphaBox = Input(defaults?.TcvnAlpha > 0 ? defaults.TcvnAlpha : 1.0, 90);
            var zoneLengthBox = Input(defaults?.TieEndZoneLengthMm > 0 ? defaults.TieEndZoneLengthMm : 1000, 74);
            var endSpacingBox = Input(defaults?.TieEndSpacingMm > 0 ? defaults.TieEndSpacingMm : 100, 74);
            var middleSpacingBox = Input(defaults?.TieMiddleSpacingMm > 0 ? defaults.TieMiddleSpacingMm : 200, 74);
            zoneLengthBox.IsEnabled = endSpacingBox.IsEnabled = middleSpacingBox.IsEnabled = defaults == null || defaults.UseZonedTies;
            var hookChoices = new[] { new HookChoice(null) }.Concat((hookTypes ?? new List<RebarHookType>()).Select(h => new HookChoice(h))).ToList();
            var topStartHook = HookCombo(hookChoices, defaults?.TopStartHook);
            var topEndHook = HookCombo(hookChoices, defaults?.TopEndHook);
            var bottomStartHook = HookCombo(hookChoices, defaults?.BottomStartHook);
            var bottomEndHook = HookCombo(hookChoices, defaults?.BottomEndHook);

            int sectionIndex = 0;
            Action refreshDrawing = () => { };
            var sectionTitle = new TextBlock { Text = beamWidthMm.ToString("0") + " × " + beamHeightMm.ToString("0") + " mm", HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.SlateGray, Margin = new Thickness(0, 4, 0, 4) };
            var sectionTabs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) };
            var sectionTabButtons = new List<Button>();
            for (int i = 0; i < 3; i++)
            {
                int tabIndex = i;
                var tab = Button((i + 1) + "-" + (i + 1), 48);
                tab.Click += (s, e) => { sectionIndex = tabIndex; UpdateSectionTabs(sectionTabButtons, sectionIndex); sectionTitle.Text = beamWidthMm.ToString("0") + " × " + beamHeightMm.ToString("0") + " mm   ·   Mặt cắt " + (sectionIndex + 1) + "-" + (sectionIndex + 1); refreshDrawing(); };
                sectionTabButtons.Add(tab); sectionTabs.Children.Add(tab);
            }
            UpdateSectionTabs(sectionTabButtons, sectionIndex);
            var sectionDock = new DockPanel { LastChildFill = true };
            var sectionHeader = new StackPanel { Children =
                {
                    new TextBlock { Text = "Mặt cắt", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,7) },
                    sectionTabs, sectionTitle
                }
            };
            var sectionLegend = new TextBlock { Text = "● Thép trên   ● Thép dưới   ─ Đai chính\n○ Thép tăng cường\nChọn vị trí mặt cắt bằng các thẻ phía trên.", Foreground = new SolidColorBrush(Color.FromRgb(72, 108, 169)), Margin = new Thickness(2,8,0,0), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(sectionHeader, Dock.Top); DockPanel.SetDock(sectionLegend, Dock.Bottom);
            sectionDock.Children.Add(sectionHeader); sectionDock.Children.Add(sectionLegend); sectionDock.Children.Add(sectionCanvas);
            Border sideCard = Card(sectionDock, new Thickness(10));

            var mainGrid = new Grid();
            // Reserve the full navigation rail width: the ListBox is 208 DIP plus 16 DIP margins.
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // Match the approved right-side Properties / section panel width.
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(366) });
            Grid.SetColumn(nav, 0); mainGrid.Children.Add(nav);
            var center = new Grid();
            center.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            center.RowDefinitions.Add(new RowDefinition { Height = new GridLength(330) });
            center.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(pageTitle, 0); center.Children.Add(pageTitle);
            Grid.SetRow(editorHost, 1); center.Children.Add(editorHost);
            var drawing = new Border { Background = Brushes.White, BorderBrush = BorderBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 8, 8, 0) };
            var drawingGrid = new Grid();
            drawingGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            drawingGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            drawingGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            var drawingHeader = new DockPanel { Margin = new Thickness(10, 6, 10, 5) };
            DockPanel.SetDock(status, Dock.Left); drawingHeader.Children.Add(status);
            var diagramTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var deleteBarButton = Button("Xóa thanh", 76);
            deleteBarButton.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            deleteBarButton.ToolTip = "Xóa thanh thép đang chọn trên sơ đồ review (phím Delete)";
            deleteBarButton.IsEnabled = false;
            var fitBeamButton = Button("Toàn dầm", 68);
            var fitSpanButton = Button("Vùng thép", 72);
            var tiesButton = Button("Đai", 46);
            var zoomOutButton = Button("−", 36);
            var zoomInButton = Button("+", 36);
            var fitHeightButton = Button("↕", 36);
            foreach (Button tool in new[] { deleteBarButton, fitBeamButton, fitSpanButton, tiesButton, zoomOutButton, zoomInButton, fitHeightButton }) diagramTools.Children.Add(tool);
            DockPanel.SetDock(diagramTools, Dock.Right); drawingHeader.Children.Add(diagramTools);
            drawingGrid.Children.Add(drawingHeader);
            Grid.SetRow(beamViewport, 1); drawingGrid.Children.Add(beamViewport);
            var timeline = new Slider { Minimum = 0, Maximum = 100, Value = 50, Margin = new Thickness(16, 2, 16, 4), VerticalAlignment = VerticalAlignment.Center, IsSnapToTickEnabled = false };
            Grid.SetRow(timeline, 2); drawingGrid.Children.Add(timeline);
            drawing.Child = drawingGrid;
            Grid.SetRow(drawing, 2); center.Children.Add(drawing);
            Grid.SetColumn(center, 1); mainGrid.Children.Add(center);
            Grid.SetColumn(sideCard, 2); mainGrid.Children.Add(sideCard);

            var footer = new DockPanel { Margin = new Thickness(8, 6, 8, 6), LastChildFill = false };
            var brand = new TextBlock { Text = "KSTRUCT / Beam Rebar", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(brand, Dock.Left); footer.Children.Add(brand);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            actions.Children.Add(new TextBlock { Text = "Nhịp dầm:", VerticalAlignment = VerticalAlignment.Center });
            actions.Children.Add(spanCombo);
            actions.Children.Add(new TextBlock { Text = "Đơn vị: mm", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,8,0) });
            actions.Children.Add(showImage);
            var validateButton = Button("Kiểm tra", 92);
            validateButton.ToolTip = "Kiểm tra dữ liệu nhập cơ bản trước khi tạo Rebar; không thay đổi model.";
            var cancel = Button(settingsOnly ? "Quay lại" : "Quay lại", 86);
            var close = Button("Đóng", 70);
            var ok = Button(settingsOnly ? "Lưu cài đặt" : "Tạo cốt thép", 128);
            ok.Background = Blue; ok.Foreground = Brushes.White; ok.FontWeight = FontWeights.SemiBold;
            actions.Children.Add(validateButton); actions.Children.Add(cancel); actions.Children.Add(close); actions.Children.Add(ok);
            DockPanel.SetDock(actions, Dock.Right); footer.Children.Add(actions);

            var root = new DockPanel { Margin = new Thickness(0) };
            var heading = new StackPanel { Margin = new Thickness(18, 8, 18, 10) };
            heading.Children.Add(new TextBlock { Text = "Cấu hình chi tiết cốt thép dầm", FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(37, 61, 102)) });
            heading.Children.Add(new TextBlock { Text = "Chỉnh thép theo nhịp, xem mặt cắt và sơ đồ dọc trước khi tạo cốt thép.", Foreground = new SolidColorBrush(Color.FromRgb(89, 116, 164)), Margin = new Thickness(0, 2, 0, 0) });
            DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            root.Children.Add(mainGrid);
            window.Content = root;
            new WindowInteropHelper(window).Owner = owner;

            BarRow activeRow = rows.First(r => r.Key == "top");
            activeRowRef = activeRow;
            string TabNameForRow(BarRow row)
            {
                if (row == null) return "Thép chủ (trên)";
                if (row.Key == "top") return "Thép chủ (trên)";
                if (row.Key == "bottom") return "Thép chủ (dưới)";
                if (row.Key == "top1" || row.Key == "top2") return "Gia cường (trên)";
                if (row.Key == "bottom1" || row.Key == "bottom2") return "Gia cường (dưới)";
                return "Thép chủ (trên)";
            }
            bool CanDeleteSingleBar(BarRow row)
            {
                if (row == null || row.Key == "tie" || row.Key == "side") return false;
                if (row.Count <= 0 || row.Bars.Count == 0) return false;
                if (row.Optional) return true;
                return row.Bars.Count > 1;
            }
            updateDeleteBarStateAction = () =>
            {
                deleteBarButton.IsEnabled = CanDeleteSingleBar(activeRow);
                if (deleteBarButton.IsEnabled && activeRow.Bars.Count > 0)
                {
                    int idx = Math.Max(0, Math.Min(activeRow.Bars.Count - 1, activeRow.SelectedBarIndex));
                    deleteBarButton.ToolTip = "Xóa " + activeRow.Caption + " · Thanh " + (idx + 1) + "/" + activeRow.Bars.Count + " (Delete)";
                }
                else
                {
                    deleteBarButton.ToolTip = activeRow != null && !activeRow.Optional && activeRow.Bars.Count <= 1
                        ? "Không thể xóa thanh chủ cuối cùng"
                        : "Chọn một thanh thép trên sơ đồ để xóa";
                }
            };
            deleteSelectedBarAction = () =>
            {
                if (activeRow == null || activeRow.Key == "tie" || activeRow.Key == "side") return;
                if (!CanDeleteSingleBar(activeRow))
                {
                    status.Text = "Không thể xóa thanh chủ cuối cùng của nhóm " + activeRow.Caption + ".";
                    status.Foreground = Brushes.Firebrick;
                    return;
                }
                int idx = Math.Max(0, Math.Min(activeRow.Bars.Count - 1, activeRow.SelectedBarIndex));
                activeRow.Bars.RemoveAt(idx);
                if (activeRow.HasMultipleIntervals)
                {
                    if (activeRow.Bars.Count == 0)
                    {
                        activeRow.Count = 0;
                        activeRow.SelectedBarIndex = 0;
                    }
                    else
                    {
                        activeRow.SelectedBarIndex = Math.Max(0, Math.Min(activeRow.Bars.Count - 1, idx));
                        SyncRowSummary(activeRow, activeRow.Bars[activeRow.SelectedBarIndex]);
                    }
                }
                else
                {
                    activeRow.Count = activeRow.Bars.Count;
                    if (activeRow.Bars.Count > 0)
                    {
                        activeRow.SelectedBarIndex = Math.Max(0, Math.Min(activeRow.Bars.Count - 1, idx));
                        SyncRowSummary(activeRow, activeRow.Bars[activeRow.SelectedBarIndex]);
                    }
                    else
                    {
                        activeRow.SelectedBarIndex = 0;
                    }
                }
                string tab = TabNameForRow(activeRow);
                if (editorPageSyncers.TryGetValue(tab, out Action<BarRow> syncPage))
                    syncPage(activeRow);
                updateDeleteBarStateAction();
                refreshDrawing();
                status.Text = activeRow.Count > 0
                    ? "Đã xóa thanh " + (idx + 1) + " · " + activeRow.Caption + " còn " + activeRow.Bars.Count + " thanh."
                    : "Đã xóa thanh cuối cùng · nhóm " + activeRow.Caption + " đã trống.";
                status.Foreground = Brushes.DarkSlateGray;
            };
            deleteBarButton.Click += (s, e) => deleteSelectedBarAction();
            window.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Delete) return;
                if (System.Windows.Input.Keyboard.FocusedElement is TextBox) return;
                if (CanDeleteSingleBar(activeRow))
                {
                    deleteSelectedBarAction();
                    e.Handled = true;
                }
            };
            Action drawPreview = () =>
            {
                try
                {
                    DrawSection(sectionCanvas, rows, types, activeRow, sectionIndex, beamLengthMm,
                        beamWidthMm, beamHeightMm, Number(coverBox.Text, 30), Number(layerGapBox.Text, 30));
                    // Clear any prior error once a valid section has been rendered.
                    sectionTitle.Text = beamWidthMm.ToString("0") + " × " + beamHeightMm.ToString("0") +
                        " mm   ·   Mặt cắt " + (sectionIndex + 1) + "-" + (sectionIndex + 1);
                    sectionTitle.Foreground = Brushes.SlateGray;
                }
                catch (Exception previewError)
                {
                    // Never leave a partially rendered section looking like a valid preview.
                    sectionCanvas.Children.Clear();
                    sectionTitle.Text = "Mặt cắt chưa cập nhật: " + previewError.Message;
                    sectionTitle.Foreground = Brushes.Firebrick;
                }
            };
            IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> previewSupports = defaults?.PreviewSupports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>();
            Action drawBeam = () =>
            {
                // TextChanged can fire while the user is entering partial or invalid values.
                // Never let a preview exception terminate the WPF dialog.
                try
                {
                var oldRanges = rows.Select(r => Tuple.Create(r, r.StartMm, r.EndMm)).ToList();
                // Include anchorage calculation inside the guarded region: it can throw
                // after changing some rows, before DrawBeam is reached.
                try
                {
                // Preview must not calculate anchorage from NaN/Infinity or incomplete inputs.
                // The final creation preflight reports these as validation errors.
                double previewRbt = Number(tcvnRbtBox.Text, 0);
                double previewRs = Number(tcvnRsBox.Text, 0);
                double previewEta1 = Number(tcvnEta1Box.Text, 0);
                double previewAreaRatio = Number(tcvnAreaRatioBox.Text, 0);
                double previewAlpha = Number(tcvnAlphaBox.Text, 0);
                double[] previewFactors = { previewRbt, previewRs, previewEta1, previewAreaRatio, previewAlpha };
                if (tcvnCutoffCheck.IsChecked == true &&
                    previewFactors.All(v => !double.IsNaN(v) && !double.IsInfinity(v) && v > 0))
                {
                    foreach (BarRow row in rows.Where(r => r.Key != "tie" && r.Key != "side" && r.Count > 0 && r.Type != null))
                    {
                        double anchor = ReinforceStraightBeamsCommand.CalculateTcvnRequiredAnchorageMm(
                            row.Type, previewRbt, previewRs, previewEta1, previewAreaRatio, previewAlpha);
                        if (double.IsNaN(anchor) || double.IsInfinity(anchor) || anchor < 0)
                            continue; // Do not contaminate preview geometry with invalid computed values.
                        if (row.StartMm > 0) row.StartMm = Math.Max(0, row.StartMm - anchor);
                        if (row.EndMm < beamLengthMm) row.EndMm = Math.Min(beamLengthMm, row.EndMm + anchor);
                    }
                }
                    DrawBeam(beamCanvas, rows, types, previewSupports, showImage.IsChecked == true, tiesVisible, activeRow, sectionIndex, beamLengthMm,
                        zoneRadio.IsChecked == true, Number(tieSpacingBox.Text, 150), Number(endSpacingBox.Text, 100),
                        Number(middleSpacingBox.Text, 200), Number(zoneLengthBox.Text, 1000), -1, -1, beamWidthMm, beamHeightMm,
                        Number(stirrupOffsetBox.Text, 50), Number(coverBox.Text, 30), defaults?.PreviewBeamSections);
                }
                finally
                {
                    // Preview-only anchorage extensions cannot change saved bar ranges.
                    foreach (var range in oldRanges)
                    {
                        range.Item1.StartMm = range.Item2;
                        range.Item1.EndMm = range.Item3;
                    }
                }
                int columns = previewSupports.Count(s => s.Kind == "Cột giao"), framing = previewSupports.Count(s => s.Kind == "Dầm giao" || s.Kind == "Dầm phụ giao");
                int mainGirders = previewSupports.Count(s => s.Kind == "Dầm chính gối");
                int footings = previewSupports.Count(s => s.Kind == "Móng giao");
                string junctionSummary = $"Giao: {columns} cột, {footings} móng, {mainGirders} dầm chính, {framing} dầm phụ";
                status.Text = beamWidthMm.ToString("0") + "×" + beamHeightMm.ToString("0") + " mm   ·   L=" + beamLengthMm.ToString("0") + " mm   ·   " + junctionSummary;
                }
                catch (Exception previewError)
                {
                    // Creation has its own validation and transactions; preview is read-only.
                    // Keep editor usable and display the error rather than throwing from WPF events.
                    status.Text = "Preview chưa cập nhật: " + previewError.Message;
                    status.Foreground = Brushes.Firebrick;
                    return;
                }
                status.Foreground = Brushes.DarkSlateGray;
            };
            refreshDrawing = () => { drawPreview(); drawBeam(); };
            void FitBeam()
            {
                beamZoom = 1.0; beamOffsetX = 0.0; beamOffsetY = 0.0; ApplyBeamTransform();
            }
            void FitActiveSpan()
            {
                double start = Math.Max(0, Math.Min(beamLengthMm, activeRow?.StartMm ?? 0));
                double end = Math.Max(start + 1, Math.Min(beamLengthMm, activeRow?.EndMm ?? beamLengthMm));
                double viewWidth = Math.Max(200, beamCanvas.ActualWidth - 108);
                double viewHeight = Math.Max(100, beamCanvas.ActualHeight);
                double baseSpanWidth = viewWidth * (end - start) / Math.Max(1, beamLengthMm);
                beamZoom = Math.Max(0.45, Math.Min(8.0, viewWidth * 0.78 / Math.Max(1, baseSpanWidth)));
                double centerX = 54 + viewWidth * ((start + end) * 0.5 / Math.Max(1, beamLengthMm));
                double centerY = viewHeight * 0.485;
                beamOffsetX = beamCanvas.ActualWidth * 0.5 - centerX * beamZoom;
                beamOffsetY = beamCanvas.ActualHeight * 0.5 - centerY * beamZoom;
                ApplyBeamTransform();
            }
            fitBeamButton.Click += (s,e) => FitBeam();
            fitSpanButton.Click += (s,e) => FitActiveSpan();
            tiesButton.Click += (s,e) => { tiesVisible = !tiesVisible; tiesButton.Background = tiesVisible ? Brushes.White : new SolidColorBrush(Color.FromRgb(232,240,255)); drawBeam(); };
            zoomOutButton.Click += (s,e) => ZoomAt(new Point(beamCanvas.ActualWidth/2, beamCanvas.ActualHeight/2), 1.0/1.2);
            zoomInButton.Click += (s,e) => ZoomAt(new Point(beamCanvas.ActualWidth/2, beamCanvas.ActualHeight/2), 1.2);
            fitHeightButton.Click += (s,e) => { beamOffsetY = 0; ApplyBeamTransform(); };
            void RefreshEditor(int selectedIndex)
            {
                string selected = nav.Items[selectedIndex]?.ToString() ?? "Thép chủ (trên)";
                pageTitle.Text = selected;
                if (editorPages.TryGetValue(selected, out FrameworkElement cachedPage))
                {
                    if (editorPageRows.TryGetValue(selected, out BarRow cachedRow))
                    {
                        activeRow = cachedRow;
                        activeRowRef = activeRow;
                    }
                    editorHost.Content = null;
                    editorHost.Content = cachedPage;
                    updateDeleteBarStateAction();
                    refreshDrawing();
                    return;
                }

                editorHost.Content = null;
                FrameworkElement page = BuildPage(selected, rows, types, beamLengthMm, beamWidthMm, beamHeightMm, uniformRadio, zoneRadio, coverBox,
                    layerGapBox, tieSpacingBox, zoneLengthBox, endSpacingBox, middleSpacingBox, stirrupOffsetBox,
                    sideMinimumHeightBox, sideSpacingBox, sideAnchorageBox, previewSupports,
                    tcvnCutoffCheck, tcvnRbtBox, tcvnRsBox, tcvnEta1Box, tcvnAreaRatioBox, tcvnAlphaBox,
                    topStartHook, topEndHook, bottomStartHook, bottomEndHook,
                    () => { status.Text = "Đã áp dụng thông số cho nhịp đang chọn."; updateDeleteBarStateAction(); drawPreview(); drawBeam(); },
                    row => { activeRow = row; activeRowRef = row; editorPageRows[selected] = row; updateDeleteBarStateAction(); refreshDrawing(); },
                    sync => { editorPageSyncers[selected] = sync; },
                    () => deleteSelectedBarAction());
                editorPages.Add(selected, page);
                editorHost.Content = page;
                updateDeleteBarStateAction();
                refreshDrawing();
            }
            selectBarFromCanvas = (targetRow, barIndex) =>
            {
                if (targetRow == null) return;
                if (targetRow.Bars.Count > 0)
                    targetRow.SelectedBarIndex = Math.Max(0, Math.Min(targetRow.Bars.Count - 1, barIndex));
                else
                    targetRow.SelectedBarIndex = 0;
                activeRow = targetRow;
                activeRowRef = targetRow;
                string tab = TabNameForRow(targetRow);
                editorPageRows[tab] = targetRow;
                int navIdx = nav.Items.IndexOf(tab);
                if (navIdx >= 0 && nav.SelectedIndex != navIdx)
                {
                    nav.SelectedIndex = navIdx;
                }
                if (editorPageSyncers.TryGetValue(tab, out Action<BarRow> syncPage))
                    syncPage(targetRow);
                updateDeleteBarStateAction();
                if (targetRow.Bars.Count > 0)
                {
                    BarGeometry selectedBar = targetRow.Bars[targetRow.SelectedBarIndex];
                    SyncRowSummary(targetRow, selectedBar);
                    status.Text = targetRow.Caption + " · Thanh " + (targetRow.SelectedBarIndex + 1) + "/" + targetRow.Bars.Count +
                        " · " + selectedBar.StartMm.ToString("0") + "–" + selectedBar.EndMm.ToString("0") +
                        " mm (L=" + (selectedBar.EndMm - selectedBar.StartMm).ToString("0") + " mm) · Kéo hai đầu để chỉnh hoặc bấm Delete để xóa.";
                }
                refreshDrawing();
            };
            nav.SelectionChanged += (s, e) => { if (nav.SelectedIndex >= 0) RefreshEditor(nav.SelectedIndex); };
            uniformRadio.Checked += (s, e) => { zoneLengthBox.IsEnabled = endSpacingBox.IsEnabled = middleSpacingBox.IsEnabled = false; drawBeam(); };
            zoneRadio.Checked += (s, e) => { zoneLengthBox.IsEnabled = endSpacingBox.IsEnabled = middleSpacingBox.IsEnabled = true; drawBeam(); };
            foreach (TextBox box in new[] { tieSpacingBox, zoneLengthBox, endSpacingBox, middleSpacingBox, stirrupOffsetBox }) box.TextChanged += (s,e) => drawBeam();
            foreach (TextBox box in new[] { tcvnRbtBox, tcvnRsBox, tcvnEta1Box }) box.TextChanged += (s,e) => drawBeam();
            foreach (TextBox box in new[] { tcvnAreaRatioBox, tcvnAlphaBox }) box.TextChanged += (s,e) => drawBeam();
            tcvnCutoffCheck.Checked += (s,e) => drawBeam(); tcvnCutoffCheck.Unchecked += (s,e) => drawBeam();
            foreach (TextBox box in new[] { coverBox, layerGapBox }) box.TextChanged += (s,e) => { drawPreview(); drawBeam(); };
            showImage.Checked += (s, e) => drawBeam(); showImage.Unchecked += (s, e) => drawBeam();
            foreach (BarRow row in rows)
            {
                row.Type = row.Type ?? (types.Count > 0 ? types[0] : null);
            }
            nav.SelectedIndex = 1;
            RefreshEditor(1);
            window.Loaded += (s, e) => refreshDrawing();
            window.SizeChanged += (s, e) =>
            {
                // Ignore startup/zero-size resize events; the Loaded handler performs the first draw.
                if (!window.IsLoaded || window.ActualWidth <= 0 || window.ActualHeight <= 0) return;
                refreshDrawing();
            };
            cancel.Click += (s, e) => window.DialogResult = false;
            close.Click += (s, e) => window.DialogResult = false;
            Func<List<string>> inputIssues = () =>
            {
                var issues = new List<string>();
                double cover = Number(coverBox.Text, -1);
                double gap = Number(layerGapBox.Text, -1);
                // Revit geometry or family parameters may be missing/non-finite.
                // Reject these before any preview, anchorage or packing arithmetic.
                if (double.IsNaN(beamLengthMm) || double.IsInfinity(beamLengthMm) || beamLengthMm <= 0 ||
                    double.IsNaN(beamWidthMm) || double.IsInfinity(beamWidthMm) || beamWidthMm <= 0 ||
                    double.IsNaN(beamHeightMm) || double.IsInfinity(beamHeightMm) || beamHeightMm <= 0)
                    issues.Add("Không xác định được kích thước hữu hạn, lớn hơn 0 của dầm.");
                if (cover <= 0 || cover * 2 >= Math.Min(beamWidthMm, beamHeightMm))
                    issues.Add("Lớp bảo vệ không phù hợp tiết diện.");
                if (gap <= 0)
                    issues.Add("Khoảng cách giữa các lớp thép phải dương.");
                if (double.IsNaN(cover) || double.IsInfinity(cover) || double.IsNaN(gap) || double.IsInfinity(gap))
                    issues.Add("Lớp bảo vệ hoặc khoảng cách lớp không phải số hữu hạn.");
                double availableWidth = beamWidthMm - 2 * cover;
                double availableHeight = beamHeightMm - 2 * cover;
                if (double.IsNaN(availableWidth) || double.IsInfinity(availableWidth) ||
                    double.IsNaN(availableHeight) || double.IsInfinity(availableHeight) ||
                    availableWidth <= 0 || availableHeight <= 0)
                    issues.Add("Không còn không gian hợp lệ đặt thép bên trong lớp bảo vệ.");
                if (types == null || types.Count == 0)
                    issues.Add("Project không có RebarBarType.");
                foreach (BarRow bar in rows.Where(r => r.Count > 0 && r.Key != "tie"))
                {
                    if (bar.Type == null) issues.Add("Nhóm " + bar.Key + " chưa có loại thép.");
                    if (double.IsNaN(bar.StartMm) || double.IsNaN(bar.EndMm) ||
                        double.IsInfinity(bar.StartMm) || double.IsInfinity(bar.EndMm) ||
                        bar.StartMm < -0.01 || bar.EndMm > beamLengthMm + 0.01 || bar.EndMm <= bar.StartMm)
                        issues.Add("Phạm vi nhóm " + bar.Key + " vượt dầm hoặc không hợp lệ.");
                    if (bar.Type != null)
                    {
                        double diameterMm = UnitUtils.ConvertFromInternalUnits(bar.Type.BarNominalDiameter, UnitTypeId.Millimeters);
                        if (diameterMm <= 0 || double.IsNaN(diameterMm) || double.IsInfinity(diameterMm))
                            issues.Add("Đường kính nhóm " + bar.Key + " không hợp lệ.");
                        else if (diameterMm > availableWidth || diameterMm > availableHeight)
                            issues.Add("Đường kính nhóm " + bar.Key + " vượt không gian tiết diện còn lại.");
                    }
                }
                // Necessary (not sufficient) cross-section packing check. Each active row
                // represents one longitudinal layer; even without clear spacing, the
                // sum of nominal diameters must fit between the stirrup legs.
                BarRow stirrup = rows.First(r => r.Key == "tie");
                double tieDiameterMm = stirrup.Count > 0 && stirrup.Type != null
                    ? UnitUtils.ConvertFromInternalUnits(stirrup.Type.BarNominalDiameter, UnitTypeId.Millimeters)
                    : 0;
                if (stirrup.Count > 0 && (double.IsNaN(tieDiameterMm) ||
                    double.IsInfinity(tieDiameterMm) || tieDiameterMm <= 0))
                    issues.Add("Đường kính thép đai không hợp lệ.");
                if (stirrup.Count > 0 && tieDiameterMm > 0 &&
                    (2 * tieDiameterMm >= availableWidth || 2 * tieDiameterMm >= availableHeight))
                    issues.Add("Đai không đủ chỗ trong tiết diện sau khi trừ lớp bảo vệ.");
                double usableBarWidth = availableWidth - 2 * Math.Max(0, tieDiameterMm);
                if (usableBarWidth > 0)
                {
                    foreach (BarRow bar in rows.Where(r => r.Count > 0 &&
                        r.Key != "tie" && r.Key != "side" && r.Type != null))
                    {
                        double diameterMm = UnitUtils.ConvertFromInternalUnits(
                            bar.Type.BarNominalDiameter, UnitTypeId.Millimeters);
                        if (!double.IsNaN(diameterMm) && !double.IsInfinity(diameterMm) &&
                            diameterMm > 0 && bar.Count * diameterMm > usableBarWidth + 0.01)
                            issues.Add("Nhóm " + bar.Key + " có " + bar.Count +
                                " thanh không thể xếp vừa một lớp theo bề rộng dầm (chưa tính khe hở).");
                    }
                }
                if (rows.Any(r => r.Count < 0 && (!r.Optional || r.Count < -1)))
                    issues.Add("Số thanh thép không được âm.");
                if (rows.First(r => r.Key == "top").Count < 1 || rows.First(r => r.Key == "bottom").Count < 1)
                    issues.Add("Thiếu thép chủ trên hoặc dưới.");
                // Comparisons with NaN are always false: reject non-finite user input explicitly.
                // Only validate controls belonging to the selected tie mode.
                // Disabled controls can retain stale text and must not block creation.
                var activeTieFields = zoneRadio.IsChecked == true
                    ? new[]
                    {
                        new { Name = "Bước đai đầu", Value = Number(endSpacingBox.Text, -1) },
                        new { Name = "Bước đai giữa", Value = Number(middleSpacingBox.Text, -1) },
                        new { Name = "Chiều dài vùng đầu", Value = Number(zoneLengthBox.Text, -1) }
                    }
                    : new[]
                    {
                        new { Name = "Bước đai đều", Value = Number(tieSpacingBox.Text, -1) }
                    };
                foreach (var field in activeTieFields)
                {
                    if (double.IsNaN(field.Value) || double.IsInfinity(field.Value) || field.Value <= 0)
                        issues.Add(field.Name + " phải là số hữu hạn lớn hơn 0.");
                }
                // Validate each input as a finite number before combining zone lengths.
                // NaN comparisons are always false, so a direct sum/limit check is insufficient.
                double zoneLength = Number(zoneLengthBox.Text, -1);
                if (zoneRadio.IsChecked == true)
                {
                    if (double.IsNaN(zoneLength) || double.IsInfinity(zoneLength) || zoneLength <= 0)
                        issues.Add("Chiều dài vùng đầu dầm phải hữu hạn và lớn hơn 0.");
                    else if (zoneLength > beamLengthMm / 2.0)
                        issues.Add("Hai vùng đầu dầm có tổng chiều dài vượt dầm.");
                }
                double stirrupOffset = Number(stirrupOffsetBox.Text, -1);
                if (double.IsNaN(stirrupOffset) || double.IsInfinity(stirrupOffset) ||
                    stirrupOffset < 0 || stirrupOffset >= beamLengthMm / 2.0)
                    issues.Add("Khoảng lùi đai tại gối không hợp lệ hoặc vượt chiều dài dầm.");
                if (rows.First(r => r.Key == "tie").Count > 0 && rows.First(r => r.Key == "tie").Type == null)
                    issues.Add("Chưa chọn loại thép đai.");
                // Reject NaN/Infinity before TCVN anchorage is evaluated in the preview.
                // A numeric comparison such as value <= 0 does not reject NaN.
                if (tcvnCutoffCheck.IsChecked == true)
                {
                    bool hasCutBars = rows.Any(r => r.Key != "tie" && r.Key != "side" &&
                        r.Count > 0 && (r.StartMm > 0 || r.EndMm < beamLengthMm));
                    if (hasCutBars)
                    {
                        foreach (var parameter in new[]
                        {
                            new { Name = "Rbt", Value = Number(tcvnRbtBox.Text, -1) },
                            new { Name = "Rs", Value = Number(tcvnRsBox.Text, -1) },
                            new { Name = "η1", Value = Number(tcvnEta1Box.Text, -1) },
                            new { Name = "As,cal/As,ef", Value = Number(tcvnAreaRatioBox.Text, -1) },
                            new { Name = "α", Value = Number(tcvnAlphaBox.Text, -1) }
                        })
                        {
                            if (double.IsNaN(parameter.Value) || double.IsInfinity(parameter.Value) || parameter.Value <= 0)
                                issues.Add("Thông số neo TCVN " + parameter.Name + " phải hữu hạn và lớn hơn 0.");
                        }
                    }
                }
                return issues;
            };
            validateButton.Click += (s, e) =>
            {
                List<string> issues = inputIssues();
                MessageBox.Show(window, issues.Count == 0
                    ? "Dữ liệu nhập cơ bản hợp lệ. Shape/Hook, cover thực và vị trí thép vẫn phải được kiểm tra trong Revit."
                    : "Các vấn đề cần sửa:\n• " + string.Join("\n• ", issues),
                    "KStruct - Kiểm tra thép dầm", MessageBoxButton.OK,
                    issues.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
            };
            ok.Click += (s, e) =>
            {
                List<string> issues = inputIssues();
                if (issues.Count > 0)
                {
                    MessageBox.Show(window, "Không thể tiếp tục:\n• " + string.Join("\n• ", issues),
                        "KStruct - Thép dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                double cover, gap, tieSpacing, zoneLength, endSpacing, middleSpacing, supportOffset;
                if (!TryNumber(coverBox.Text, out cover) || cover <= 0 || !TryNumber(layerGapBox.Text, out gap) || gap <= 0 ||
                    !TryNumber(tieSpacingBox.Text, out tieSpacing) || tieSpacing <= 0 ||
                    !TryNumber(zoneLengthBox.Text, out zoneLength) || zoneLength <= 0 ||
                    !TryNumber(endSpacingBox.Text, out endSpacing) || endSpacing <= 0 ||
                    !TryNumber(middleSpacingBox.Text, out middleSpacing) || middleSpacing <= 0 ||
                    !TryNumber(stirrupOffsetBox.Text, out supportOffset) || supportOffset < 0)
                {
                    MessageBox.Show(window, "Kiểm tra lớp bảo vệ, khoảng cách lớp và bước đai phải lớn hơn 0.", "KStruct - Thép dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (rows.Any(r => r.Type == null) || rows.First(r => r.Key == "top").Count < 1 || rows.First(r => r.Key == "bottom").Count < 1)
                {
                    MessageBox.Show(window, "Chọn đầy đủ đường kính và số thanh cho thép chủ trên/dưới.", "KStruct - Thép dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                bool hasInternalCut = rows.Any(r => r.Key != "tie" && r.Key != "side" && r.Count > 0 && (r.StartMm > 0 || r.EndMm < beamLengthMm));
                if (tcvnCutoffCheck.IsChecked == true && hasInternalCut &&
                    (!TryNumber(tcvnRbtBox.Text, out double rbt) || rbt <= 0 ||
                     !TryNumber(tcvnRsBox.Text, out double rs) || rs <= 0 ||
                     !TryNumber(tcvnEta1Box.Text, out double eta1) || eta1 <= 0 ||
                     !TryNumber(tcvnAreaRatioBox.Text, out double areaRatio) || areaRatio <= 0 ||
                     !TryNumber(tcvnAlphaBox.Text, out double alpha) || alpha <= 0))
                {
                    MessageBox.Show(window, "Chế độ cắt thép TCVN đang bật. Nhập Rbt, Rs, η1, As,cal/As,ef và α dương.", "KStruct - TCVN 5574:2018", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                window.DialogResult = true;
            };

            if (window.ShowDialog() != true) return null;
            BarRow top = rows.First(r => r.Key == "top"), bottom = rows.First(r => r.Key == "bottom");
            BarRow top1 = rows.First(r => r.Key == "top1"), top2 = rows.First(r => r.Key == "top2");
            BarRow bottom1 = rows.First(r => r.Key == "bottom1"), bottom2 = rows.First(r => r.Key == "bottom2");
            int ParseCount(BarRow row) => row.Optional && row.Count < 0 ? 0 : Math.Max(0, row.Count);
            return new ReinforceStraightBeamsCommand.Options
            {
                MainType = top.Type ?? types.FirstOrDefault(), TopType = top.Type ?? types.FirstOrDefault(), BottomType = bottom.Type ?? top.Type ?? types.FirstOrDefault(),
                TopCount = Math.Max(1, top.Count), BottomCount = Math.Max(1, bottom.Count),
                TopLayer2Count = ParseCount(top1), TopLayer2Type = top1.Type ?? top.Type,
                TopLayer3Count = ParseCount(top2), TopLayer3Type = top2.Type ?? top1.Type ?? top.Type,
                BottomLayer2Count = ParseCount(bottom1), BottomLayer2Type = bottom1.Type ?? bottom.Type,
                BottomLayer3Count = ParseCount(bottom2), BottomLayer3Type = bottom2.Type ?? bottom1.Type ?? bottom.Type,
                SideBarCount = Math.Max(0, rows.First(r=>r.Key=="side").Count), SideBarType = rows.First(r=>r.Key=="side").Type ?? top.Type,
                TieType = rows.First(r => r.Key == "tie").Type ?? types.FirstOrDefault(),
                LongitudinalLayerSpacingMm = Number(layerGapBox.Text, 30), CoverMm = Number(coverBox.Text, 30), TieSpacingMm = Number(tieSpacingBox.Text, 150),
                UseZonedTies = zoneRadio.IsChecked == true, TieEndZoneLengthMm = Number(zoneLengthBox.Text, 1000),
                TieEndSpacingMm = Number(endSpacingBox.Text, 100), TieMiddleSpacingMm = Number(middleSpacingBox.Text, 200),
                StirrupSupportOffsetMm = Number(stirrupOffsetBox.Text, 50),
                SideBarMinimumHeightMm = Number(sideMinimumHeightBox.Text, 700),
                SideBarSpacingMm = Number(sideSpacingBox.Text, 400),
                SideBarAnchorageMm = Number(sideAnchorageBox.Text, 100),
                TcvnCutoffEnabled = tcvnCutoffCheck.IsChecked == true,
                TcvnConcreteRbtMpa = Number(tcvnRbtBox.Text, 1.05), TcvnSteelRsMpa = Number(tcvnRsBox.Text, 350.0),
                TcvnBondEta1 = Number(tcvnEta1Box.Text, 2.5),
                TcvnAreaRatio = Number(tcvnAreaRatioBox.Text, 1.0), TcvnAlpha = Number(tcvnAlphaBox.Text, 1.0),
                TopStartHook = ((HookChoice)topStartHook.SelectedItem)?.Type, TopEndHook = ((HookChoice)topEndHook.SelectedItem)?.Type,
                BottomStartHook = ((HookChoice)bottomStartHook.SelectedItem)?.Type, BottomEndHook = ((HookChoice)bottomEndHook.SelectedItem)?.Type,
                TieShape = defaults?.TieShape, TopBarShape = defaults?.TopBarShape, BottomBarShape = defaults?.BottomBarShape,
                TieStartHook = defaults?.TieStartHook, TieEndHook = defaults?.TieEndHook,
                TopLayer2Shape = defaults?.TopLayer2Shape, TopLayer3Shape = defaults?.TopLayer3Shape,
                BottomLayer2Shape = defaults?.BottomLayer2Shape, BottomLayer3Shape = defaults?.BottomLayer3Shape,
                SideBarShape = defaults?.SideBarShape,
                PreviewBeamLengthMm = defaults?.PreviewBeamLengthMm ?? 0, PreviewBeamWidthMm = defaults?.PreviewBeamWidthMm ?? 0,
                PreviewBeamHeightMm = defaults?.PreviewBeamHeightMm ?? 0, PreviewSupports = defaults?.PreviewSupports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>(),
                PreviewBeamSections = defaults?.PreviewBeamSections ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSection>(),
                RebarBeamSections = defaults?.RebarBeamSections ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSection>(),
                SelectedSecondaryBeamIds = defaults?.SelectedSecondaryBeamIds,
                DeletedReinforcementRanges = defaults?.DeletedReinforcementRanges ?? new List<string>(),
                ProjectBreakLines = defaults?.ProjectBreakLines,
                SelectedBreakLineLabel = defaults?.SelectedBreakLineLabel,
                DetailedBars = ToDetailedSpecs(rows, ((HookChoice)topStartHook.SelectedItem)?.Type, ((HookChoice)topEndHook.SelectedItem)?.Type,
                    ((HookChoice)bottomStartHook.SelectedItem)?.Type, ((HookChoice)bottomEndHook.SelectedItem)?.Type, false),
            };
        }

        internal static ReinforceStraightBeamsCommand.Options ShowQuick(IntPtr owner, IList<RebarBarType> types,
            IList<RebarHookType> hookTypes, ReinforceStraightBeamsCommand.Options defaults,
            bool settingsOnly, string titleOverride, Action<ReinforceStraightBeamsCommand.Options> saveCurrent = null)
        {
            List<BarRow> rows = BuildRows(types, defaults);
            bool isDark = BeamUiTheme.LoadIsDark();
            bool isCanvasDark = isDark;
            var window = new Window
            {
                Title = titleOverride ?? "KStruct | Tạo thép dầm",
                Width = Math.Max(900, SystemParameters.WorkArea.Width * 0.65),
                Height = Math.Max(500, SystemParameters.WorkArea.Height * 0.65),
                MinWidth = 900, MinHeight = 500,
                ResizeMode = ResizeMode.CanResizeWithGrip,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.SingleBorderWindow,
                ShowInTaskbar = false
            };
            BeamUiTheme.ApplyPalette(window.Resources, isDark);
            BeamUiTheme.RegisterStyles(window.Resources);
            Action applyCanvasTheme = () =>
                window.Resources["ThemeCanvasBg"] = BeamUiTheme.CanvasBackground(isCanvasDark);
            window.SetResourceReference(Window.BackgroundProperty, "ThemeWindow");
            window.SetResourceReference(Window.ForegroundProperty, "ThemeText");

            double beamLengthMm = defaults?.PreviewBeamLengthMm > 0 ? defaults.PreviewBeamLengthMm : 4000.0;
            double beamWidthMm = defaults?.PreviewBeamWidthMm > 0 ? defaults.PreviewBeamWidthMm : 200.0;
            double beamHeightMm = defaults?.PreviewBeamHeightMm > 0 ? defaults.PreviewBeamHeightMm : 400.0;
            NormalizeRanges(rows, beamLengthMm);
            IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> previewSupports =
                defaults?.PreviewSupports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>();
            var spanNodes = new List<double> { 0, beamLengthMm };
            // Columns, walls, and supporting main girders act as structural supports ("gối") that define spans.
            // Intersecting secondary beams ("Dầm phụ giao", explicitly picked) only receive a50 strengthening stirrups.
            foreach (var support in previewSupports
                .Where(s => s != null && (s.Kind == "Cột giao" || s.Kind == "Vách giao" || s.Kind == "Dầm chính gối"))
                .OrderBy(s => s.StartMm))
            {
                double center = (support.StartMm + support.EndMm) * 0.5;
                if (center <= 150 || center >= beamLengthMm - 150) continue;
                if (!spanNodes.Any(x => Math.Abs(x - center) < 80)) spanNodes.Add(center);
            }
            spanNodes = spanNodes.OrderBy(x => x).ToList();
            var previewSpans = new List<Tuple<double, double>>();
            for (int i = 0; i < spanNodes.Count - 1; i++)
                if (spanNodes[i + 1] - spanNodes[i] > 150)
                    previewSpans.Add(Tuple.Create(spanNodes[i], spanNodes[i + 1]));

            var sectionCanvas = new Canvas { MinHeight = 200 };
            sectionCanvas.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeCanvasBg");
            var beamCanvas = new Canvas { MinHeight = 360, ClipToBounds = true };
            beamCanvas.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeCanvasBg");
            var uniformCanvas = new Canvas { Height = 54, ClipToBounds = true };
            uniformCanvas.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeCanvasBg");
            var zonedCanvas = new Canvas { Height = 54, ClipToBounds = true };
            zonedCanvas.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeCanvasBg");
            var coverBox = Input(defaults?.CoverMm > 0 ? defaults.CoverMm : 30, 90);
            var layerGapBox = Input(defaults?.LongitudinalLayerSpacingMm > 0 ? defaults.LongitudinalLayerSpacingMm : 30, 90);

            var tieSpacingBox = Input(defaults?.TieSpacingMm > 0 ? defaults.TieSpacingMm : 150, 90);
            var zoneLengthBox = Input(defaults?.TieEndZoneLengthMm > 0 ? defaults.TieEndZoneLengthMm : 1000, 90);
            var endSpacingBox = Input(defaults?.TieEndSpacingMm > 0 ? defaults.TieEndSpacingMm : 100, 90);
            var middleSpacingBox = Input(defaults?.TieMiddleSpacingMm > 0 ? defaults.TieMiddleSpacingMm : 200, 90);
            var uniformRadio = new RadioButton { Content = "Phân bố đều", GroupName = "QuickTieMode", IsChecked = defaults != null && !defaults.UseZonedTies, VerticalAlignment = VerticalAlignment.Center };
            var zonedRadio = new RadioButton { Content = "Chia vùng", GroupName = "QuickTieMode", IsChecked = defaults == null || defaults.UseZonedTies, VerticalAlignment = VerticalAlignment.Center };
            var tieRow = rows.First(r => r.Key == "tie");
            var tieCombo = MakeTypeCombo(types, tieRow);
            var title = new TextBlock { Text = "KSTRUCT   |   Tạo thép dầm", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
            int secondaryBeamCount = previewSupports.Count(s => s.Kind == "Dầm giao" || s.Kind == "Dầm phụ giao");
            int mainGirderCount = previewSupports.Count(s => s.Kind == "Dầm chính gối");
            var subtitle = new TextBlock
            {
                Text = "Dầm · " + previewSpans.Count + " nhịp · " + beamWidthMm.ToString("0") + " × " +
                    beamHeightMm.ToString("0") + " mm · L = " + beamLengthMm.ToString("0") + " mm · " +
                    $"Cột: {previewSupports.Count(s => s.Kind == "Cột giao")} · Móng: {previewSupports.Count(s => s.Kind == "Móng giao")} · " +
                    (mainGirderCount > 0 ? "Dầm chính gối: " + mainGirderCount + " · " : "") +
                    (secondaryBeamCount > 0 ? "Dầm phụ giao: " + secondaryBeamCount : "Không có dầm phụ giao") +
                    " · Chọn thanh trên sơ đồ để sửa trực tiếp",
                Foreground = new SolidColorBrush(Color.FromRgb(236, 215, 196)), Margin = new Thickness(0, 3, 0, 0),
                ToolTip = defaults?.PreviewSectionDescription
            };

            Action redraw = null;
            // Keep detailed section descriptions in the tooltip, not in the title bar.
            bool groupingHistory = false;
            Action refreshLayerChoices = () => { };
            BarRow activePreviewRow = rows.First(r => r.Key == "top");
            bool syncingBarEditor = false;
            double highlightStartMm = -1, highlightEndMm = -1;
            var spanSelector = new ComboBox
            {
                Width = 150, Height = 30,
                ItemsSource = new[] { "Toàn dầm" }.Concat(previewSpans.Select((span, index) =>
                    "Nhịp " + (index + 1) + " · " + (span.Item2 - span.Item1).ToString("0") + " mm")).ToList(),
                SelectedIndex = 0, Margin = new Thickness(4)
            };
            var spanStatus = new TextBlock
            {
                Text = "Đang xem toàn dầm · thông số thanh theo chiều dài dầm",
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0)
            };
            spanStatus.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            var barLayerSelector = new ComboBox
            {
                Width = 230, Height = 30,
                ItemsSource = new[] { "top", "bottom", "top1", "top2", "bottom1", "bottom2" }.Select(k => rows.First(r => r.Key == k)).Where(r => !r.Optional || r.Count > 0).ToList(),
                DisplayMemberPath = "Caption", SelectedIndex = 0, Margin = new Thickness(4),
                ToolTip = "Chọn lớp thép để kéo chỉnh chiều dài trên sơ đồ"
            };
            var selectedBarTitle = new TextBlock { Text = "Thông tin thanh đang chọn", FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) };
            var selectedTypeCombo = MakeTypeCombo(types, activePreviewRow);
            var selectedCountCombo = CountCombo(activePreviewRow.Count);
            var selectedStartBox = Input(activePreviewRow.StartMm, 100);
            var selectedEndBox = Input(activePreviewRow.EndMm, 100);
            var selectedHookChoices = new[] { new HookChoice(null) }.Concat((hookTypes ?? new List<RebarHookType>()).Select(h => new HookChoice(h))).ToList();
            var selectedLeftHookCombo = HookCombo(selectedHookChoices, defaults?.TopStartHook);
            var selectedRightHookCombo = HookCombo(selectedHookChoices, defaults?.TopEndHook);
            var selectedLeftXBox = Input(activePreviewRow.LeftHookMm, 100);
            var selectedRightXBox = Input(activePreviewRow.RightHookMm, 100);
            var selectedPositionBox = Input(activePreviewRow.Position, 100);
            var selectedHookDownBox = Input(activePreviewRow.HookDownMm, 100);
            var inlineDeleteAdditionalButton = Button("Xóa nhóm gia cường đang chọn", 0);
            inlineDeleteAdditionalButton.Width = double.NaN;
            inlineDeleteAdditionalButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            inlineDeleteAdditionalButton.Height = 32;
            inlineDeleteAdditionalButton.Margin = new Thickness(2, 6, 2, 2);
            inlineDeleteAdditionalButton.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            inlineDeleteAdditionalButton.ToolTip = "Xóa nhóm thép gia cường đang chọn trên sơ đồ";
            var selectedHookDownLabel = new TextBlock { Text = "Chiều dài móc (mm)", Margin = new Thickness(3, 8, 5, 5) };
            selectedHookDownLabel.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            Action syncSelectedBarEditor = () =>
            {
                BarGeometry bar = CurrentGeometry(activePreviewRow);
                syncingBarEditor = true;
                inlineDeleteAdditionalButton.IsEnabled = activePreviewRow.Optional &&
                    activePreviewRow.Key != "tie" && activePreviewRow.Key != "side";
                selectedBarTitle.Text = activePreviewRow.Caption + " · nhóm " + activePreviewRow.Count + " thanh" +
                    (activePreviewRow.HasMultipleIntervals ? " · đoạn " + (activePreviewRow.SelectedBarIndex + 1) : "");
                int typeIndex = types.ToList().FindIndex(t => t.Id == bar.Type?.Id);
                selectedTypeCombo.SelectedIndex = typeIndex < 0 ? 0 : typeIndex;
                selectedCountCombo.SelectedIndex = Math.Max(0, Math.Min(11, activePreviewRow.Count - 1));
                selectedStartBox.Text = bar.StartMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                selectedEndBox.Text = bar.EndMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                var leftChoices = selectedLeftHookCombo.ItemsSource as IList<HookChoice>;
                var rightChoices = selectedRightHookCombo.ItemsSource as IList<HookChoice>;
                selectedLeftHookCombo.SelectedIndex = Math.Max(0, leftChoices.ToList().FindIndex(h => h.Type?.Id == bar.StartHook?.Id));
                selectedRightHookCombo.SelectedIndex = Math.Max(0, rightChoices.ToList().FindIndex(h => h.Type?.Id == bar.EndHook?.Id));
                selectedLeftXBox.Text = bar.LeftHookMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                selectedRightXBox.Text = bar.RightHookMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                selectedPositionBox.Text = bar.Position.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                selectedHookDownBox.Text = bar.HookDownMm
                    .ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                selectedHookDownLabel.Text = "Móc xuống (mm)";
                bool isTopMain = activePreviewRow.Key == "top";
                selectedStartBox.IsReadOnly = selectedEndBox.IsReadOnly = isTopMain;
                selectedStartBox.ToolTip = selectedEndBox.ToolTip = isTopMain
                    ? "Thép chủ trên chạy liên tục hết chiều dài tuyến dầm, trừ lớp bảo vệ ở hai đầu." : null;
                selectedLeftHookCombo.IsEnabled = selectedRightHookCombo.IsEnabled = !isTopMain;
                selectedLeftXBox.IsEnabled = selectedRightXBox.IsEnabled = isTopMain;
                selectedHookDownBox.IsEnabled = isTopMain || (activePreviewRow.Key.StartsWith("top") &&
                    (bar.StartMm <= 1 || bar.EndMm >= beamLengthMm - 1));
                syncingBarEditor = false;
            };
            var fitAllButton = Button("Toàn dầm", 78);
            var zoomOutButton = Button("−", 34);
            var zoomInButton = Button("+", 34);
            var fitSpanButton = Button("Fit nhịp", 72);
            // Edit locking affects diagram drag only; property inspection stays available.
            var lockDiagramEdit = new CheckBox
            {
                Content = "Khóa kéo",
                IsChecked = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 6, 0),
                ToolTip = "Khóa di chuyển hai đầu thanh; vẫn cho phép chọn thanh để xem thuộc tính."
            };
            var mainBarPanel = new StackPanel();
            var additionalBarPanel = new StackPanel();
            // Keep the first screen focused on the four reinforcement groups shown in
            // the new beam layout. Second layers remain editable in the detailed editor.
            var quickRows = new[] { "top", "bottom", "top1", "bottom1" }.Select(k => rows.First(r => r.Key == k)).ToList();
            var rowToggles = new Dictionary<string, CheckBox>();
            var quickCountCombos = new Dictionary<string, ComboBox>();
            var quickTypeCombos = new Dictionary<string, ComboBox>();
            bool syncingQuickControls = false;
            void SyncQuickControls()
            {
                syncingQuickControls = true;
                foreach (var entry in quickCountCombos)
                    entry.Value.SelectedIndex = Math.Max(0, Math.Min(11, rows.First(r => r.Key == entry.Key).Count - 1));
                foreach (var entry in quickTypeCombos)
                {
                    var row = rows.First(r => r.Key == entry.Key);
                    entry.Value.SelectedIndex = types.ToList().FindIndex(t => t.Id == row.Type?.Id);
                }
                syncingQuickControls = false;
            }
            var supportInputs = new Dictionary<string, Tuple<TextBox, TextBox>>();
            var supportPanel = new StackPanel();
            var deletedRanges = new HashSet<string>(defaults?.DeletedReinforcementRanges ?? new List<string>());
            ReinforceStraightBeamsCommand.Options quickResult = null;
            string RangeKey(BarRow row, BarGeometry bar) => row.Key + "/" +
                (bar.StartMm / beamLengthMm).ToString("F6", System.Globalization.CultureInfo.InvariantCulture) + "/" +
                (bar.EndMm / beamLengthMm).ToString("F6", System.Globalization.CultureInfo.InvariantCulture);
            bool useSupportSpanPreset = false;
            var pickSecondaryButton = Button("Chọn dầm phụ giao (đai a50)…", 0);
            pickSecondaryButton.Width = double.NaN;
            pickSecondaryButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            pickSecondaryButton.Height = 38;
            pickSecondaryButton.Margin = new Thickness(0, 4, 0, 6);
            pickSecondaryButton.SetResourceReference(WpfControl.BackgroundProperty, "ThemeBlueSurface");
            pickSecondaryButton.SetResourceReference(WpfControl.ForegroundProperty, "ThemeBlueHeading");
            pickSecondaryButton.ToolTip = "Tạm đóng cửa sổ, pick nhiều dầm phụ vuông góc để bố trí đai gia cường a50 (vùng b + 2h), rồi mở lại preview.";
            supportPanel.Children.Add(pickSecondaryButton);
            var secondaryList = previewSupports.Where(s => s.Kind == "Dầm phụ giao" || s.Kind == "Dầm giao").ToList();
            supportPanel.Children.Add(new TextBlock
            {
                Text = secondaryList.Count > 0
                    ? "Đã nhận " + secondaryList.Count + " dầm phụ giao · bố trí đai gia cường a50 (vùng b + 2h)."
                    : "Chưa chọn dầm phụ giao (tùy chọn để thêm đai a50).",
                FontSize = 11.5,
                Foreground = secondaryList.Count > 0 ? Blue : MutedBlue,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
            pickSecondaryButton.Click += (s, e) =>
            {
                quickResult = QuickOptions(rows, defaults, coverBox, layerGapBox, tieSpacingBox, zoneLengthBox,
                    endSpacingBox, middleSpacingBox, zonedRadio.IsChecked == true);
                quickResult.DeletedReinforcementRanges = deletedRanges.ToList();
                quickResult.PickSecondaryBeamsRequested = true;
                quickResult.SelectedSecondaryBeamIds = defaults?.SelectedSecondaryBeamIds?.ToList() ?? new List<long>();
                window.DialogResult = true;
            };
            var supportSpanPresetButton = Button("Bố trí gối + nhịp · 1/4–1/5", 0);
            supportSpanPresetButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            supportSpanPresetButton.Width = double.NaN;
            supportSpanPresetButton.Height = 44;
            supportSpanPresetButton.Margin = new Thickness(0, 10, 0, 8);
            supportSpanPresetButton.Background = Blue;
            supportSpanPresetButton.Foreground = Brushes.White;
            supportSpanPresetButton.FontWeight = FontWeights.SemiBold;
            supportPanel.Children.Add(supportSpanPresetButton);
            var thirdQuarterPresetButton = Button("Bố trí gối + nhịp · 1/3–1/4", 0);
            thirdQuarterPresetButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            thirdQuarterPresetButton.Width = double.NaN;
            thirdQuarterPresetButton.Margin = new Thickness(0, 2, 0, 8);
            supportPanel.Children.Add(thirdQuarterPresetButton);
            for (int i = 0; i < quickRows.Count; i++)
            {
                BarRow row = quickRows[i];
                var toggle = new CheckBox { IsChecked = !row.Optional || row.Count > 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsEnabled = row.Optional };
                rowToggles[row.Key] = toggle;
                var count = CountCombo(Math.Max(1, row.Count)); count.Width = 62; count.HorizontalAlignment = HorizontalAlignment.Center;
                quickCountCombos[row.Key] = count;
                var type = MakeTypeCombo(types, row); type.Width = 140; type.HorizontalAlignment = HorizontalAlignment.Center;
                quickTypeCombos[row.Key] = type;
                var rowHeader = new DockPanel { Margin = new Thickness(4, 6, 4, 6) };
                DockPanel.SetDock(toggle, Dock.Right); rowHeader.Children.Add(toggle);
                var rowCaption = new TextBlock { Text = row.Caption,
                    FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
                rowCaption.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
                rowHeader.Children.Add(rowCaption);
                var rowPanel = new StackPanel { Children = {
                    rowHeader, CompactFormRows(new object[] { "Số thanh", count, "Đường kính", type })
                }};
                (row.Optional ? additionalBarPanel : mainBarPanel).Children.Add(Card(rowPanel, new Thickness(6)));
                count.IsEnabled = toggle.IsChecked == true;
                count.SelectionChanged += (s, e) =>
                {
                    if (syncingQuickControls) return;
                    if (toggle.IsChecked == true)
                    {
                        row.Count = CountValue(count);
                        if (!row.HasMultipleIntervals) ResizeBarGeometries(row, row.Count);
                    }
                    if (activePreviewRow == row) syncSelectedBarEditor();
                    redraw?.Invoke();
                };
                type.SelectionChanged += (s, e) =>
                {
                    if (syncingQuickControls) return;
                    row.Type = (type.SelectedItem as BarChoice)?.Type ?? row.Type;
                    row.QuickTypeChanged = true;
                    foreach (var bar in row.Bars) bar.Type = row.Type;
                    if (activePreviewRow == row) syncSelectedBarEditor();
                    redraw?.Invoke();
                };
                toggle.Checked += (s, e) => { if (syncingQuickControls) return; count.IsEnabled = true; if (row.Count <= 0) row.Count = CountValue(count); refreshLayerChoices(); redraw?.Invoke(); };
                toggle.Unchecked += (s, e) => { if (syncingQuickControls) return; count.IsEnabled = false; row.Count = 0; refreshLayerChoices(); redraw?.Invoke(); };
            }
            additionalBarPanel.Children.Add(supportPanel);
            var presetHintText = new TextBlock
            {
                Text = "Bố trí gối và nhịp theo mẫu, sau đó chọn từng nhóm trên sơ đồ để chỉnh.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Margin = new Thickness(6, 4, 6, 4)
            };
            presetHintText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            additionalBarPanel.Children.Add(presetHintText);

            var tieGrid = new Grid();
            tieGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tieGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 4; i++) tieGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tieHeader = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = "Đường kính đai", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    tieCombo
                }
            };
            AddQuickCell(tieGrid, tieHeader, 0, 0, 1, 2);
            var uniformPanel = new StackPanel { Margin = new Thickness(4, 5, 6, 0), Children = { uniformRadio, uniformCanvas } };
            var zonedPanel = new StackPanel { Margin = new Thickness(4, 5, 4, 0), Children = { zonedRadio, zonedCanvas } };
            AddQuickCell(tieGrid, uniformPanel, 1, 0); AddQuickCell(tieGrid, zonedPanel, 1, 1);
            endSpacingBox.Width = middleSpacingBox.Width = zoneLengthBox.Width = 78;
            var zoneFields = new Grid { Margin = new Thickness(4, 5, 0, 0) };
            for (int i = 0; i < 3; i++) zoneFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var endSpacingPanel = new StackPanel { Margin = new Thickness(0, 0, 5, 0), Children = { new TextBlock { Text = "Bước đầu\n(mm)", TextWrapping = TextWrapping.Wrap, FontSize = 11 }, endSpacingBox } };
            var middleSpacingPanel = new StackPanel { Margin = new Thickness(0, 0, 5, 0), Children = { new TextBlock { Text = "Bước giữa\n(mm)", TextWrapping = TextWrapping.Wrap, FontSize = 11 }, middleSpacingBox } };
            var zoneLengthPanel = new StackPanel { Children = { new TextBlock { Text = "Vùng đầu\n(mm)", TextWrapping = TextWrapping.Wrap, FontSize = 11 }, zoneLengthBox } };
            endSpacingBox.Width = middleSpacingBox.Width = zoneLengthBox.Width = double.NaN;
            endSpacingBox.Margin = middleSpacingBox.Margin = zoneLengthBox.Margin = new Thickness(0, 3, 0, 3);
            Grid.SetColumn(endSpacingPanel, 0); zoneFields.Children.Add(endSpacingPanel);
            Grid.SetColumn(middleSpacingPanel, 1); zoneFields.Children.Add(middleSpacingPanel);
            Grid.SetColumn(zoneLengthPanel, 2); zoneFields.Children.Add(zoneLengthPanel);
            AddQuickCell(tieGrid, zoneFields, 2, 0, 1, 2);
            var uniformFields = new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(4, 8, 0, 0),
                Children = { new TextBlock { Text = "Bước đai đều (mm)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, tieSpacingBox }
            };
            AddQuickCell(tieGrid, uniformFields, 3, 0, 1, 2);
            var tieNoteText = new TextBlock
            {
                Text = "Giao dầm phụ: dầm chính dùng vùng b + 2h; dầm phụ dùng đoạn h/3. Bước theo vùng đầu đai, số lượng cần kiểm tra theo phản lực thiết kế.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Margin = new Thickness(2, 0, 2, 8)
            };
            tieNoteText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            var tieCard = Card(new StackPanel
            {
                Children = {
                    new TextBlock { Text = "Thép đai", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 6) },
                    tieNoteText,
                    tieGrid
                }
            }, new Thickness(10));
            var commonCard = Card(new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Thông số chung", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 8) },
                    CompactFormRows(new object[] { "Bảo vệ (mm)", coverBox, "Giữa lớp (mm)", layerGapBox })
                }
            }, new Thickness(12));
            Expander Step(string caption, UIElement content, bool expanded = false)
            {
                var exp = new Expander {
                    Header = caption, Content = content, IsExpanded = expanded,
                    Margin = new Thickness(4), Padding = new Thickness(4),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                exp.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ThemeBlueHeading");
                exp.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeCard");
                return exp;
            }
            mainBarPanel.Children.Add(commonCard);
            var mainStep = Step("1. Thép chủ", mainBarPanel, true);
            var additionalStep = Step("2. Thép tăng cường", additionalBarPanel);
            var tiesStep = Step("3. Thép đai", tieCard);
            var validationText = new TextBlock { Text = "Chưa kiểm tra dữ liệu nhập.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
            validationText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
            var validationStep = Step("4. Kiểm tra", validationText);
            var steps = new[] { mainStep, additionalStep, tiesStep, validationStep };
            foreach (var step in steps)
                step.Expanded += (sender, args) => {
                    if (!ReferenceEquals(args.OriginalSource, step)) return;
                    foreach (var other in steps) if (other != step) other.IsExpanded = false;
                };
            var leftTitle = new TextBlock { Text = "CẤU HÌNH CỐT THÉP",
                FontWeight = FontWeights.Bold, Margin = new Thickness(12) };
            leftTitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            var leftColumn = new StackPanel { Children = {
                leftTitle,
                mainStep, additionalStep, tiesStep, validationStep
            }};
            var leftScroll = new ScrollViewer { Content = leftColumn,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            leftScroll.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeWindow");

            var selectedDiagramHint = new TextBlock { Text = "Chọn thanh trên sơ đồ để sửa hoặc kéo đầu thanh.",
                TextWrapping = TextWrapping.Wrap, FontSize = 11, TextAlignment = TextAlignment.Center, Margin = new Thickness(4, 4, 4, 2) };
            selectedDiagramHint.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            var selectedBarInfoCard = Card(new StackPanel
            {
                Children =
                {
                    selectedBarTitle,
                    CompactFormRows(new object[]
                    {
                        "Đường kính", selectedTypeCombo,
                        "Số thanh", selectedCountCombo,
                        "Điểm bắt đầu (mm)", selectedStartBox,
                        "Điểm kết thúc (mm)", selectedEndBox,
                        "Móc trái", selectedLeftHookCombo,
                        "Móc phải", selectedRightHookCombo,
                        selectedHookDownLabel, selectedHookDownBox
                    }),
                    inlineDeleteAdditionalButton,
                    selectedDiagramHint
                }
            }, new Thickness(8));
            // Unified Revit Sheet + Interactive Review view:
            // Keeps beamCanvas directly interactive (individual bar click, handle drag,
            // pan/zoom, span badges) inside a Revit 2024 sheet/viewport frame.
            beamCanvas.Height = 380;

            Border MakeViewportCrop(UIElement inner)
            {
                var cropGrid = new Grid { ClipToBounds = true };
                cropGrid.Children.Add(inner);
                var dashedBorder = new Rectangle
                {
                    Stroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 4, 2 },
                    Opacity = 0.72,
                    IsHitTestVisible = false
                };
                cropGrid.Children.Add(dashedBorder);
                return new Border
                {
                    Child = cropGrid,
                    Margin = new Thickness(0, 0, 0, 4)
                };
            }

            StackPanel MakeViewportTitle(string number, string titleText, TextBlock subtitleBlock)
            {
                var badgeText = new TextBlock
                {
                    Text = number,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                badgeText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
                var badge = new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1.2),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = badgeText
                };
                badge.SetResourceReference(Border.BorderBrushProperty, "ThemeAccentBorder");
                badge.SetResourceReference(Border.BackgroundProperty, "ThemeCanvasBg");

                var heading = new TextBlock
                {
                    Text = titleText,
                    FontWeight = FontWeights.Bold,
                    FontSize = 11.5
                };
                heading.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
                var rule = new Border { Height = 1, Margin = new Thickness(0, 2, 0, 2) };
                rule.SetResourceReference(Border.BackgroundProperty, "ThemeStrong");
                var titleStack = new StackPanel { MinWidth = 220 };
                titleStack.Children.Add(heading);
                titleStack.Children.Add(rule);
                titleStack.Children.Add(subtitleBlock);

                var row = new DockPanel { Margin = new Thickness(2, 1, 2, 6) };
                DockPanel.SetDock(badge, Dock.Left);
                row.Children.Add(badge);
                row.Children.Add(titleStack);
                return new StackPanel { Children = { row } };
            }

            var elevationMetaText = new TextBlock
            {
                Text = "Tỷ lệ 1:25",
                FontSize = 10
            };
            elevationMetaText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");

            var sectionMetaText = new TextBlock
            {
                Text = "Tỷ lệ 1:15",
                FontSize = 10
            };
            sectionMetaText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");

            var sheetBreaklineText = new TextBlock
            {
                Text = "Breakline (project): —",
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            sheetBreaklineText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");

            var sectionScroll = new ScrollViewer
            {
                Content = sectionCanvas,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            var sheetBody = new StackPanel { Margin = new Thickness(10, 8, 10, 4) };
            sheetBody.Children.Add(MakeViewportCrop(beamCanvas));
            sheetBody.Children.Add(MakeViewportTitle("1", "MẶT CẮT DỌC DẦM", elevationMetaText));
            sheetBody.Children.Add(MakeViewportCrop(sectionScroll));
            sheetBody.Children.Add(MakeViewportTitle("2", "MẶT CẮT THEO VỊ TRÍ TRÊN DẦM", sectionMetaText));

            var titleBlockGrid = new Grid();
            titleBlockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleBlockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleBlockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleBlockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border MakeTitleCell(string caption, string value, bool accent = false)
            {
                var c = new TextBlock { Text = caption, FontSize = 8.5, FontWeight = FontWeights.SemiBold };
                c.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
                var v = new TextBlock { Text = value, FontSize = 10.5, FontWeight = FontWeights.Bold };
                v.SetResourceReference(TextBlock.ForegroundProperty, accent ? "ThemeBlueHeading" : "ThemeStrong");
                var b = new Border
                {
                    Padding = new Thickness(10, 5, 12, 5),
                    BorderThickness = new Thickness(0, 0, 1, 0),
                    Child = new StackPanel { Children = { c, v } }
                };
                b.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
                return b;
            }

            var cellBrand = MakeTitleCell("KSTRUCT", "REVIT 2024 SIM", true);
            var cellName = MakeTitleCell("TÊN BẢN VẼ", "THEP DAM");
            var cellMeta = MakeTitleCell("MÃ · TỶ LỆ", "KC-D01 · 1:25 / 1:15");
            var cellBreak = new Border { Padding = new Thickness(10, 5, 10, 5), Child = sheetBreaklineText };
            Grid.SetColumn(cellBrand, 0); titleBlockGrid.Children.Add(cellBrand);
            Grid.SetColumn(cellName, 1); titleBlockGrid.Children.Add(cellName);
            Grid.SetColumn(cellMeta, 2); titleBlockGrid.Children.Add(cellMeta);
            Grid.SetColumn(cellBreak, 3); titleBlockGrid.Children.Add(cellBreak);

            var sheetTitleBlock = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = titleBlockGrid
            };
            sheetTitleBlock.SetResourceReference(Border.BackgroundProperty, "ThemeSurface");
            sheetTitleBlock.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");

            var sheetDock = new DockPanel();
            DockPanel.SetDock(sheetTitleBlock, Dock.Bottom);
            sheetDock.Children.Add(sheetTitleBlock);
            sheetDock.Children.Add(sheetBody);

            var sheetFrame = new Border
            {
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(8),
                Child = sheetDock
            };
            sheetFrame.SetResourceReference(Border.BackgroundProperty, "ThemeCanvasBg");
            sheetFrame.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");

            var combinedScroll = new ScrollViewer
            {
                Content = sheetFrame,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            combinedScroll.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeWindow");
            var spanTools = new WrapPanel { Margin = new Thickness(4) };
            spanTools.Children.Add(fitAllButton); spanTools.Children.Add(spanSelector);
            spanTools.Children.Add(zoomOutButton); spanTools.Children.Add(zoomInButton);
            spanTools.Children.Add(fitSpanButton); spanTools.Children.Add(lockDiagramEdit);
            var breakLineChoices = new List<ProjectBreakLineItem>();
            if (defaults?.ProjectBreakLines?.Items != null && defaults.ProjectBreakLines.Items.Count > 0)
                breakLineChoices.AddRange(defaults.ProjectBreakLines.Items);
            else
                breakLineChoices.Add(new ProjectBreakLineItem { Label = "Mặc định (chưa nạp trong project)" });
            breakLineChoices.Add(new ProjectBreakLineItem { Label = "Không dùng" });
            var breakLineSelector = new ComboBox
            {
                ItemsSource = breakLineChoices,
                DisplayMemberPath = "Label",
                MinWidth = 175,
                MaxWidth = 260,
                Height = 26,
                Margin = new Thickness(4, 2, 4, 2),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Family Break Line có sẵn trong project Revit hiển thị tại vị trí giao nút cột."
            };
            int initialBreakIdx = 0;
            if (!string.IsNullOrWhiteSpace(defaults?.SelectedBreakLineLabel))
            {
                int found = breakLineChoices.FindIndex(c => string.Equals(c.Label, defaults.SelectedBreakLineLabel, StringComparison.OrdinalIgnoreCase));
                if (found >= 0) initialBreakIdx = found;
            }
            breakLineSelector.SelectedIndex = initialBreakIdx;
            var breaklineLabel = new TextBlock { Text = "Breakline:",
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) };
            breaklineLabel.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
            spanTools.Children.Add(breaklineLabel);
            spanTools.Children.Add(breakLineSelector);
            var layerTools = new DockPanel { Margin = new Thickness(8, 0, 8, 4) };
            var layerLabel = new TextBlock { Text = "Nhóm thép",
                VerticalAlignment = VerticalAlignment.Center };
            layerLabel.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
            layerTools.Children.Add(layerLabel);
            barLayerSelector.Width = double.NaN; barLayerSelector.MinWidth = 120;
            layerTools.Children.Add(barLayerSelector);
            var reviewHeading = new StackPanel { Margin = new Thickness(8, 4, 8, 5) };
            var reviewTitle = new TextBlock
            {
                Text = "Review mô phỏng Revit",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            };
            reviewTitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            var reviewSubtitle = new TextBlock
            {
                Text = "Mặt đứng và mặt cắt cập nhật theo cấu kiện dầm, thép đang chỉnh",
                FontSize = 10
            };
            reviewSubtitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            reviewHeading.Children.Add(reviewTitle);
            reviewHeading.Children.Add(reviewSubtitle);
            var previewHeader = new StackPanel { Children = { reviewHeading, spanTools, layerTools } };
            var previewGrid = new Grid { ClipToBounds = true };
            previewGrid.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeSurface");
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(previewHeader, 0); previewGrid.Children.Add(previewHeader);
            Grid.SetRow(combinedScroll, 1); previewGrid.Children.Add(combinedScroll);

            var inspectorHeader = new StackPanel { Margin = new Thickness(10, 10, 10, 6) };
            inspectorHeader.Children.Add(new Border { Height = 3, Background = Earth,
                CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 0, 0, 8) });
            var inspectorTitle = new TextBlock
            {
                Text = "THANH ĐANG CHỌN",
                FontSize = 15, FontWeight = FontWeights.Bold
            };
            inspectorTitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            inspectorHeader.Children.Add(inspectorTitle);
            var inspectorSubtitle = new TextBlock
            {
                Text = "Chọn hoặc kéo đầu thanh ở sơ đồ để cập nhật thông số.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            };
            inspectorSubtitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            inspectorHeader.Children.Add(inspectorSubtitle);
            var verificationSummary = new TextBlock {
                Text = "Chưa kiểm tra dữ liệu nhập.", TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6)
            };
            verificationSummary.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
            var verificationNote = new TextBlock {
                Text = "Shape, Hook và hình học Revit sẽ được xác nhận khi tạo. Kiểm tra dữ liệu nhập không thay thế kiểm tra thiết kế.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6)
            };
            verificationNote.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            var verificationDetails = new StackPanel { Children = {
                verificationSummary,
                verificationNote
            }};
            var verificationCard = Step("Kiểm tra nhanh", verificationDetails);
            var inspectorContent = new StackPanel { Children = {
                inspectorHeader, selectedBarInfoCard, verificationCard
            }};
            var inspectorScroll = new ScrollViewer {
                Content = inspectorContent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(4)
            };
            var main = new Grid();
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(268), MinWidth = 220 });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 360 });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(286), MinWidth = 230 });
            GridSplitter MakeSplitter(int column)
            {
                var splitter = new GridSplitter
                {
                    Width = 4,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    ResizeDirection = GridResizeDirection.Columns,
                    ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                    Cursor = Cursors.SizeWE,
                    ToolTip = "Kéo để điều chỉnh bề rộng khung vẽ"
                };
                splitter.SetResourceReference(WpfControl.BackgroundProperty, "ThemeBorder");
                Grid.SetColumn(splitter, column);
                return splitter;
            }
            Grid.SetColumn(leftScroll, 0); main.Children.Add(leftScroll);
            main.Children.Add(MakeSplitter(1));
            Grid.SetColumn(previewGrid, 2); main.Children.Add(previewGrid);
            main.Children.Add(MakeSplitter(3));
            Grid.SetColumn(inspectorScroll, 4); main.Children.Add(inspectorScroll);

            var footerPanel = new DockPanel { Margin = new Thickness(10, 6, 12, 6), LastChildFill = false };
            var footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = footerPanel };
            footer.SetResourceReference(Border.BackgroundProperty, "ThemeSurface");
            footer.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            var footerStatus = new TextBlock { Text = "Chọn nhóm thép hoặc kéo đầu thanh để chỉnh.", TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 12, 0) };
            footerStatus.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var closeButton = Button("Hủy", 78);
            var createButton = Button(settingsOnly ? "Lưu cài đặt" : "Tạo cốt thép", 138);
            var detailsButton = Button("Nâng cao…", 98);
            createButton.Background = Earth; createButton.Foreground = Brushes.White;
            createButton.BorderBrush = Earth; createButton.FontWeight = FontWeights.Bold;
            createButton.Height = 34;
            var undoButton = Button("Hoàn tác", 88);
            undoButton.IsEnabled = false;
            undoButton.ToolTip = "Hoàn tác thay đổi gần nhất trong cửa sổ cấu hình.";
            var checkButton = Button("Kiểm tra", 88);
            undoButton.Height = detailsButton.Height = checkButton.Height = closeButton.Height = 34;
            undoButton.Margin = detailsButton.Margin = checkButton.Margin = closeButton.Margin = new Thickness(3, 0, 3, 0);
            createButton.Margin = new Thickness(6, 0, 0, 0);
            actions.Children.Add(undoButton); actions.Children.Add(detailsButton);
            actions.Children.Add(checkButton); actions.Children.Add(closeButton); actions.Children.Add(createButton);
            DockPanel.SetDock(actions, Dock.Right); footerPanel.Children.Add(actions);
            // Reserve action space first; status yields on narrow windows.
            footerPanel.LastChildFill = true; footerPanel.Children.Add(footerStatus);
            var root = new DockPanel();
            root.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ThemeWindow");
            // Keep the header compact: the beam section description can be very long.
            subtitle.FontSize = 10;
            subtitle.MaxHeight = 14;
            subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
            var heading = new StackPanel { Children = { title, subtitle } };
            var themeSelector = new ComboBox
            {
                Name = "CboTheme",
                Width = 108,
                Height = 26,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Chuyển giao diện Sáng / Tối đồng bộ với công cụ Móng"
            };
            themeSelector.Items.Add("Sáng");
            themeSelector.Items.Add("Tối");
            themeSelector.SelectedIndex = isDark ? 1 : 0;
            var canvasDarkSelector = new CheckBox
            {
                Content = "Canvas Âm bản",
                IsChecked = isCanvasDark,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "Đổi nền vùng review, không đổi giao diện cửa sổ"
            };
            var titleRow = new DockPanel { Margin = new Thickness(12, 4, 12, 3) };
            var headerTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            headerTools.Children.Add(canvasDarkSelector);
            headerTools.Children.Add(themeSelector);
            DockPanel.SetDock(headerTools, Dock.Right);
            titleRow.Children.Add(headerTools);
            titleRow.Children.Add(heading);
            var titleBand = new Border { BorderThickness = new Thickness(0, 0, 0, 2), Child = titleRow };
            titleBand.SetResourceReference(Border.BackgroundProperty, "ThemeHeaderBg");
            titleBand.SetResourceReference(Border.BorderBrushProperty, "ThemeHeaderBorder");
            bool syncingCanvasTheme = false;
            themeSelector.SelectionChanged += (s, e) =>
            {
                isDark = themeSelector.SelectedIndex == 1;
                BeamUiTheme.ApplyPalette(window.Resources, isDark);
                isCanvasDark = isDark;
                syncingCanvasTheme = true;
                canvasDarkSelector.IsChecked = isCanvasDark;
                syncingCanvasTheme = false;
                applyCanvasTheme();
                BeamUiTheme.SaveIsDark(isDark);
                redraw?.Invoke();
            };
            canvasDarkSelector.Checked += (s, e) =>
            {
                if (syncingCanvasTheme) return;
                isCanvasDark = true;
                applyCanvasTheme();
                redraw?.Invoke();
            };
            canvasDarkSelector.Unchecked += (s, e) =>
            {
                if (syncingCanvasTheme) return;
                isCanvasDark = false;
                applyCanvasTheme();
                redraw?.Invoke();
            };
            DockPanel.SetDock(titleBand, Dock.Top); DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(titleBand); root.Children.Add(footer); root.Children.Add(main);
            // Open at 1.3× the previous half-screen size, so a 1920 × 1080 monitor
            // starts near 1248 × 676 (taskbar/work-area dependent);
            // the user can still enlarge it with the resize grip when more preview space is needed.
            window.Width = Math.Max(900, SystemParameters.WorkArea.Width * 0.65);
            window.Height = Math.Max(500, SystemParameters.WorkArea.Height * 0.65);
            window.MinWidth = Math.Min(900, SystemParameters.WorkArea.Width);
            window.MinHeight = Math.Min(500, SystemParameters.WorkArea.Height);
            window.Content = root; new WindowInteropHelper(window).Owner = owner;
            bool refreshingLayerChoices = false;
            refreshLayerChoices = () =>
            {
                var availableRows = quickRows.Where(r => !r.Optional || r.Count > 0).ToList();
                string activeKey = activePreviewRow.Key;
                refreshingLayerChoices = true;
                barLayerSelector.ItemsSource = availableRows;
                barLayerSelector.DisplayMemberPath = "Caption";
                int selected = availableRows.FindIndex(r => r.Key == activeKey);
                if (selected < 0) selected = availableRows.FindIndex(r => r.Key == "top");
                barLayerSelector.SelectedIndex = Math.Max(0, selected);
                activePreviewRow = barLayerSelector.SelectedItem as BarRow ?? availableRows[0];
                refreshingLayerChoices = false;
                syncSelectedBarEditor();
                CurrentGeometry(activePreviewRow);
            };
            double diagramZoom = 1, diagramOffsetX = 0, diagramOffsetY = 0;
            bool draggingStart = false, draggingEnd = false, panningDiagram = false;
            Point panStart = new Point();
            double panStartX = 0, panStartY = 0;
            void ApplyDiagramTransform()
            {
                beamCanvas.RenderTransform = new MatrixTransform(new Matrix(diagramZoom, 0, 0, diagramZoom, diagramOffsetX, diagramOffsetY));
            }
            void FitDiagram(bool selectedSpan)
            {
                double width = beamCanvas.ActualWidth, height = beamCanvas.ActualHeight;
                if (width < 100 || height < 100) return;
                if (!selectedSpan || highlightStartMm < 0 || highlightEndMm <= highlightStartMm)
                {
                    diagramZoom = 1; diagramOffsetX = 0; diagramOffsetY = 0; ApplyDiagramTransform(); return;
                }
                double left = 68, right = width - 68;
                double rangeWidth = (right - left) * (highlightEndMm - highlightStartMm) / Math.Max(1, beamLengthMm);
                diagramZoom = Math.Max(1, Math.Min(6, (width - 100) / Math.Max(1, rangeWidth)));
                double centerX = left + (highlightStartMm + highlightEndMm) * 0.5 / Math.Max(1, beamLengthMm) * (right - left);
                double centerY = Math.Max(100, height * 0.30) + Math.Max(64, Math.Min(104, height * 0.23)) * 0.5;
                diagramOffsetX = width * 0.5 - centerX * diagramZoom;
                diagramOffsetY = height * 0.48 - centerY * diagramZoom;
                ApplyDiagramTransform();
            }
            void ZoomDiagram(Point anchor, double factor)
            {
                double next = Math.Max(0.75, Math.Min(8, diagramZoom * factor));
                double ratio = next / diagramZoom;
                diagramOffsetX = anchor.X - (anchor.X - diagramOffsetX) * ratio;
                diagramOffsetY = anchor.Y - (anchor.Y - diagramOffsetY) * ratio;
                diagramZoom = next; ApplyDiagramTransform();
            }
            void ActiveBarHandles(out double startX, out double endX, out double y, out BarGeometry bar)
            {
                bar = CurrentGeometry(activePreviewRow);
                double width = Math.Max(300, beamCanvas.ActualWidth), height = Math.Max(360, beamCanvas.ActualHeight);
                double left = 68, right = width - 68, top = Math.Max(100, height * 0.30);
                double bodyHeight = Math.Max(64, Math.Min(104, height * 0.23));
                double bottom = top + bodyHeight;
                double scale = (right - left) / Math.Max(1, beamLengthMm);
                startX = left + Math.Max(0, Math.Min(beamLengthMm, bar.StartMm)) * scale;
                endX = left + Math.Max(0, Math.Min(beamLengthMm, bar.EndMm)) * scale;
                y = activePreviewRow.Key == "top" ? top + 21 :
                    activePreviewRow.Key == "top1" ? top + 36 :
                    activePreviewRow.Key == "top2" ? top + 49 :
                    activePreviewRow.Key == "bottom1" ? bottom - 35 :
                    activePreviewRow.Key == "bottom2" ? bottom - 48 : bottom - 20;
                if (activePreviewRow.Bars.Count > 1)
                    y += (activePreviewRow.SelectedBarIndex - (activePreviewRow.Bars.Count - 1) / 2.0) * 1.8;
            }
            bool TrySelectBarAt(Point point)
            {
                double width = Math.Max(300, beamCanvas.ActualWidth), height = Math.Max(360, beamCanvas.ActualHeight);
                double left = 68, right = width - 68, top = Math.Max(100, height * 0.30);
                double bodyHeight = Math.Max(64, Math.Min(104, height * 0.23)), bottom = top + bodyHeight;
                double scale = (right - left) / Math.Max(1, beamLengthMm);
                BarRow bestRow = null;
                int bestIndex = -1;
                double bestDistance = double.PositiveInfinity;
                foreach (BarRow row in quickRows.Where(r => r.Count > 0))
                {
                    double y = row.Key == "top" ? top + 21 :
                        row.Key == "top1" ? top + 36 :
                        row.Key == "top2" ? top + 49 :
                        row.Key == "bottom1" ? bottom - 35 :
                        row.Key == "bottom2" ? bottom - 48 : bottom - 20;
                    var bars = row.Bars.Take(12).ToList();
                    for (int i = 0; i < bars.Count; i++)
                    {
                        BarGeometry bar = bars[i];
                        double laneY = y + (i - (bars.Count - 1) / 2.0) * 1.8;
                        IEnumerable<Tuple<double, double>> ranges = row.Key == "top1" || row.Key == "top2" || row.Key == "bottom1" || row.Key == "bottom2"
                            ? previewSpans
                            : new[] { Tuple.Create(0.0, beamLengthMm) };
                        foreach (Tuple<double, double> range in ranges)
                        {
                            double start = Math.Max(bar.StartMm, range.Item1), end = Math.Min(bar.EndMm, range.Item2);
                            if (end <= start) continue;
                            double x1 = left + start * scale, x2 = left + end * scale;
                            double distance = Math.Abs(point.Y - laneY);
                            if (point.X >= x1 - 7 && point.X <= x2 + 7 && distance <= 11 && distance < bestDistance)
                            {
                                bestRow = row; bestIndex = i; bestDistance = distance;
                            }
                        }
                    }
                }
                if (bestRow == null) return false;
                activePreviewRow = bestRow;
                activePreviewRow.SelectedBarIndex = bestIndex;
                var availableRows = barLayerSelector.ItemsSource as IList<BarRow>;
                int layerIndex = availableRows?.ToList().FindIndex(r => r.Key == bestRow.Key) ?? -1;
                if (layerIndex >= 0 && barLayerSelector.SelectedIndex != layerIndex)
                    barLayerSelector.SelectedIndex = layerIndex;
                syncSelectedBarEditor();
                redraw?.Invoke();
                footerStatus.Text = activePreviewRow.Caption + " · thanh " + (bestIndex + 1) + " đang chọn.";
                return true;
            }
            Action recordHistory = () => { };
            bool restoringHistory = false;
            redraw = () =>
            {
                if (restoringHistory) return;
                bool zoned = zonedRadio.IsChecked == true;
                DrawQuickTies(uniformCanvas, zonedCanvas, zoned, Number(endSpacingBox.Text, 100), Number(middleSpacingBox.Text, 200), Number(zoneLengthBox.Text, 1000), Number(tieSpacingBox.Text, 150));
                zoneFields.IsEnabled = zoned; uniformFields.IsEnabled = !zoned;
                var selectedBreak = breakLineSelector.SelectedItem as ProjectBreakLineItem;
                bool showBreakLines = selectedBreak == null || !string.Equals(selectedBreak.Label, "Không dùng", StringComparison.OrdinalIgnoreCase);
                string breakLineFamilyLabel = selectedBreak != null && showBreakLines &&
                    !selectedBreak.Label.StartsWith("Mặc định", StringComparison.Ordinal) ? selectedBreak.Label : null;
                List<double[]> breakLineSegments = showBreakLines ? selectedBreak?.NormalizedSegments : null;
                DrawBeam(beamCanvas, rows, types, previewSupports, true, true, activePreviewRow, 1, beamLengthMm,
                    zoned, Number(tieSpacingBox.Text, 150), Number(endSpacingBox.Text, 100), Number(middleSpacingBox.Text, 200),
                    Number(zoneLengthBox.Text, 1000), highlightStartMm, highlightEndMm, beamWidthMm, beamHeightMm,
                    defaults?.StirrupSupportOffsetMm > 0 ? defaults.StirrupSupportOffsetMm : 50,
                    Number(coverBox.Text, defaults?.CoverMm > 0 ? defaults.CoverMm : 30),
                    defaults?.PreviewBeamSections, showBreakLines, breakLineSegments);
                // Both elevation and section gallery are recomputed from the same edited bar geometry.
                DrawAlignedSectionGallery(sectionCanvas, rows, beamCanvas.Tag as List<SectionMarker>,
                    beamLengthMm, beamWidthMm, beamHeightMm, defaults?.PreviewBeamSections, isCanvasDark,
                    zoned, Number(tieSpacingBox.Text, 150), Number(endSpacingBox.Text, 100),
                    Number(middleSpacingBox.Text, 200), Number(zoneLengthBox.Text, 1000), previewSupports);
                string tieSummary = tieRow?.Type != null
                    ? ShortType(tieRow.Type) + "@" + (zoned
                        ? Number(endSpacingBox.Text, 100).ToString("0") + "/" + Number(middleSpacingBox.Text, 200).ToString("0")
                        : Number(tieSpacingBox.Text, 150).ToString("0"))
                    : "Ø8";
                elevationMetaText.Text = "Tỷ lệ 1:25 · Đai: " + tieSummary +
                    (mainGirderCount > 0 ? " · Dầm chính gối: " + mainGirderCount : "") +
                    " · Dầm phụ giao: " + secondaryBeamCount +
                    " · Chọn trực tiếp thanh thép hoặc kéo đầu thanh để sửa";
                string breakStatus = !showBreakLines
                    ? "Tắt"
                    : !string.IsNullOrWhiteSpace(breakLineFamilyLabel) ? breakLineFamilyLabel : "Mặc định";
                sheetBreaklineText.Text = "Breakline (project): " + breakStatus;
                recordHistory();
            };
            breakLineSelector.SelectionChanged += (s, e) =>
            {
                if (defaults != null) defaults.SelectedBreakLineLabel = (breakLineSelector.SelectedItem as ProjectBreakLineItem)?.Label;
                redraw?.Invoke();
            };
            // Only redraw on meaningful width changes; labels and cuts share
            // the 68px beam margins and must respond to resizing together.
            beamCanvas.SizeChanged += (sender, args) =>
            {
                if (Math.Abs(args.NewSize.Width - args.PreviousSize.Width) > 1)
                    redraw?.Invoke();
            };
            sectionCanvas.SizeChanged += (sender, args) =>
            {
                if (Math.Abs(args.NewSize.Width - args.PreviousSize.Width) > 1)
                    redraw?.Invoke();
            };
            var deleteAdditionalButton = Button("Xóa nhóm gia cường đang chọn", 230);
            supportPanel.Children.Add(deleteAdditionalButton);
            Action deleteSelectedAdditional = () =>
            {
                if (!activePreviewRow.Optional || activePreviewRow.Key == "tie" || activePreviewRow.Key == "side") return;
                groupingHistory = true;
                deletedRanges.Add(RangeKey(activePreviewRow, CurrentGeometry(activePreviewRow)));
                if (activePreviewRow.HasMultipleIntervals && activePreviewRow.Bars.Count > 1)
                {
                    activePreviewRow.Bars.RemoveAt(Math.Max(0, Math.Min(activePreviewRow.SelectedBarIndex, activePreviewRow.Bars.Count - 1)));
                    activePreviewRow.SelectedBarIndex = 0;
                    CopyGeometry(activePreviewRow, activePreviewRow.Bars[0]);
                }
                else
                {
                    activePreviewRow.Count = 0;
                    activePreviewRow.Bars.Clear();
                    rowToggles[activePreviewRow.Key].IsChecked = false;
                    activePreviewRow = rows.First(row => row.Key == "top");
                }
                refreshLayerChoices();
                syncSelectedBarEditor();
                groupingHistory = false;
                redraw();
            };
            deleteAdditionalButton.Click += (s, e) => deleteSelectedAdditional();
            inlineDeleteAdditionalButton.Click += (s, e) => deleteSelectedAdditional();
            selectedTypeCombo.SelectionChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                RebarBarType type = (selectedTypeCombo.SelectedItem as BarChoice)?.Type;
                if (type == null) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow);
                bar.Type = activePreviewRow.Type = type; activePreviewRow.QuickTypeChanged = true;
                foreach (var member in activePreviewRow.Bars) member.Type = type;
                SyncQuickControls();
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedCountCombo.SelectionChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                activePreviewRow.Count = CountValue(selectedCountCombo);
                if (!activePreviewRow.HasMultipleIntervals) ResizeBarGeometries(activePreviewRow, activePreviewRow.Count);
                SyncQuickControls();
                CurrentGeometry(activePreviewRow); syncSelectedBarEditor(); redraw?.Invoke();
            };
            selectedStartBox.TextChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow);
                bar.StartMm = Math.Max(0, Math.Min(beamLengthMm - 25, Number(selectedStartBox.Text, bar.StartMm)));
                if (bar.StartMm >= bar.EndMm) bar.StartMm = Math.Max(0, bar.EndMm - 25);
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedEndBox.TextChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow);
                bar.EndMm = Math.Max(bar.StartMm + 25, Math.Min(beamLengthMm, Number(selectedEndBox.Text, bar.EndMm)));
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedLeftHookCombo.SelectionChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow); bar.StartHook = (selectedLeftHookCombo.SelectedItem as HookChoice)?.Type;
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedRightHookCombo.SelectionChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow); bar.EndHook = (selectedRightHookCombo.SelectedItem as HookChoice)?.Type;
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedLeftXBox.TextChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow); bar.LeftHookMm = Math.Max(0, Number(selectedLeftXBox.Text, bar.LeftHookMm));
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedRightXBox.TextChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow); bar.RightHookMm = Math.Max(0, Number(selectedRightXBox.Text, bar.RightHookMm));
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedPositionBox.TextChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow); bar.Position = Math.Max(0, Math.Min(4, Number(selectedPositionBox.Text, bar.Position)));
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            selectedHookDownBox.TextChanged += (s, e) =>
            {
                if (syncingBarEditor) return;
                BarGeometry bar = CurrentGeometry(activePreviewRow);
                double length = Math.Max(0, Number(selectedHookDownBox.Text, bar.HookDownMm));
                bar.HookDownMm = length;
                CopyGeometry(activePreviewRow, bar); redraw?.Invoke();
            };
            syncSelectedBarEditor();
            uniformRadio.Checked += (s, e) => redraw(); zonedRadio.Checked += (s, e) => redraw();
            tieCombo.SelectionChanged += (s, e) => { tieRow.Type = (tieCombo.SelectedItem as BarChoice)?.Type ?? tieRow.Type; redraw(); };
            spanSelector.SelectionChanged += (s, e) =>
            {
                int selected = spanSelector.SelectedIndex;
                if (selected <= 0)
                {
                    highlightStartMm = highlightEndMm = -1;
                    spanStatus.Text = "Đang xem toàn dầm · thông số thanh theo chiều dài dầm";
                }
                else
                {
                    Tuple<double, double> range = previewSpans[Math.Min(selected - 1, previewSpans.Count - 1)];
                    highlightStartMm = range.Item1; highlightEndMm = range.Item2;
                    spanStatus.Text = "Đang xem Nhịp " + selected + " · " + (range.Item2 - range.Item1).ToString("0") + " mm";
                }
                redraw?.Invoke(); FitDiagram(selected > 0);
                footerStatus.Text = spanStatus.Text + " · Kéo tay nắm thanh để chỉnh neo.";
            };
            barLayerSelector.SelectionChanged += (s, e) =>
            {
                if (refreshingLayerChoices) return;
                activePreviewRow = barLayerSelector.SelectedItem as BarRow ?? rows.First(r => r.Key == "top");
                CurrentGeometry(activePreviewRow);
                syncSelectedBarEditor();
                footerStatus.Text = activePreviewRow.Caption + " · kéo tay nắm hai đầu để chỉnh chiều dài.";
                redraw?.Invoke();
            };
            fitAllButton.Click += (s, e) => { spanSelector.SelectedIndex = 0; FitDiagram(false); };
            fitSpanButton.Click += (s, e) => FitDiagram(spanSelector.SelectedIndex > 0);
            zoomOutButton.Click += (s, e) => ZoomDiagram(new Point(beamCanvas.ActualWidth / 2, beamCanvas.ActualHeight / 2), 1.0 / 1.25);
            zoomInButton.Click += (s, e) => ZoomDiagram(new Point(beamCanvas.ActualWidth / 2, beamCanvas.ActualHeight / 2), 1.25);
            beamCanvas.PreviewMouseWheel += (s, e) =>
            {
                ZoomDiagram(e.GetPosition(beamCanvas), e.Delta > 0 ? 1.15 : 1.0 / 1.15);
                e.Handled = true;
            };
            beamCanvas.MouseLeftButtonDown += (s, e) =>
            {
                Point point = e.GetPosition(beamCanvas);
                Point badgePoint = point;
                if (beamCanvas.RenderTransform is MatrixTransform matrixTransform &&
                    Math.Abs(matrixTransform.Matrix.M11) > 1e-6 && Math.Abs(matrixTransform.Matrix.M11 - 1) > 1e-6)
                    badgePoint = matrixTransform.Inverse.Transform(point);
                if (badgePoint.Y >= 2 && badgePoint.Y <= 32)
                {
                    double width = Math.Max(300, beamCanvas.ActualWidth);
                    double mm = Math.Max(0, Math.Min(beamLengthMm,
                        (badgePoint.X - 68) / Math.Max(1, width - 136) * beamLengthMm));
                    int clickedSpan = previewSpans.FindIndex(span => mm >= span.Item1 && mm <= span.Item2);
                    if (clickedSpan >= 0)
                    {
                        spanSelector.SelectedIndex = clickedSpan + 1;
                        e.Handled = true;
                        return;
                    }
                }
                if (lockDiagramEdit.IsChecked == true)
                {
                    // A locked diagram is read-only but remains selectable and pannable.
                    if (TrySelectBarAt(point)) { e.Handled = true; return; }
                    if (diagramZoom > 1.05)
                    {
                        panningDiagram = true; panStart = point;
                        panStartX = diagramOffsetX; panStartY = diagramOffsetY;
                        beamCanvas.Cursor = Cursors.SizeAll; beamCanvas.CaptureMouse(); e.Handled = true;
                    }
                    return;
                }
                ActiveBarHandles(out double startX, out double endX, out double handleY, out BarGeometry selectedBar);
                if (activePreviewRow.Key != "top" && Math.Abs(point.X - startX) <= 15 && Math.Abs(point.Y - handleY) <= 8)
                {
                    draggingStart = true; beamCanvas.CaptureMouse(); e.Handled = true; return;
                }
                if (activePreviewRow.Key != "top" && Math.Abs(point.X - endX) <= 15 && Math.Abs(point.Y - handleY) <= 8)
                {
                    draggingEnd = true; beamCanvas.CaptureMouse(); e.Handled = true; return;
                }
                if (TrySelectBarAt(point)) { e.Handled = true; return; }
                if (diagramZoom > 1.05)
                {
                    panningDiagram = true; panStart = point; panStartX = diagramOffsetX; panStartY = diagramOffsetY;
                    beamCanvas.Cursor = Cursors.SizeAll; beamCanvas.CaptureMouse(); e.Handled = true;
                }
            };
            beamCanvas.MouseMove += (s, e) =>
            {
                Point point = e.GetPosition(beamCanvas);
                if (draggingStart || draggingEnd)
                {
                    ActiveBarHandles(out double oldStartX, out double oldEndX, out double handleY, out BarGeometry selectedBar);
                    double width = Math.Max(300, beamCanvas.ActualWidth), left = 68, right = width - 68;
                    double mm = Math.Max(0, Math.Min(beamLengthMm, (point.X - left) / Math.Max(1, right - left) * beamLengthMm));
                    if (draggingStart) selectedBar.StartMm = Math.Min(mm, selectedBar.EndMm - 25);
                    else selectedBar.EndMm = Math.Max(mm, selectedBar.StartMm + 25);
                    selectedBar.StartMm = Math.Max(0, selectedBar.StartMm);
                    selectedBar.EndMm = Math.Min(beamLengthMm, selectedBar.EndMm);
                    CopyGeometry(activePreviewRow, selectedBar);
                    syncSelectedBarEditor();
                    footerStatus.Text = activePreviewRow.Caption + " · đầu trái: " + selectedBar.StartMm.ToString("0") +
                        " mm · đầu phải: " + selectedBar.EndMm.ToString("0") + " mm · chiều dài: " +
                        (selectedBar.EndMm - selectedBar.StartMm).ToString("0") + " mm";
                    redraw?.Invoke(); e.Handled = true; return;
                }
                if (panningDiagram)
                {
                    diagramOffsetX = panStartX + point.X - panStart.X;
                    diagramOffsetY = panStartY + point.Y - panStart.Y;
                    ApplyDiagramTransform(); e.Handled = true;
                }
            };
            beamCanvas.MouseLeftButtonUp += (s, e) =>
            {
                draggingStart = draggingEnd = panningDiagram = false;
                beamCanvas.Cursor = Cursors.Hand;
                if (beamCanvas.IsMouseCaptured) beamCanvas.ReleaseMouseCapture();
            };
            beamCanvas.LostMouseCapture += (s, e) =>
            {
                // Prevent a stale drag when the user Alt-Tabs or a modal dialog opens.
                draggingStart = draggingEnd = panningDiagram = false;
                beamCanvas.Cursor = Cursors.Hand;
            };
            lockDiagramEdit.Checked += (s, e) =>
            {
                draggingStart = draggingEnd = false;
                if (beamCanvas.IsMouseCaptured) beamCanvas.ReleaseMouseCapture();
            };
            foreach (TextBox field in new[] { tieSpacingBox, zoneLengthBox, endSpacingBox, middleSpacingBox, coverBox, layerGapBox })
            { field.TextChanged += (s, e) => redraw(); }
            window.Loaded += (s, e) => { redraw(); FitDiagram(spanSelector.SelectedIndex > 0); };
            window.SizeChanged += (s, e) => { redraw(); ApplyDiagramTransform(); };
            closeButton.Click += (s, e) => window.DialogResult = false;
            var saveSelectionButton = Button("Lưu lựa chọn hiện tại", 200);
            saveSelectionButton.IsEnabled = saveCurrent != null;
            supportPanel.Children.Add(saveSelectionButton);
            saveSelectionButton.Click += (s, e) =>
            {
                if (!CheckInputs()) return;
                var current = QuickOptions(rows, defaults, coverBox, layerGapBox, tieSpacingBox, zoneLengthBox,
                    endSpacingBox, middleSpacingBox, zonedRadio.IsChecked == true);
                current.DeletedReinforcementRanges = deletedRanges.ToList();
                try { saveCurrent(current); footerStatus.Text = "Đã lưu lựa chọn và các nhóm còn lại cho lần vẽ kế tiếp."; }
                catch (Exception error) { MessageBox.Show(window, error.Message, "KStruct - Lưu lựa chọn"); }
            };
            createButton.Click += (s, e) =>
            {
                if (!CheckInputs()) return;
                quickResult = QuickOptions(rows, defaults, coverBox, layerGapBox, tieSpacingBox, zoneLengthBox, endSpacingBox, middleSpacingBox, zonedRadio.IsChecked == true);
                quickResult.DeletedReinforcementRanges = deletedRanges.ToList();
                foreach (var entry in supportInputs)
                {
                    var row = rows.First(r => r.Key == entry.Key);
                    if (useSupportSpanPreset) continue;
                    if (row.Count <= 0) continue;
                    string leftText = entry.Value.Item1.Text.Trim(), rightText = entry.Value.Item2.Text.Trim();
                    if (leftText.Length == 0 && rightText.Length == 0) continue;
                    if (!TryNumber(leftText, out double leftLength) || !TryNumber(rightText, out double rightLength) ||
                        leftLength < 0 || rightLength < 0 || leftLength + rightLength > beamLengthMm)
                    {
                        MessageBox.Show(window, "Nhập chiều dài cho cả hai gối. Tổng chiều dài không được vượt chiều dài dầm.", "KStruct - Thép dầm");
                        quickResult = null;
                        return;
                    }
                    quickResult.DetailedBars.RemoveAll(bar => bar.Key == row.Key);
                    foreach (var range in new[] { Tuple.Create(0.0, leftLength), Tuple.Create(beamLengthMm - rightLength, beamLengthMm) })
                        if (range.Item2 > range.Item1)
                            quickResult.DetailedBars.Add(new ReinforceStraightBeamsCommand.DetailedBarSpec
                            {
                                Key = row.Key, Count = row.Count, Type = row.Type, IsTop = true,
                                StartMm = range.Item1, EndMm = range.Item2, SectionPosition = row.Position
                            });
                    if (leftLength == 0 && rightLength == 0)
                    {
                        if (row.Key == "top1") quickResult.TopLayer2Count = 0;
                        else quickResult.TopLayer3Count = 0;
                    }
                }
                if (useSupportSpanPreset)
                {
                    quickResult.DetailedBars.RemoveAll(bar => bar.Key == "top1" || bar.Key == "bottom1");
                    AddSupportSpanPresetSpecs(quickResult, rows, previewSpans);
                }
                bool hasReinforcement = rows.Any(r => (r.Key == "top1" || r.Key == "top2" || r.Key == "bottom1" || r.Key == "bottom2") && r.Count > 0);
                if (hasReinforcement && quickResult.TcvnCutoffEnabled &&
                    (quickResult.TcvnConcreteRbtMpa <= 0 || quickResult.TcvnSteelRsMpa <= 0 || quickResult.TcvnBondEta1 <= 0 || quickResult.TcvnAreaRatio <= 0 || quickResult.TcvnAlpha <= 0))
                {
                    MessageBox.Show(window, "Thép gia cường sẽ được chia tại ranh giới nhịp. Để kéo dài neo TCVN, hãy vào Nâng cao > TCVN và nhập đủ thông số; hoặc tắt chế độ kéo dài neo TCVN.", "KStruct - Chia thép gia cường", MessageBoxButton.OK, MessageBoxImage.Warning);
                    quickResult = null;
                    return;
                }
                window.DialogResult = true;
            };
            Action<int, int> applySupportPreset = (supportDivisor, spanDivisor) =>
            {
                groupingHistory = true;
                foreach (string key in new[] { "top1", "bottom1" })
                {
                    BarRow row = rows.First(r => r.Key == key);
                    row.HasMultipleIntervals = true;
                    var toggle = rowToggles[key];
                    toggle.IsChecked = true;
                    row.Count = CountValue(quickCountCombos[key]);
                }
                useSupportSpanPreset = true;
                ApplySupportSpanPreset(rows, previewSpans, previewSupports, supportDivisor, spanDivisor);
                foreach (BarRow row in rows.Where(row => row.Key == "top1" || row.Key == "bottom1"))
                {
                    row.Bars.RemoveAll(bar => deletedRanges.Contains(RangeKey(row, bar)));
                    if (row.Bars.Count == 0) row.Count = 0;
                    else { row.SelectedBarIndex = 0; CopyGeometry(row, row.Bars[0]); }
                }
                refreshLayerChoices();
                syncSelectedBarEditor();
                groupingHistory = false;
                redraw?.Invoke();
                footerStatus.Text = "Đã bố trí gối 1/" + supportDivisor + " và nhịp 1/" + spanDivisor + ", giữ số thanh và đường kính đã chọn.";
            };
            supportSpanPresetButton.Click += (s, e) => applySupportPreset(4, 5);
            thirdQuarterPresetButton.Click += (s, e) => applySupportPreset(3, 4);
            detailsButton.Click += (s, e) =>
            {
                // Let users enter the detailed editor even while a quick-screen field is
                // temporarily invalid. Validate when they apply/create instead of blocking
                // navigation to the screen where those values can be corrected.
                var current = QuickOptions(rows, defaults, coverBox, layerGapBox, tieSpacingBox, zoneLengthBox, endSpacingBox, middleSpacingBox, zonedRadio.IsChecked == true);
                var detailed = Show(owner, types, hookTypes, current, settingsOnly, titleOverride);
                if (detailed != null) { quickResult = detailed; window.DialogResult = true; }
            };
            var historyInputs = new[] { coverBox, layerGapBox, tieSpacingBox, zoneLengthBox, endSpacingBox, middleSpacingBox };
            QuickEditorSnapshot Snapshot()
            {
                var snapshot = new QuickEditorSnapshot {
                    Rows = rows.Select(row => row.Clone()).ToList(),
                    Inputs = historyInputs.Select(field => field.Text).ToArray(),
                    Zoned = zonedRadio.IsChecked == true, Preset = useSupportSpanPreset,
                    Deleted = deletedRanges.ToList()
                };
                snapshot.ComputeSignature();
                return snapshot;
            }
            var history = new List<QuickEditorSnapshot> { Snapshot() };
            recordHistory = () => {
                if (restoringHistory || groupingHistory || draggingStart || draggingEnd) return;
                var snapshot = Snapshot();
                if (snapshot.Signature == history[history.Count - 1].Signature) return;
                history.Add(snapshot);
                if (history.Count > 100) history.RemoveAt(0);
                undoButton.IsEnabled = history.Count > 1;
                verificationSummary.Text = validationText.Text = "Dữ liệu đã thay đổi — bấm Kiểm tra.";
            };
            beamCanvas.MouseLeftButtonUp += (sender, args) => recordHistory();
            beamCanvas.LostMouseCapture += (sender, args) => recordHistory();
            undoButton.Click += (sender, args) => {
                if (history.Count < 2) return;
                history.RemoveAt(history.Count - 1);
                var snapshot = history[history.Count - 1];
                restoringHistory = syncingQuickControls = syncingBarEditor = true;
                try
                {
                    foreach (var row in rows) row.Restore(snapshot.Rows.First(saved => saved.Key == row.Key));
                    for (int index = 0; index < historyInputs.Length; index++)
                        historyInputs[index].Text = snapshot.Inputs[index];
                    zonedRadio.IsChecked = snapshot.Zoned; uniformRadio.IsChecked = !snapshot.Zoned;
                    useSupportSpanPreset = snapshot.Preset;
                    deletedRanges.Clear(); foreach (var key in snapshot.Deleted) deletedRanges.Add(key);
                    foreach (var entry in rowToggles) {
                        bool enabled = rows.First(row => row.Key == entry.Key).Count > 0;
                        entry.Value.IsChecked = enabled;
                        quickCountCombos[entry.Key].IsEnabled = enabled;
                    }
                    tieCombo.SelectedIndex = types.ToList().FindIndex(type => type.Id == tieRow.Type?.Id);
                    SyncQuickControls(); refreshLayerChoices(); syncSelectedBarEditor();
                }
                finally { restoringHistory = syncingQuickControls = syncingBarEditor = false; }
                redraw();
                undoButton.IsEnabled = history.Count > 1;
                verificationSummary.Text = validationText.Text = "Dữ liệu đã thay đổi — bấm Kiểm tra.";
                footerStatus.Text = "Đã hoàn tác thay đổi cấu hình.";
            };
            bool CheckInputs()
            {
                var errors = new List<string>();
                void Field(TextBox field, string name, double minimum, double maximum, bool inclusiveMinimum)
                {
                    // Match the "0.##" display rounding so an auto-filled beam length (e.g. 4601.6789 -> "4601.68") stays valid.
                    double effectiveMax = maximum < double.MaxValue
                        ? Math.Max(maximum, Math.Round(maximum, 2, MidpointRounding.AwayFromZero)) + 1e-6
                        : maximum;
                    bool good = TryNumber(field.Text, out double value) && !double.IsNaN(value) && !double.IsInfinity(value) &&
                        (inclusiveMinimum ? value >= minimum : value > minimum) && value <= effectiveMax;
                    if (good)
                        field.SetResourceReference(WpfControl.BorderBrushProperty, "ThemeInputBorder");
                    else
                        field.BorderBrush = isDark ? BeamUiTheme.Brush("#F87171") : Brushes.Firebrick;
                    if (!good) errors.Add(name + ": nhập số " + (inclusiveMinimum ? "≥ " : "> ") + minimum.ToString("0.##") +
                        (maximum < double.MaxValue ? " và ≤ " + maximum.ToString("0.##") : "") + " mm.");
                }
                Field(coverBox, "Lớp bảo vệ", 0, double.MaxValue, false);
                Field(layerGapBox, "Khoảng cách giữa lớp", 0, double.MaxValue, false);
                if (zonedRadio.IsChecked == true)
                {
                    Field(zoneLengthBox, "Chiều dài vùng đầu", 0, double.MaxValue, false);
                    Field(endSpacingBox, "Bước đai đầu", 0, double.MaxValue, false);
                    Field(middleSpacingBox, "Bước đai giữa", 0, double.MaxValue, false);
                }
                else Field(tieSpacingBox, "Bước đai", 0, double.MaxValue, false);
                Field(selectedStartBox, "Điểm bắt đầu", 0, beamLengthMm, true);
                Field(selectedEndBox, "Điểm kết thúc", 0, beamLengthMm, false);
                Field(selectedHookDownBox, "Móc xuống", 0, double.MaxValue, true);
                if (TryNumber(selectedStartBox.Text, out double start) && TryNumber(selectedEndBox.Text, out double end) && end <= start)
                    errors.Add("Điểm kết thúc phải lớn hơn điểm bắt đầu.");
                if (rows.Any(row => (row.Count > 0 || row.Key == "tie") && row.Type == null))
                    errors.Add("Chọn loại thép cho các nhóm đang bật và thép đai.");
                if (rows.First(row => row.Key == "top").Count < 1 || rows.First(row => row.Key == "bottom").Count < 1)
                    errors.Add("Thép chủ trên và dưới phải có ít nhất một thanh.");
                bool valid = errors.Count == 0;
                verificationSummary.Text = validationText.Text = valid
                    ? "Dữ liệu cơ bản hợp lệ: số thanh, loại thép, bảo vệ và bước đai. Chưa kiểm tra hình học Revit."
                    : string.Join("\n", errors);
                if (valid)
                {
                    var okBrush = isDark ? BeamUiTheme.Brush("#4ADE80") : BeamUiTheme.Brush("#15803D");
                    verificationSummary.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                    validationText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                    verificationCard.Header = "● Kiểm tra nhanh · Hợp lệ";
                    verificationCard.Foreground = okBrush;
                    validationStep.Header = "4. Kiểm tra · Hợp lệ";
                    validationStep.Foreground = okBrush;
                }
                else
                {
                    var errBrush = isDark ? BeamUiTheme.Brush("#F87171") : Brushes.Firebrick;
                    verificationSummary.Foreground = validationText.Foreground = errBrush;
                    verificationCard.Header = "● Kiểm tra nhanh · " + errors.Count + " lỗi";
                    verificationCard.Foreground = errBrush;
                    validationStep.Header = "4. Kiểm tra · " + errors.Count + " lỗi";
                    validationStep.Foreground = errBrush;
                }
                verificationCard.IsExpanded = true;
                footerStatus.Text = valid ? "Dữ liệu cơ bản hợp lệ · chưa kiểm tra trong Revit." : "Cần sửa dữ liệu trước khi tạo.";
                return valid;
            }
            checkButton.Click += (sender, args) => CheckInputs();
            foreach (var field in new[] { selectedStartBox, selectedEndBox, selectedHookDownBox })
                field.TextChanged += (sender, args) => {
                    if (syncingBarEditor || restoringHistory) return;
                    verificationSummary.Text = validationText.Text = "Dữ liệu đã thay đổi — bấm Kiểm tra.";
                    verificationSummary.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                    validationText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                    verificationCard.Header = "Kiểm tra nhanh";
                    verificationCard.SetResourceReference(WpfControl.ForegroundProperty, "ThemeBlueHeading");
                    validationStep.Header = "4. Kiểm tra";
                    validationStep.SetResourceReference(WpfControl.ForegroundProperty, "ThemeBlueHeading");
                };
            validationStep.Expanded += (sender, args) => {
                if (ReferenceEquals(args.OriginalSource, validationStep)) CheckInputs();
            };
            window.ShowDialog();
            return quickResult;
        }

        private static ReinforceStraightBeamsCommand.Options QuickOptions(List<BarRow> rows,
            ReinforceStraightBeamsCommand.Options defaults, TextBox cover, TextBox gap, TextBox tieSpacing,
            TextBox zoneLength, TextBox endSpacing, TextBox middleSpacing, bool zoned)
        {
            BarRow top = rows.First(r => r.Key == "top"), bottom = rows.First(r => r.Key == "bottom");
            BarRow top1 = rows.First(r => r.Key == "top1"), top2 = rows.First(r => r.Key == "top2");
            BarRow bottom1 = rows.First(r => r.Key == "bottom1"), bottom2 = rows.First(r => r.Key == "bottom2");
            return new ReinforceStraightBeamsCommand.Options
            {
                MainType = top.Type, TopType = top.Type, BottomType = bottom.Type,
                TopCount = top.Count, BottomCount = bottom.Count,
                TopLayer2Count = top1.Count, TopLayer2Type = top1.Type, TopLayer3Count = top2.Count, TopLayer3Type = top2.Type,
                BottomLayer2Count = bottom1.Count, BottomLayer2Type = bottom1.Type, BottomLayer3Count = bottom2.Count, BottomLayer3Type = bottom2.Type,
                SideBarCount = rows.First(r => r.Key == "side").Count, SideBarType = rows.First(r => r.Key == "side").Type,
                TieType = rows.First(r => r.Key == "tie").Type,
                CoverMm = Number(cover.Text, 30), LongitudinalLayerSpacingMm = Number(gap.Text, 30), TieSpacingMm = Number(tieSpacing.Text, 150),
                UseZonedTies = zoned, TieEndZoneLengthMm = Number(zoneLength.Text, 1000), TieEndSpacingMm = Number(endSpacing.Text, 100), TieMiddleSpacingMm = Number(middleSpacing.Text, 200),
                TopStartHook = defaults?.TopStartHook, TopEndHook = defaults?.TopEndHook, BottomStartHook = defaults?.BottomStartHook, BottomEndHook = defaults?.BottomEndHook,
                TieShape = defaults?.TieShape, TopBarShape = defaults?.TopBarShape, BottomBarShape = defaults?.BottomBarShape,
                TieStartHook = defaults?.TieStartHook, TieEndHook = defaults?.TieEndHook,
                TopLayer2Shape = defaults?.TopLayer2Shape, TopLayer3Shape = defaults?.TopLayer3Shape,
                BottomLayer2Shape = defaults?.BottomLayer2Shape, BottomLayer3Shape = defaults?.BottomLayer3Shape,
                SideBarShape = defaults?.SideBarShape,
                PreviewBeamLengthMm = defaults?.PreviewBeamLengthMm ?? 0, PreviewBeamWidthMm = defaults?.PreviewBeamWidthMm ?? 0,
                PreviewBeamHeightMm = defaults?.PreviewBeamHeightMm ?? 0, PreviewSupports = defaults?.PreviewSupports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>(),
                PreviewBeamSections = defaults?.PreviewBeamSections ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSection>(),
                RebarBeamSections = defaults?.RebarBeamSections ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSection>(),
                SelectedSecondaryBeamIds = defaults?.SelectedSecondaryBeamIds,
                DeletedReinforcementRanges = defaults?.DeletedReinforcementRanges ?? new List<string>(),
                ProjectBreakLines = defaults?.ProjectBreakLines,
                SelectedBreakLineLabel = defaults?.SelectedBreakLineLabel,
                DetailedBars = ToDetailedSpecs(rows, defaults?.TopStartHook, defaults?.TopEndHook, defaults?.BottomStartHook, defaults?.BottomEndHook, true),
                StirrupSupportOffsetMm = defaults?.StirrupSupportOffsetMm > 0 ? defaults.StirrupSupportOffsetMm : 50,
                    TcvnCutoffEnabled = defaults?.TcvnCutoffEnabled ?? true,
                    TcvnConcreteRbtMpa = defaults?.TcvnConcreteRbtMpa > 0 ? defaults.TcvnConcreteRbtMpa : 1.05,
                    TcvnSteelRsMpa = defaults?.TcvnSteelRsMpa > 0 ? defaults.TcvnSteelRsMpa : 350.0,
                    TcvnBondEta1 = defaults?.TcvnBondEta1 > 0 ? defaults.TcvnBondEta1 : 2.5,
                    TcvnAreaRatio = defaults?.TcvnAreaRatio > 0 ? defaults.TcvnAreaRatio : 1.0,
                    TcvnAlpha = defaults?.TcvnAlpha > 0 ? defaults.TcvnAlpha : 1.0,
                SideBarMinimumHeightMm = defaults?.SideBarMinimumHeightMm > 0 ? defaults.SideBarMinimumHeightMm : 700,
                SideBarSpacingMm = defaults?.SideBarSpacingMm > 0 ? defaults.SideBarSpacingMm : 400,
                SideBarAnchorageMm = defaults?.SideBarAnchorageMm > 0 ? defaults.SideBarAnchorageMm : 100
            };
        }

        private static void AddQuickCell(Grid grid, UIElement element, int row, int column, int rowSpan = 1, int columnSpan = 1)
        {
            Grid.SetRow(element, row); Grid.SetColumn(element, column);
            if (rowSpan > 1) Grid.SetRowSpan(element, rowSpan);
            if (columnSpan > 1) Grid.SetColumnSpan(element, columnSpan);
            grid.Children.Add(element);
        }

        // The elevation's section-marker stations (stored in beamCanvas.Tag)
        // are the single source of truth for gallery position and naming.
        // Unlike the old fixed 350px card grid, a section is centered directly
        // beneath its corresponding marker on the common elevation scale.
        // True WPF 3D geometry, projected from the same editable BarRow / BarGeometry
        // ranges as the elevation and section preview. No fake screenshot or bitmap.
        private static void RenderBeamGeometry3D(System.Windows.Controls.Viewport3D viewport,
            IList<BarRow> rows, double lengthMm, double widthMm, double heightMm,
            double coverMm, BarRow selectedRow)
        {
            viewport.Children.Clear();
            if (lengthMm <= 0 || widthMm <= 0 || heightMm <= 0) return;
            var group = new System.Windows.Media.Media3D.Model3DGroup();
            group.Children.Add(new System.Windows.Media.Media3D.AmbientLight(
                System.Windows.Media.Color.FromRgb(180, 185, 190)));
            group.Children.Add(new System.Windows.Media.Media3D.DirectionalLight(
                System.Windows.Media.Colors.White,
                new System.Windows.Media.Media3D.Vector3D(-1, -2, -3)));
            double scale = 5.0 / lengthMm;
            double halfW = widthMm * scale / 2.0;
            double halfH = heightMm * scale / 2.0;
            double inset = Math.Max(0, Math.Min(coverMm * scale, Math.Min(halfW, halfH) * 0.7));
            var upper = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(229, 57, 53));
            var lower = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(40, 85, 217));
            var other = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(155, 77, 219));
            var selected = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 166, 38));
            foreach (var row in rows)
            {
                if (row == null || row.Count <= 0 || row.Key == "tie") continue;
                var bars = row.Bars != null && row.Bars.Count > 0 ? row.Bars :
                    new List<BarGeometry> { new BarGeometry { StartMm = row.StartMm, EndMm = row.EndMm } };
                foreach (var bar in bars)
                {
                    double x0 = (Math.Max(0, Math.Min(lengthMm, bar.StartMm)) / lengthMm - 0.5) * 5.0;
                    double x1 = (Math.Max(0, Math.Min(lengthMm, bar.EndMm)) / lengthMm - 0.5) * 5.0;
                    if (x1 <= x0) continue;
                    double z = row.Key.StartsWith("top", StringComparison.OrdinalIgnoreCase) ?
                        halfH - inset : row.Key.StartsWith("bottom", StringComparison.OrdinalIgnoreCase) ?
                        -halfH + inset : 0;
                    int count = Math.Max(1, Math.Min(row.Count, 24));
                    for (int i = 0; i < count; i++)
                    {
                        double y = count == 1 ? 0 : (-halfW + inset) +
                            i * (2 * Math.Max(0, halfW - inset) / (count - 1));
                        var brush = ReferenceEquals(row, selectedRow) ? selected :
                            row.Key.StartsWith("top", StringComparison.OrdinalIgnoreCase) ? upper :
                            row.Key.StartsWith("bottom", StringComparison.OrdinalIgnoreCase) ? lower : other;
                        AddPreviewRod3D(group, x0, x1, y, z, Math.Max(0.009, Math.Min(0.026, widthMm * scale * 0.035)), brush);
                    }
                }
            }
            // Stirrup loops are generated from the same beam dimensions and cover.
            // Spacing here is a schematic default until the zone-specific spacing
            // configuration is passed through to this preview renderer.
            var tieRow = rows.FirstOrDefault(r => r != null && r.Key == "tie");
            if (tieRow != null && tieRow.Count > 0)
            {
                double spacingMm = 200.0;
                int loops = Math.Min(160, Math.Max(1, (int)Math.Floor(lengthMm / spacingMm) + 1));
                double yy = Math.Max(0.01, halfW - inset);
                double zz = Math.Max(0.01, halfH - inset);
                var tieBrush = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(48, 136, 124));
                for (int i = 0; i < loops; i++)
                {
                    double x = (Math.Min(lengthMm, i * spacingMm) / lengthMm - 0.5) * 5.0;
                    var p0 = new System.Windows.Media.Media3D.Point3D(x, -yy, -zz);
                    var p1 = new System.Windows.Media.Media3D.Point3D(x, yy, -zz);
                    var p2 = new System.Windows.Media.Media3D.Point3D(x, yy, zz);
                    var p3 = new System.Windows.Media.Media3D.Point3D(x, -yy, zz);
                    AddPreviewSegment3D(group, p0, p1, 0.009, tieBrush);
                    AddPreviewSegment3D(group, p1, p2, 0.009, tieBrush);
                    AddPreviewSegment3D(group, p2, p3, 0.009, tieBrush);
                    AddPreviewSegment3D(group, p3, p0, 0.009, tieBrush);
                }
            }
            viewport.Children.Add(new System.Windows.Media.Media3D.ModelVisual3D { Content = group });
        }

        private static void AddPreviewSegment3D(System.Windows.Media.Media3D.Model3DGroup group,
            System.Windows.Media.Media3D.Point3D start, System.Windows.Media.Media3D.Point3D end,
            double radius, System.Windows.Media.Brush brush)
        {
            var direction = end - start;
            if (direction.Length < 0.00001) return;
            direction.Normalize();
            var reference = Math.Abs(direction.Z) > 0.9 ?
                new System.Windows.Media.Media3D.Vector3D(0, 1, 0) :
                new System.Windows.Media.Media3D.Vector3D(0, 0, 1);
            var u = System.Windows.Media.Media3D.Vector3D.CrossProduct(direction, reference);
            u.Normalize();
            var v = System.Windows.Media.Media3D.Vector3D.CrossProduct(direction, u);
            v.Normalize();
            var mesh = new System.Windows.Media.Media3D.MeshGeometry3D();
            const int sides = 8;
            for (int i = 0; i < sides; i++)
            {
                double a = 2 * Math.PI * i / sides;
                var radial = radius * (Math.Cos(a) * u + Math.Sin(a) * v);
                mesh.Positions.Add(start + radial);
                mesh.Positions.Add(end + radial);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = 2 * i, b = 2 * ((i + 1) % sides);
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(a + 1);
                mesh.TriangleIndices.Add(a + 1); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(b + 1);
            }
            var material = new System.Windows.Media.Media3D.DiffuseMaterial(brush);
            group.Children.Add(new System.Windows.Media.Media3D.GeometryModel3D(mesh, material) { BackMaterial = material });
        }

        private static void AddPreviewRod3D(System.Windows.Media.Media3D.Model3DGroup group,
            double x0, double x1, double y, double z, double radius, System.Windows.Media.Brush brush)
        {
            var mesh = new System.Windows.Media.Media3D.MeshGeometry3D();
            const int segments = 8;
            for (int i = 0; i < segments; i++)
            {
                double angle = i * 2 * Math.PI / segments;
                double yy = y + radius * Math.Cos(angle), zz = z + radius * Math.Sin(angle);
                mesh.Positions.Add(new System.Windows.Media.Media3D.Point3D(x0, yy, zz));
                mesh.Positions.Add(new System.Windows.Media.Media3D.Point3D(x1, yy, zz));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = 2 * i, b = 2 * ((i + 1) % segments);
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(a + 1);
                mesh.TriangleIndices.Add(a + 1); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(b + 1);
            }
            var material = new System.Windows.Media.Media3D.DiffuseMaterial(brush);
            group.Children.Add(new System.Windows.Media.Media3D.GeometryModel3D(mesh, material) { BackMaterial = material });
        }

        private static void DrawAlignedSectionGallery(Canvas canvas, IList<BarRow> rows,
            IList<SectionMarker> stations, double beamLengthMm, double widthMm, double heightMm,
            IList<ReinforceStraightBeamsCommand.BeamPreviewSection> beamSections = null, bool isDark = false,
            bool useZonedTies = false, double tieSpacingMm = 150, double tieEndSpacingMm = 100,
            double tieMiddleSpacingMm = 200, double tieEndZoneLengthMm = 1000,
            IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> supports = null)
        {
            canvas.Children.Clear();
            var cardBg = isDark ? new SolidColorBrush(Color.FromRgb(31, 41, 55)) : Ivory;
            var cardStroke = isDark ? new SolidColorBrush(Color.FromRgb(71, 85, 105)) : BorderBrush;
            var headingBrush = isDark ? new SolidColorBrush(Color.FromRgb(147, 197, 253)) : Blue;
            var coordBrush = isDark ? new SolidColorBrush(Color.FromRgb(245, 158, 11)) : Earth;
            var topNoteBrush = isDark ? new SolidColorBrush(Color.FromRgb(96, 165, 250)) : Blue;
            var bottomNoteBrush = isDark ? new SolidColorBrush(Color.FromRgb(251, 146, 60)) : Teal;
            var primarySupports = (supports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>())
                .Where(s => s != null && (s.Kind == "Cột giao" || s.Kind == "Móng giao" || s.Kind == "Dầm chính gối")).ToList();
            var cuts = (stations ?? new List<SectionMarker>()).Where(x =>
                x != null && !double.IsNaN(x.Station) && !double.IsInfinity(x.Station) &&
                x.Station >= 0 && x.Station <= beamLengthMm).ToList();
            double canvasWidth = Math.Max(300, (canvas.Parent as ScrollViewer)?.ViewportWidth ?? canvas.ActualWidth);
            if (cuts.Count == 0)
            {
                canvas.Height = 60;
                AddCanvasText(canvas, "Chưa có mặt cắt khác nhau trong phạm vi dầm.", 16, 18, headingBrush, 12);
                return;
            }
            var sectionGroups = cuts.GroupBy(marker => marker.Label, StringComparer.Ordinal)
                .Select(group => new {
                    Marker = group.First(),
                    Stations = group.Select(marker => marker.Station).OrderBy(value => value).ToList()
                }).ToList();
            // Independent horizontal gallery: cards follow their section order,
            // not the X coordinates of cutting stations in the beam elevation.
            const double cardWidth = 144;
            const double cardHeight = 218;
            const double gap = 10;
            const double margin = 10;
            double requiredWidth = 2 * margin + sectionGroups.Count * cardWidth + Math.Max(0, sectionGroups.Count - 1) * gap;
            canvas.Width = Math.Max(canvasWidth, requiredWidth);
            for (int i = 0; i < sectionGroups.Count; i++)
            {
                var group = sectionGroups[i];
                double station = group.Stations[0];
                double x = margin + i * (cardWidth + gap);
                double y = 8;
                bool nearSupport = primarySupports.Any(s =>
                    station >= s.StartMm - Math.Max(250, tieEndZoneLengthMm) &&
                    station <= s.EndMm + Math.Max(250, tieEndZoneLengthMm));
                double activeSpacing = useZonedTies
                    ? (nearSupport ? tieEndSpacingMm : tieMiddleSpacingMm)
                    : tieSpacingMm;
                var actual = (beamSections ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSection>())
                    .FirstOrDefault(section => section != null && station >= section.StartMm && station <= section.EndMm);
                double sectionWidth = actual?.WidthMm > 0 ? actual.WidthMm : widthMm;
                double sectionHeight = actual?.HeightMm > 0 ? actual.HeightMm : heightMm;
                var profile = new List<BarRow>();
                foreach (BarRow row in rows)
                {
                    var crossing = row.Bars.Where(bar => bar.StartMm <= station && bar.EndMm >= station).ToList();
                    int count = row.Key == "tie" || row.Key == "side" ? row.Count :
                        row.HasMultipleIntervals ? (crossing.Count > 0 ? row.Count : 0) : crossing.Count;
                    profile.Add(new BarRow { Key = row.Key, Caption = row.Caption, Count = count,
                        Type = crossing.FirstOrDefault()?.Type ?? row.Type });
                }
                // Keep labels at their native readable size; overflow scrolls in the gallery.
                var cardContent = new Canvas { Width = cardWidth, Height = cardHeight, Background = Brushes.Transparent };
                cardContent.Children.Add(new Rectangle { Width = cardWidth - 2, Height = cardHeight - 2,
                    RadiusX = 8, RadiusY = 8, Stroke = cardStroke, StrokeThickness = 1,
                    Fill = cardBg });
                AddCanvasText(cardContent, group.Marker.Label, 11, 7, headingBrush, 11.5);
                var zoneBadge = new Border
                {
                    Padding = new Thickness(5, 1, 5, 1),
                    CornerRadius = new CornerRadius(3),
                    Background = nearSupport
                        ? (isDark ? new SolidColorBrush(Color.FromRgb(69, 26, 3)) : new SolidColorBrush(Color.FromRgb(254, 243, 199)))
                        : (isDark ? new SolidColorBrush(Color.FromRgb(30, 58, 138)) : new SolidColorBrush(Color.FromRgb(239, 246, 255))),
                    Child = new TextBlock
                    {
                        Text = nearSupport ? "GỐI" : "NHỊP",
                        FontSize = 8,
                        FontWeight = FontWeights.Bold,
                        Foreground = nearSupport ? coordBrush : headingBrush
                    }
                };
                Canvas.SetRight(zoneBadge, 9); Canvas.SetTop(zoneBadge, 7);
                cardContent.Children.Add(zoneBadge);
                AddCanvasText(cardContent, "X = " + string.Join(" / ", group.Stations.Select(value => value.ToString("0"))) + " mm",
                    11, 22, coordBrush, 8.5);
                var sectionDiagram = new Canvas { Width = 86, Height = 104, Background = Brushes.Transparent };
                DrawQuickSection(sectionDiagram, profile, sectionWidth, sectionHeight, isDark);
                Canvas.SetLeft(sectionDiagram, (cardWidth - 86) * 0.5); Canvas.SetTop(sectionDiagram, 33);
                cardContent.Children.Add(sectionDiagram);
                AddCanvasText(cardContent, sectionWidth.ToString("0") + " × " +
                    sectionHeight.ToString("0") + " mm", 11, 141, headingBrush, 9.5);
                cardContent.Children.Add(new Line { X1 = 11, X2 = cardWidth - 11, Y1 = 157, Y2 = 157,
                    Stroke = cardStroke, StrokeThickness = 0.7 });
                int reviewTag = 1;
                var noteRows = profile.Where(item => item.Key == "tie"
                        ? item.Type != null
                        : item.Count > 0 && item.Key != "side")
                    .OrderBy(item => item.Key == "top" ? 0 : item.Key.StartsWith("bottom") ? 1 : item.Key == "tie" ? 2 : 3)
                    .Take(4);
                foreach (BarRow row in noteRows)
                {
                    string reviewText = row.Key == "tie"
                        ? reviewTag + ": Đai " + ShortType(row.Type) + "@" + activeSpacing.ToString("0")
                        : reviewTag + ": " + row.Count + ShortType(row.Type);
                    AddCanvasText(cardContent, reviewText, 11, 162 + (reviewTag - 1) * 13,
                        row.Key.StartsWith("bottom") ? bottomNoteBrush : topNoteBrush, 8.5);
                    reviewTag++;
                }
                var card = new Viewbox { Width = cardWidth, Height = cardHeight,
                    Stretch = Stretch.Uniform, Child = cardContent };
                Canvas.SetLeft(card, x); Canvas.SetTop(card, y); canvas.Children.Add(card);
            }
            canvas.Height = cardHeight + 16;
        }

        private static void DrawSectionGallery(Canvas canvas, IList<BarRow> rows, IList<double> stations,
            double widthMm, double heightMm, IList<ReinforceStraightBeamsCommand.BeamPreviewSection> beamSections = null)
        {
            canvas.Children.Clear();
            if (stations == null || stations.Count == 0) return;
            int columns = Math.Max(1, (int)(Math.Max(360, canvas.ActualWidth) / 360));
            canvas.Height = Math.Ceiling(stations.Count / (double)columns) * 390;
            for (int index = 0; index < stations.Count; index++)
            {
                double station = stations[index];
                var actualSection = (beamSections ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSection>())
                    .FirstOrDefault(section => station >= section.StartMm && station <= section.EndMm)
                    ?? beamSections?.OrderBy(section => Math.Abs((section.StartMm + section.EndMm) / 2 - station)).FirstOrDefault();
                double sectionWidthMm = actualSection?.WidthMm > 0 ? actualSection.WidthMm : widthMm;
                double sectionHeightMm = actualSection?.HeightMm > 0 ? actualSection.HeightMm : heightMm;
                var profile = new List<BarRow>();
                foreach (BarRow row in rows)
                {
                    var crossing = row.Bars.Where(bar => bar.StartMm <= station && bar.EndMm >= station).ToList();
                    int count = row.Key == "tie" || row.Key == "side" ? row.Count :
                        row.HasMultipleIntervals ? (crossing.Count > 0 ? row.Count : 0) : crossing.Count;
                    profile.Add(new BarRow { Key = row.Key, Caption = row.Caption, Count = count,
                        Type = crossing.FirstOrDefault()?.Type ?? row.Type });
                }
                var diagram = new Canvas { Width = 170, Height = 280, Background = Brushes.White };
                DrawQuickSection(diagram, profile, sectionWidthMm, sectionHeightMm);
                var card = new Canvas { Width = 350, Height = 380, Background = Brushes.White };
                Canvas.SetTop(diagram, 40); Canvas.SetLeft(diagram, 15); card.Children.Add(diagram);
                AddCanvasText(card, actualSection?.Label ?? "MẶT CẮT " + (index + 1) + "-" + (index + 1), 28, 8, Blue, 12);
                AddCanvasText(card, "Vị trí " + station.ToString("0") + " mm", 28, 26, Brushes.SlateGray, 10);
                DrawDimension(card, 54, 146, 342, sectionWidthMm.ToString("0") + " mm", 0);
                DrawVerticalDimension(card, 35, 49, 311, sectionHeightMm.ToString("0") + " mm");
                int tagIndex = 0;
                foreach (BarRow row in profile.Where(row => row.Count > 0))
                {
                    string label = row.Key == "tie" ? "Đai " + ShortType(row.Type) :
                        row.Caption + " · " + row.Count + ShortType(row.Type);
                    AddCanvasText(card, label, 180, 55 + tagIndex * 35, row.Key.StartsWith("top") ? Blue : Teal, 10);
                    card.Children.Add(new Line { X1 = 146, X2 = 177, Y1 = 65 + tagIndex * 35,
                        Y2 = 65 + tagIndex * 35, Stroke = Brushes.SlateGray, StrokeThickness = 0.7 });
                    tagIndex++;
                }
                Canvas.SetLeft(card, (index % columns) * 360);
                Canvas.SetTop(card, (index / columns) * 390);
                canvas.Children.Add(card);
            }
        }

        private static void RenderRevitSimulation(Canvas canvas, IList<BarRow> rows,
            IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> supports, BarRow activeRow,
            double beamLengthMm, double beamWidthMm, double beamHeightMm, double coverMm,
            bool useZonedTies, double tieSpacingMm, double tieEndSpacingMm, double tieMiddleSpacingMm,
            double tieEndZoneLengthMm, double stirrupSupportOffsetMm,
            bool showBreakLines = true, string breakLineFamilyLabel = null, List<double[]> breakLineSegments = null, bool isDark = false)
        {
            if (canvas == null || rows == null) return;
            var tieRow = rows.FirstOrDefault(r => r.Key == "tie");
            var simInput = new BeamRebarSimulationInput
            {
                SheetNumber = "KC-D01",
                SheetName = "THEP DAM",
                IsDark = isDark,
                BeamLengthMm = beamLengthMm,
                BeamWidthMm = beamWidthMm,
                BeamHeightMm = beamHeightMm,
                CoverMm = coverMm,
                UseZonedTies = useZonedTies,
                TieSpacingMm = tieSpacingMm,
                TieEndSpacingMm = tieEndSpacingMm,
                TieMiddleSpacingMm = tieMiddleSpacingMm,
                TieEndZoneLengthMm = tieEndZoneLengthMm,
                StirrupSupportOffsetMm = stirrupSupportOffsetMm,
                TieLabel = tieRow != null ? ShortType(tieRow.Type) : "Ø8",
                ActiveGroupKey = activeRow?.Key,
                ShowColumnBreakLines = showBreakLines,
                BreakLineFamilyLabel = breakLineFamilyLabel,
                BreakLineSegments = breakLineSegments,
                Supports = (supports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>())
                    .Where(s => s != null)
                    .Select(s => new BeamRebarSimSupport
                    {
                        StartMm = s.StartMm,
                        EndMm = s.EndMm,
                        WidthMm = s.WidthMm,
                        HeightMm = s.HeightMm,
                        Kind = s.Kind,
                        Label = s.Label,
                        AxisLabel = s.AxisLabel
                    }).ToList(),
                Bars = new List<BeamRebarSimBar>()
            };

            foreach (BarRow row in rows)
            {
                if (row == null || row.Count <= 0 || row.Key == "tie") continue;
                bool isSide = row.Key == "side";
                bool isTop = row.Key.StartsWith("top", StringComparison.Ordinal);
                int layerIndex = row.Key == "top" || row.Key == "bottom" ? 0
                    : row.Key == "top1" || row.Key == "bottom1" ? 1
                    : row.Key == "top2" || row.Key == "bottom2" ? 2 : 0;

                if (row.HasMultipleIntervals && row.Bars != null && row.Bars.Count > 0)
                {
                    foreach (BarGeometry seg in row.Bars)
                    {
                        if (seg == null || seg.EndMm <= seg.StartMm) continue;
                        simInput.Bars.Add(new BeamRebarSimBar
                        {
                            Key = row.Key,
                            Caption = row.Caption,
                            BarLabel = ShortType(seg.Type ?? row.Type),
                            Count = row.Count,
                            IsTop = isTop,
                            IsSide = isSide,
                            LayerIndex = layerIndex,
                            StartMm = seg.StartMm,
                            EndMm = seg.EndMm,
                            HookDownMm = seg.HookDownMm
                        });
                    }
                }
                else
                {
                    BarGeometry g = CurrentGeometry(row);
                    simInput.Bars.Add(new BeamRebarSimBar
                    {
                        Key = row.Key,
                        Caption = row.Caption,
                        BarLabel = ShortType(g?.Type ?? row.Type),
                        Count = row.Count,
                        IsTop = isTop,
                        IsSide = isSide,
                        LayerIndex = layerIndex,
                        StartMm = g != null ? g.StartMm : row.StartMm,
                        EndMm = g != null ? g.EndMm : row.EndMm,
                        HookDownMm = g != null ? g.HookDownMm : row.HookDownMm
                    });
                }
            }

            RevitBeamRebarSimulationRenderer.Render(canvas, simInput);
        }

        private static void DrawQuickSection(Canvas canvas, IList<BarRow> rows, double widthMm = 200, double heightMm = 400, bool isDark = false)
        {
            canvas.Children.Clear();
            double h = Math.Max(110, double.IsNaN(canvas.Height) ? canvas.ActualHeight : canvas.Height);
            double w = Math.Max(96, double.IsNaN(canvas.Width) ? canvas.ActualWidth : canvas.Width);
            double ratio = Math.Max(0.2, Math.Min(3.0, widthMm / Math.Max(1, heightMm)));
            double bh = h - 18, bw = Math.Min(w - 36, bh * ratio);
            double x = (w - bw) / 2.0, y = 9;
            var concreteFill = isDark ? new SolidColorBrush(Color.FromRgb(42, 55, 74)) : new SolidColorBrush(Color.FromRgb(235, 241, 247));
            var outerStroke = isDark ? new SolidColorBrush(Color.FromRgb(245, 158, 11)) : new SolidColorBrush(Color.FromRgb(211, 139, 36));
            var tieStroke = isDark ? new SolidColorBrush(Color.FromRgb(217, 119, 6)) : new SolidColorBrush(Color.FromRgb(187, 128, 35));
            var topDotBrush = isDark ? new SolidColorBrush(Color.FromRgb(96, 165, 250)) : Blue;
            var bottomDotBrush = isDark ? new SolidColorBrush(Color.FromRgb(251, 146, 60)) : Teal;
            var detailDotBrush = isDark ? new SolidColorBrush(Color.FromRgb(203, 213, 225)) : MutedBlue;
            var body = new Rectangle { Width = bw, Height = bh, Fill = concreteFill, Stroke = outerStroke, StrokeThickness = 2, RadiusX = 8, RadiusY = 8 };
            Canvas.SetLeft(body, x); Canvas.SetTop(body, y); canvas.Children.Add(body);
            var tie = new Rectangle { Width = bw - 18, Height = bh - 18, Stroke = tieStroke, StrokeThickness = 1.5 };
            Canvas.SetLeft(tie, x + 9); Canvas.SetTop(tie, y + 9); canvas.Children.Add(tie);
            DrawQuickLayer(canvas, rows.First(r => r.Key == "top"), x + 13, y + 13, bw - 26, topDotBrush);
            DrawQuickLayer(canvas, rows.First(r => r.Key == "top1"), x + 13, y + bh * 0.24, bw - 26, detailDotBrush);
            DrawQuickLayer(canvas, rows.First(r => r.Key == "top2"), x + 13, y + bh * 0.35, bw - 26, detailDotBrush);
            DrawQuickLayer(canvas, rows.First(r => r.Key == "bottom2"), x + 13, y + bh * 0.65, bw - 26, detailDotBrush);
            DrawQuickLayer(canvas, rows.First(r => r.Key == "bottom1"), x + 13, y + bh * 0.76, bw - 26, bottomDotBrush);
            DrawQuickLayer(canvas, rows.First(r => r.Key == "bottom"), x + 13, y + bh - 13, bw - 26, bottomDotBrush);
        }

        private static void DrawQuickLayer(Canvas canvas, BarRow row, double x, double y, double width, Brush color)
        {
            int count = Math.Max(0, Math.Min(12, row.Count)); if (count == 0) return;
            double diameterMm = row.Type == null ? 16 : UnitUtils.ConvertFromInternalUnits(row.Type.BarNominalDiameter, UnitTypeId.Millimeters);
            double diameter = Math.Max(6, Math.Min(12, 5 + diameterMm * 0.25));
            int cols = Math.Min(count, 6); int lineCount = (int)Math.Ceiling(count / (double)cols);
            for (int i = 0; i < count; i++)
            {
                int rr = i / cols, cc = i % cols;
                double px = x + (cols == 1 ? width / 2 : width * cc / (cols - 1.0));
                var dot = new Ellipse { Width = diameter, Height = diameter, Fill = color, Stroke = Brushes.White, StrokeThickness = 1 };
                Canvas.SetLeft(dot, px - diameter / 2); Canvas.SetTop(dot, y + (rr - (lineCount - 1) / 2.0) * (diameter + 2) - diameter / 2); canvas.Children.Add(dot);
            }
        }

        private static void DrawQuickTies(Canvas uniform, Canvas zoned, bool useZones, double a1, double a2, double length, double spacing)
        {
            DrawTiePreview(uniform, false, spacing, spacing, length, spacing);
            DrawTiePreview(zoned, useZones, a1, a2, length, spacing);
        }

        private static void DrawTiePreview(Canvas canvas, bool zoned, double endSpacing, double midSpacing, double length, double uniformSpacing)
        {
            canvas.Children.Clear();
            double w = canvas.ActualWidth > 40 ? canvas.ActualWidth : 96;
            double h = canvas.ActualHeight > 28 ? canvas.ActualHeight : 46;
            double left = 6, right = Math.Max(left + 20, w - 6), top = 8, bottom = h - 8;
            var bgBrush = canvas.Background as SolidColorBrush;
            bool darkCanvas = bgBrush != null && (bgBrush.Color.R + bgBrush.Color.G + bgBrush.Color.B) < 384;
            var beamFill = darkCanvas ? new SolidColorBrush(Color.FromRgb(30, 41, 59)) : new SolidColorBrush(Color.FromRgb(235, 242, 251));
            var beamStroke = darkCanvas ? new SolidColorBrush(Color.FromRgb(100, 116, 139)) : new SolidColorBrush(Color.FromRgb(188, 201, 220));
            var denseTie = darkCanvas ? new SolidColorBrush(Color.FromRgb(245, 158, 11)) : new SolidColorBrush(Color.FromRgb(207, 128, 46));
            var spacedTie = darkCanvas ? new SolidColorBrush(Color.FromRgb(253, 186, 116)) : new SolidColorBrush(Color.FromRgb(224, 169, 99));
            var beam = new Rectangle { Width = right - left, Height = bottom - top, Fill = beamFill, Stroke = beamStroke, StrokeThickness = 1 };
            Canvas.SetLeft(beam, left); Canvas.SetTop(beam, top); canvas.Children.Add(beam);
            double span = 4000;
            double zoneLength = Math.Max(0, Math.Min(span / 2, length));
            var positions = new List<double>();
            if (!zoned)
            {
                AddRepresentativeStations(positions, 0, span, 9);
            }
            else
            {
                AddRepresentativeStations(positions, 0, zoneLength, 3);
                AddRepresentativeStations(positions, zoneLength, span - zoneLength, 3);
                AddRepresentativeStations(positions, span - zoneLength, span, 3);
            }
            double denseEnd = zoneLength;
            foreach (double station in positions.Distinct().OrderBy(x => x))
            {
                double x = left + 8 + (right - left - 16) * station / span;
                bool dense = !zoned || station <= denseEnd || station >= span - denseEnd;
                var line = new Line { X1 = x, X2 = x, Y1 = top + 4, Y2 = bottom - 4, Stroke = dense ? denseTie : spacedTie, StrokeThickness = dense ? 1.15 : 0.75 };
                canvas.Children.Add(line);
            }
        }

        private static void AddRepresentativeStations(List<double> stations, double start, double end, int count)
        {
            if (stations == null || end < start || count <= 0) return;
            if (count == 1)
            {
                stations.Add((start + end) * 0.5);
                return;
            }
            for (int i = 0; i < count; i++)
                stations.Add(start + (end - start) * i / (count - 1.0));
        }

        private static void AddPreviewStations(List<double> stations, double start, double end, double maxSpacing)
        {
            if (end < start) return;
            int intervals = Math.Max(1, Math.Min(48, (int)Math.Ceiling((end - start) / Math.Max(1, maxSpacing))));
            for (int i = 0; i <= intervals; i++) stations.Add(start + (end - start) * i / intervals);
        }

        private static List<BarRow> BuildRows(IList<RebarBarType> types, ReinforceStraightBeamsCommand.Options defaults)
        {
            RebarBarType first = types.FirstOrDefault();
            double previewLength = defaults?.PreviewBeamLengthMm > 0 ? defaults.PreviewBeamLengthMm : 4000.0;
            // Zero delegates terminal bends to the native Standard 90° hook.
            ReinforceStraightBeamsCommand.DetailedBarSpec Spec(string key) => defaults?.DetailedBars?.FirstOrDefault(x => x.Key == key);
            var rows = new List<BarRow>
            {
                new BarRow { Key="top1", Caption="Thép tăng cường trên · lớp 1", Count=defaults?.TopLayer2Count ?? 3, Type=defaults?.TopLayer2Type ?? first, StartMm=Spec("top1")?.StartMm ?? 0, EndMm=Spec("top1")?.EndMm ?? previewLength, Position=Spec("top1")?.SectionPosition ?? 1, Optional=true },
                new BarRow { Key="top", Caption="Thép chủ trên", Count=defaults?.TopCount ?? 3, Type=defaults?.TopType ?? first, StartMm=Spec("top")?.StartMm ?? 0, EndMm=Spec("top")?.EndMm ?? previewLength, Position=Spec("top")?.SectionPosition ?? 1, HookDownMm=Spec("top")?.HookDownMm ?? 0 },
                new BarRow { Key="top2", Caption="Thép tăng cường trên · lớp 2", Count=defaults?.TopLayer3Count ?? 0, Type=defaults?.TopLayer3Type ?? first, StartMm=Spec("top2")?.StartMm ?? 0, EndMm=Spec("top2")?.EndMm ?? previewLength, Position=Spec("top2")?.SectionPosition ?? 1, Optional=true },
                new BarRow { Key="bottom2", Caption="Thép tăng cường dưới · lớp 2", Count=defaults?.BottomLayer3Count ?? 0, Type=defaults?.BottomLayer3Type ?? first, StartMm=Spec("bottom2")?.StartMm ?? 0, EndMm=Spec("bottom2")?.EndMm ?? previewLength, Position=Spec("bottom2")?.SectionPosition ?? 1, Optional=true },
                new BarRow { Key="bottom", Caption="Thép chủ dưới", Count=defaults?.BottomCount ?? 3, Type=defaults?.BottomType ?? first, StartMm=Spec("bottom")?.StartMm ?? 0, EndMm=Spec("bottom")?.EndMm ?? previewLength, Position=Spec("bottom")?.SectionPosition ?? 1 },
                new BarRow { Key="bottom1", Caption="Thép tăng cường dưới · lớp 1", Count=defaults?.BottomLayer2Count ?? 3, Type=defaults?.BottomLayer2Type ?? first, StartMm=Spec("bottom1")?.StartMm ?? 0, EndMm=Spec("bottom1")?.EndMm ?? previewLength, Position=Spec("bottom1")?.SectionPosition ?? 1, Optional=true },
                new BarRow { Key="tie", Caption="Thép đai", Count=0, Type=defaults?.TieType ?? first, EndMm=previewLength },
                new BarRow { Key="side", Caption="Thép chống phình", Count=defaults?.SideBarCount ?? 0, Type=defaults?.SideBarType ?? first, EndMm=previewLength, Optional=true }
            };
            foreach (BarRow row in rows.Where(r => r.Key != "tie" && r.Key != "side"))
            {
                var specs = defaults?.DetailedBars?.Where(x => x.Key == row.Key).ToList() ?? new List<ReinforceStraightBeamsCommand.DetailedBarSpec>();
                if (row.Optional && specs.Any(spec => spec.BarIndex < 0 && spec.Count > 0))
                {
                    row.HasMultipleIntervals = true;
                    row.Count = specs.Max(spec => spec.Count);
                    foreach (var spec in specs)
                        row.Bars.Add(new BarGeometry { Type = spec.Type ?? row.Type, StartMm = spec.StartMm, EndMm = spec.EndMm,
                            Position = spec.SectionPosition, LeftHookMm = spec.LeftHookMm, RightHookMm = spec.RightHookMm,
                            HookDownMm = spec.HookDownMm, StartHook = spec.StartHook, EndHook = spec.EndHook,
                            StartPointIndex = spec.StartPointIndex, EndPointIndex = spec.EndPointIndex,
                            LeftRatio = spec.LeftRatio, RightRatio = spec.RightRatio });
                    CopyGeometry(row, row.Bars[0]);
                    continue;
                }
                if (specs.Count == 0)
                {
                    if (!row.Optional || row.Count > 0)
                        for (int i = 0; i < Math.Max(1, row.Count); i++) row.Bars.Add(new BarGeometry { Type = row.Type, StartMm = row.StartMm, EndMm = row.EndMm, Position = row.Position, HookDownMm = row.HookDownMm, StartHook = row.Key.StartsWith("top") ? defaults?.TopStartHook : defaults?.BottomStartHook, EndHook = row.Key.StartsWith("top") ? defaults?.TopEndHook : defaults?.BottomEndHook });
                }
                else
                    foreach (var spec in specs)
                        for (int i = 0; i < Math.Max(1, spec.Count); i++) row.Bars.Add(new BarGeometry { Type = spec.Type ?? row.Type, StartMm = spec.StartMm, EndMm = spec.EndMm, Position = spec.SectionPosition,
                            LeftHookMm=spec.LeftHookMm, RightHookMm=spec.RightHookMm, HookDownMm=spec.HookDownMm > 0 ? spec.HookDownMm : (row.Key == "top" ? row.HookDownMm : 0),
                            StartPointIndex=spec.StartPointIndex, EndPointIndex=spec.EndPointIndex, LeftRatio=spec.LeftRatio, RightRatio=spec.RightRatio,
                            StartHook = spec.StartHook, EndHook = spec.EndHook });
                if (row.Bars.Count > 0 || !row.Optional) row.Count = row.Bars.Count;
                if (row.Bars.Count > 0) CopyGeometry(row, row.Bars[0]);
            }
            return rows;
        }

        private static void NormalizeRanges(IEnumerable<BarRow> rows, double beamLengthMm)
        {
            foreach (BarRow row in rows.Where(r => r.Key != "tie" && r.Key != "side"))
            {
                bool main = row.Key == "top" || row.Key == "bottom";
                foreach (BarGeometry bar in row.Bars)
                {
                    if (main)
                    {
                        bar.StartMm = 0;
                        bar.EndMm = beamLengthMm;
                    }
                    else
                    {
                        bar.StartMm = Math.Max(0, Math.Min(beamLengthMm, bar.StartMm));
                        bar.EndMm = Math.Max(0, Math.Min(beamLengthMm, bar.EndMm));
                        if (bar.EndMm - bar.StartMm < Math.Min(25, beamLengthMm))
                        {
                            bar.StartMm = 0;
                            bar.EndMm = beamLengthMm;
                        }
                    }
                }
                if (row.Bars.Count > 0) CopyGeometry(row, row.Bars[0]);
            }
        }

        private static void SyncRowSummary(BarRow row, BarGeometry bar)
        {
            if (row == null || bar == null) return;
            row.Type = bar.Type ?? row.Type; row.StartMm = bar.StartMm; row.EndMm = bar.EndMm;
            row.Position = bar.Position; row.LeftHookMm = bar.LeftHookMm; row.RightHookMm = bar.RightHookMm; row.HookDownMm = bar.HookDownMm;
            row.StartPointIndex = bar.StartPointIndex; row.EndPointIndex = bar.EndPointIndex; row.LeftRatio = bar.LeftRatio; row.RightRatio = bar.RightRatio;
        }

        private static void CopyGeometry(BarRow row, BarGeometry bar)
        {
            if (!row.HasMultipleIntervals)
            {
                foreach (BarGeometry member in row.Bars.Where(member => member != bar))
                {
                    member.Type = bar.Type;
                    member.StartMm = bar.StartMm; member.EndMm = bar.EndMm;
                    member.Position = bar.Position;
                    member.LeftHookMm = bar.LeftHookMm; member.RightHookMm = bar.RightHookMm;
                    member.HookDownMm = bar.HookDownMm;
                    member.StartHook = bar.StartHook; member.EndHook = bar.EndHook;
                    member.StartPointIndex = bar.StartPointIndex; member.EndPointIndex = bar.EndPointIndex;
                    member.LeftRatio = bar.LeftRatio; member.RightRatio = bar.RightRatio;
                }
                row.SelectedBarIndex = 0;
            }
            row.Type = bar.Type ?? row.Type; row.StartMm = bar.StartMm; row.EndMm = bar.EndMm;
            row.Position = bar.Position; row.LeftHookMm = bar.LeftHookMm; row.RightHookMm = bar.RightHookMm; row.HookDownMm = bar.HookDownMm;
            row.StartPointIndex = bar.StartPointIndex; row.EndPointIndex = bar.EndPointIndex; row.LeftRatio = bar.LeftRatio; row.RightRatio = bar.RightRatio;
        }

        private static BarGeometry CurrentGeometry(BarRow row)
        {
            if (!row.HasMultipleIntervals) ResizeBarGeometries(row, Math.Max(1,row.Count));
            int index = Math.Max(0, Math.Min(row.Bars.Count - 1, row.SelectedBarIndex));
            row.SelectedBarIndex = index;
            return row.Bars[index];
        }

        private static void ApplySupportSpanPreset(IList<BarRow> rows, IList<Tuple<double, double>> spans,
            IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> supports, int supportDivisor = 4, int spanDivisor = 5)
        {
            BarRow topSupport = rows.First(r => r.Key == "top1");
            BarRow bottomSpan = rows.First(r => r.Key == "bottom1");
            List<Tuple<double, double>> supportRanges = ReinforceStraightBeamsCommand.BuildSupportReinforcementRanges(spans);
            if (supportDivisor != 4 && spans.Count > 0)
            {
                supportRanges.Clear();
                for (int index = 0; index <= spans.Count; index++)
                {
                    double start = index == 0 ? spans[0].Item1 :
                        spans[index - 1].Item2 - (spans[index - 1].Item2 - spans[index - 1].Item1) / supportDivisor;
                    double end = index == spans.Count ? spans[index - 1].Item2 :
                        spans[index].Item1 + (spans[index].Item2 - spans[index].Item1) / supportDivisor;
                    supportRanges.Add(Tuple.Create(start, end));
                }
            }
            var midspanRanges = new List<Tuple<double, double>>();
            foreach (Tuple<double, double> span in spans ?? new List<Tuple<double, double>>())
            {
                double length = span.Item2 - span.Item1;
                if (length < 250) continue;
                double fifth = length / spanDivisor;
                if (length - 2 * fifth > 50)
                    midspanRanges.Add(Tuple.Create(span.Item1 + fifth, span.Item2 - fifth));
            }
            if (spans.Count > 1 && supports != null && supports.Any(s => s.Kind == "Cột giao"))
            {
                bool Supported(double station) => supports.Any(s => s.Kind == "Cột giao" &&
                    station >= s.StartMm - 1 && station <= s.EndMm + 1);
                if (!Supported(spans[0].Item1) && Supported(spans[0].Item2) && supportRanges.Count > 1)
                {
                    supportRanges.RemoveAt(0);
                    supportRanges[0] = Tuple.Create(spans[0].Item1, supportRanges[0].Item2);
                    if (midspanRanges.Count > 0) midspanRanges[0] = spans[0];
                }
                int last = spans.Count - 1;
                if (!Supported(spans[last].Item2) && Supported(spans[last].Item1) && supportRanges.Count > 1)
                {
                    supportRanges.RemoveAt(supportRanges.Count - 1);
                    int endIndex = supportRanges.Count - 1;
                    supportRanges[endIndex] = Tuple.Create(supportRanges[endIndex].Item1, spans[last].Item2);
                    if (midspanRanges.Count > 0) midspanRanges[midspanRanges.Count - 1] = spans[last];
                }
            }
            SetPreviewRanges(topSupport, supportRanges);
            SetPreviewRanges(bottomSpan, midspanRanges);
        }

        private static void SetPreviewRanges(BarRow row, IList<Tuple<double, double>> ranges)
        {
            row.Bars.Clear();
            foreach (Tuple<double, double> range in ranges)
                row.Bars.Add(new BarGeometry { Type = row.Type, StartMm = range.Item1, EndMm = range.Item2, Position = row.Position });
            if (row.Bars.Count > 0) CopyGeometry(row, row.Bars[0]);
            row.HasMultipleIntervals = row.Bars.Count > 1;
        }

        private static void AddSupportSpanPresetSpecs(ReinforceStraightBeamsCommand.Options options, IList<BarRow> rows,
            IList<Tuple<double, double>> spans)
        {
            BarRow topSupport = rows.First(r => r.Key == "top1");
            BarRow bottomSpan = rows.First(r => r.Key == "bottom1");
            void Add(BarRow row, Tuple<double, double> range)
            {
                if (range.Item2 - range.Item1 < 50) return;
                options.DetailedBars.Add(new ReinforceStraightBeamsCommand.DetailedBarSpec
                {
                    Key = row.Key, Count = row.Count, BarIndex = -1, BarGroupCount = row.Count,
                    Type = row.Type, IsTop = row.Key == "top1", StartMm = range.Item1, EndMm = range.Item2,
                    SectionPosition = row.Position,
                    HookDownMm = row.Bars.FirstOrDefault(bar => Math.Abs(bar.StartMm - range.Item1) < 1 &&
                        Math.Abs(bar.EndMm - range.Item2) < 1)?.HookDownMm ?? row.HookDownMm
                });
            }
            foreach (var bar in topSupport.Bars) Add(topSupport, Tuple.Create(bar.StartMm, bar.EndMm));
            foreach (var bar in bottomSpan.Bars) Add(bottomSpan, Tuple.Create(bar.StartMm, bar.EndMm));
        }

        private static void ResizeBarGeometries(BarRow row, int count)
        {
            count = Math.Max(1,Math.Min(12,count));
            if (row.Bars.Count == 0) row.Bars.Add(new BarGeometry { Type=row.Type, StartMm=row.StartMm, EndMm=row.EndMm, Position=row.Position });
            BarGeometry seed = row.Bars[Math.Max(0,Math.Min(row.Bars.Count-1,row.SelectedBarIndex))];
            while (row.Bars.Count < count) row.Bars.Add(new BarGeometry { Type=seed.Type, StartMm=seed.StartMm, EndMm=seed.EndMm, Position=seed.Position,
                LeftHookMm=seed.LeftHookMm, RightHookMm=seed.RightHookMm, HookDownMm=seed.HookDownMm, StartPointIndex=seed.StartPointIndex, EndPointIndex=seed.EndPointIndex,
                LeftRatio=seed.LeftRatio, RightRatio=seed.RightRatio, StartHook=seed.StartHook, EndHook=seed.EndHook });
            if (row.Bars.Count > count) row.Bars.RemoveRange(count,row.Bars.Count-count);
            row.SelectedBarIndex = Math.Min(row.SelectedBarIndex,row.Bars.Count-1);
        }

        private static List<ReinforceStraightBeamsCommand.DetailedBarSpec> ToDetailedSpecs(IEnumerable<BarRow> rows,
            RebarHookType topStart, RebarHookType topEnd, RebarHookType bottomStart, RebarHookType bottomEnd, bool applyQuickValues)
        {
            var result = new List<ReinforceStraightBeamsCommand.DetailedBarSpec>();
            foreach (BarRow row in rows.Where(r => r.Key != "tie" && r.Key != "side" && r.Count > 0))
            {
                int count = Math.Min(12, Math.Max(1, row.Count));
                if (row.HasMultipleIntervals)
                {
                    foreach (BarGeometry bar in row.Bars)
                        result.Add(new ReinforceStraightBeamsCommand.DetailedBarSpec {
                            Key = row.Key, Count = count, BarIndex = -1, BarGroupCount = count,
                            Type = bar.Type ?? row.Type, IsTop = row.Key.StartsWith("top", StringComparison.Ordinal),
                            StartMm = bar.StartMm, EndMm = bar.EndMm, SectionPosition = bar.Position,
                            LeftHookMm = bar.LeftHookMm, RightHookMm = bar.RightHookMm, HookDownMm = bar.HookDownMm,
                            StartHook = bar.StartHook, EndHook = bar.EndHook,
                            StartPointIndex = bar.StartPointIndex, EndPointIndex = bar.EndPointIndex,
                            LeftRatio = bar.LeftRatio, RightRatio = bar.RightRatio
                        });
                    continue;
                }
                while (row.Bars.Count < count) row.Bars.Add(new BarGeometry { Type = row.Type, StartMm = row.StartMm, EndMm = row.EndMm, Position = row.Position, HookDownMm = row.HookDownMm,
                    StartPointIndex=row.StartPointIndex, EndPointIndex=row.EndPointIndex, LeftRatio=row.LeftRatio, RightRatio=row.RightRatio,
                    StartHook = row.Key.StartsWith("top") ? topStart : bottomStart, EndHook = row.Key.StartsWith("top") ? topEnd : bottomEnd });
                if (row.Bars.Count > count) row.Bars.RemoveRange(count, row.Bars.Count - count);
                for (int i = 0; i < count; i++)
                {
                    BarGeometry bar = row.Bars[i];
                if (applyQuickValues && row.QuickTypeChanged) bar.Type = row.Type;
                    result.Add(new ReinforceStraightBeamsCommand.DetailedBarSpec { Key = row.Key, Count = 1, BarIndex = i, BarGroupCount = count,
                        Type = bar.Type ?? row.Type, IsTop = row.Key.StartsWith("top", StringComparison.Ordinal), StartMm = bar.StartMm, EndMm = bar.EndMm,
                        SectionPosition = bar.Position, LeftHookMm=bar.LeftHookMm, RightHookMm=bar.RightHookMm, HookDownMm=bar.HookDownMm, StartHook = bar.StartHook ?? (row.Key.StartsWith("top") ? topStart : bottomStart),
                        StartPointIndex=bar.StartPointIndex, EndPointIndex=bar.EndPointIndex, LeftRatio=bar.LeftRatio, RightRatio=bar.RightRatio,
                        EndHook = bar.EndHook ?? (row.Key.StartsWith("top") ? topEnd : bottomEnd) });
                }
            }
            return result;
        }

        private static FrameworkElement BuildPage(string title, List<BarRow> rows, IList<RebarBarType> types, double beamLengthMm, double beamWidthMm, double beamHeightMm,
            RadioButton uniform, RadioButton zoned, TextBox cover, TextBox gap, TextBox tieSpacing,
            TextBox zoneLength, TextBox endSpacing, TextBox middleSpacing, TextBox stirrupOffset,
            TextBox sideMinimumHeight, TextBox sideSpacing, TextBox sideAnchorage,
            IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> previewSupports,
            CheckBox tcvnCutoff, TextBox tcvnRbt, TextBox tcvnRs, TextBox tcvnEta1, TextBox tcvnAreaRatio, TextBox tcvnAlpha,
            ComboBox topStartHook, ComboBox topEndHook, ComboBox bottomStartHook, ComboBox bottomEndHook, Action redraw,
            Action<BarRow> selectPreviewRow,
            Action<Action<BarRow>> registerSync = null,
            Action onDeleteSelectedBar = null)
        {
            var stack = new StackPanel();
            List<double> pointStations = SupportNodeStations(previewSupports, beamLengthMm);
            string supportSummary = string.Join("; ", (previewSupports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>())
                .Select(s => s.Kind + " " + s.Label + " (" + s.WidthMm.ToString("0") + " mm)"));
            if (title == "Hình học")
            {
                stack.Children.Add(Card(new StackPanel { Children = {
                    new TextBlock { Text = "Thông tin nhịp", FontWeight = FontWeights.SemiBold, Margin = new Thickness(2,0,0,8) },
                    FormRows(new object[] { "Thứ tự nhịp", new TextBlock { Text = "Nhịp đang chọn", VerticalAlignment = VerticalAlignment.Center },
                        "Bề rộng (mm)", ReadOnlyValue(beamWidthMm), "Chiều cao (mm)", ReadOnlyValue(beamHeightMm),
                        "Chiều dài nhịp (mm)", ReadOnlyValue(beamLengthMm), "Gối/giao cấu kiện", ReadOnlyValue(supportSummary) })
                }}, new Thickness(10)));
                stack.Children.Add(Card(FormRows(new object[] { "Lớp bảo vệ (mm)", cover, "Khoảng cách giữa lớp thép (mm)", gap }), new Thickness(10)));
                stack.Children.Add(new TextBlock { Text = "Kích thước và giao cột/dầm được đọc từ cấu kiện đang chọn trong Revit.", Margin = new Thickness(12, 8, 0, 0), Foreground = Brushes.SlateGray });
            }
            else if (title == "Thép đai")
            {
                var tie = rows.First(r => r.Key == "tie");
                var tieType = MakeTypeCombo(types, tie);
                tieType.SelectionChanged += (s,e) => { tie.Type = (tieType.SelectedItem as BarChoice)?.Type ?? tie.Type; redraw(); };
                var panel = FormRows(new object[] { "Nhịp dầm", ReadOnlyValue("Tự nhận diện theo giao cột"), "Đường kính đai chính", tieType,
                    "Khoảng cách đến mép gối (mm)", stirrupOffset, "", uniform, "Bước đều (mm)", tieSpacing,
                    "", zoned, "A1 · bước vùng đầu (mm)", endSpacing, "A2 · bước vùng giữa (mm)", middleSpacing,
                    "Chiều dài vùng đầu 1/2 (mm)", zoneLength });
                stack.Children.Add(Card(panel, new Thickness(10)));
            }
            else if (title == "Thép chống phình")
            {
                var row = rows.First(r => r.Key == "side");
                var count = CountCombo(Math.Max(1,row.Count)); var diameter = MakeTypeCombo(types,row);
                var toggle = new CheckBox { Content="Bố trí thép chống phình hai bên bụng dầm", IsChecked=row.Count>0, Margin=new Thickness(3) };
                var apply = Button("Áp dụng",90); apply.Click+=(s,e)=>{row.Count=toggle.IsChecked==true?CountValue(count):0;row.Type=(diameter.SelectedItem as BarChoice)?.Type??row.Type;redraw();};
                count.SelectionChanged+=(s,e)=>{if(toggle.IsChecked==true)row.Count=CountValue(count);redraw();};
                diameter.SelectionChanged+=(s,e)=>{row.Type=(diameter.SelectedItem as BarChoice)?.Type??row.Type;redraw();};
                stack.Children.Add(Card(FormRows(new object[] { "",toggle,"Đường kính thép bụng",diameter,
                    "Chiều cao bắt đầu bố trí (mm)",sideMinimumHeight,"Khoảng cách hàng đứng (mm)",sideSpacing,
                    "Số hàng tối thiểu mỗi bên",count,"Chiều dài neo vào gối (mm)",sideAnchorage,"",apply }), new Thickness(10)));
            }
            else if (title == "Cắt thép · TCVN 5574:2018")
            {
                stack.Children.Add(Card(new StackPanel { Children = {
                    tcvnCutoff,
                    new TextBlock { Text = "Nhập Rbt (MPa), Rs (MPa) và các hệ số theo hồ sơ thiết kế. η1 = 2,5 ứng với thép cán nóng có gân; hãy đổi theo loại thanh thực tế.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4,6,4,10), Foreground = Brushes.SlateGray },
                    FormRows(new object[] { "Rbt bê tông (MPa)", tcvnRbt, "Rs thép thiết kế (MPa)", tcvnRs,
                        "Hệ số bám dính η1", tcvnEta1, "As,cal / As,ef", tcvnAreaRatio, "Hệ số neo α", tcvnAlpha })
                }}, new Thickness(10)));
                var result = new TextBlock { Margin = new Thickness(12,8,12,4), TextWrapping = TextWrapping.Wrap, Foreground = Blue };
                Action update = () =>
                {
                    BarRow selected = rows.FirstOrDefault(r => r == rows.FirstOrDefault(x => x.Key == "top")) ?? rows.FirstOrDefault(r => r.Count > 0 && r.Type != null);
                    if (selected?.Type == null || Number(tcvnRbt.Text,0) <= 0 || Number(tcvnRs.Text,0) <= 0 || Number(tcvnEta1.Text,0) <= 0 || Number(tcvnAreaRatio.Text,0) <= 0 || Number(tcvnAlpha.Text,0) <= 0)
                    { result.Text = "Nhập đủ Rbt, Rs, η1, As,cal/As,ef và α để xem chiều dài neo tối thiểu."; return; }
                    double length = ReinforceStraightBeamsCommand.CalculateTcvnRequiredAnchorageMm(selected.Type, Number(tcvnRbt.Text,0), Number(tcvnRs.Text,0),
                        Number(tcvnEta1.Text,2.5), Number(tcvnAreaRatio.Text,1.0), Number(tcvnAlpha.Text,1.0));
                    result.Text = "Với " + ShortType(selected.Type) + ": kéo dài tối thiểu khoảng " + length.ToString("0") + " mm tại mỗi điểm cắt nội bộ.";
                };
                tcvnRbt.TextChanged += (s,e) => { update(); redraw(); };
                tcvnRs.TextChanged += (s,e) => { update(); redraw(); };
                tcvnEta1.TextChanged += (s,e) => { update(); redraw(); };
                tcvnAreaRatio.TextChanged += (s,e) => { update(); redraw(); };
                tcvnAlpha.TextChanged += (s,e) => { update(); redraw(); };
                stack.Children.Add(Card(result, new Thickness(10)));
                stack.Children.Add(new TextBlock { Text = "KStruct chỉ kéo dài qua điểm cắt do người dùng nhập. Vị trí cắt vẫn cần kiểm tra theo nội lực và tiết diện nghiêng tại vị trí cắt (TCVN 5574:2018, 8.1.3.4); lệnh không tự phân tích tải trọng.", Margin = new Thickness(12,6,12,8), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSlateGray });
                update();
            }
            else
            {
                bool upper = title.Contains("trên");
                bool additional = title.Contains("Gia cường");
                BarRow row = rows.First(r => r.Key == (upper ? (additional ? "top1" : "top") : (additional ? "bottom1" : "bottom")));
                selectPreviewRow(row);
                var countCombo = CountCombo(row.Count);
                var typeCombo = MakeTypeCombo(types, row);
                var barSelect = new ComboBox { Width = 112, Height = 30, Margin = new Thickness(3), ItemsSource = Enumerable.Range(1, Math.Max(1, row.Count)).Select(i => "Thanh " + i).ToList(), SelectedIndex = 0 };
                var rowCaption = new TextBlock { Text = row.Caption + " theo nhịp", FontWeight = FontWeights.SemiBold, Margin = new Thickness(4,2,0,12) };
                var summaryLabel = new TextBlock { Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1", VerticalAlignment = VerticalAlignment.Center };
                var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 8) };
                toolbar.Children.Add(new TextBlock { Text = "Nhịp 1      Số thanh", VerticalAlignment = VerticalAlignment.Center });
                toolbar.Children.Add(countCombo); toolbar.Children.Add(new TextBlock { Text = "Thanh đang sửa", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,2,0) }); toolbar.Children.Add(barSelect);
                toolbar.Children.Add(new TextBlock { Text = "Đường kính", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,4,0) }); toolbar.Children.Add(typeCombo);
                ComboBox layerCombo = null;
                bool syncingControls = false, syncingDetails = false, syncingHooks = false;
                ComboBox infoType = MakeTypeCombo(types, row);
                ComboBox infoCount = CountCombo(Math.Max(1, row.Count));
                var startPointBox = new ComboBox { Width=150, Height=28, ItemsSource=Enumerable.Range(1, pointStations.Count).Select(i=>i.ToString()).ToList(), Margin=new Thickness(3) };
                var endPointBox = new ComboBox { Width=150, Height=28, ItemsSource=Enumerable.Range(1, pointStations.Count).Select(i=>i.ToString()).ToList(), Margin=new Thickness(3) };
                var leftRatioBox = Input(row.LeftRatio, 150);
                var rightRatioBox = Input(row.RightRatio, 150);
                var leftLengthBox = Input(0, 150); leftLengthBox.IsReadOnly=true; leftLengthBox.Background=new SolidColorBrush(Color.FromRgb(244,246,249));
                var rightLengthBox = Input(0, 150); rightLengthBox.IsReadOnly=true; rightLengthBox.Background=new SolidColorBrush(Color.FromRgb(244,246,249));
                var hookLeftX = Input(row.LeftHookMm, 150);
                var hookRightX = Input(row.RightHookMm, 150);
                var hookDownBox = Input(row.HookDownMm, 150);
                var positionBox = Input(row.Position, 150);
                // Keep hook selectors local to this page while preserving the window defaults.
                ComboBox leftHookState = upper ? topStartHook : bottomStartHook;
                ComboBox rightHookState = upper ? topEndHook : bottomEndHook;
                ComboBox leftHook = CloneHookCombo(leftHookState);
                ComboBox rightHook = CloneHookCombo(rightHookState);
                Action drawParameterSketch = () => { };
                string LayerName(BarRow current) => upper ? (current.Key == "top2" ? "T3" : additional ? "T2" : "T1") : (current.Key == "bottom2" ? "D3" : additional ? "D2" : "D1");
                var layerValue = new TextBlock { Text=LayerName(row), Height=28, Padding=new Thickness(8,5,6,4), Background=new SolidColorBrush(Color.FromRgb(244,246,249)), VerticalAlignment=VerticalAlignment.Center };
                int NearestPoint(double mm) => Enumerable.Range(0,pointStations.Count).OrderBy(i=>Math.Abs(pointStations[i]-mm)).FirstOrDefault();
                void SyncParameterControls(BarGeometry bar)
                {
                    int first = bar.StartPointIndex >= 0 && bar.StartPointIndex < pointStations.Count ? bar.StartPointIndex : NearestPoint(bar.StartMm);
                    int last = bar.EndPointIndex >= first && bar.EndPointIndex < pointStations.Count ? bar.EndPointIndex : NearestPoint(bar.EndMm);
                    last = Math.Max(first, last);
                    bar.StartPointIndex=first; bar.EndPointIndex=last;
                    syncingControls = syncingDetails = true;
                    startPointBox.SelectedIndex=first; endPointBox.SelectedIndex=last;
                    leftRatioBox.Text=bar.LeftRatio.ToString("G",System.Globalization.CultureInfo.InvariantCulture);
                    rightRatioBox.Text=bar.RightRatio.ToString("G",System.Globalization.CultureInfo.InvariantCulture);
                    hookLeftX.Text=bar.LeftHookMm.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
                    hookRightX.Text=bar.RightHookMm.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
                    hookDownBox.Text=bar.HookDownMm.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
                    positionBox.Text=bar.Position.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
                    syncingControls = syncingDetails = false;
                    syncingHooks=true;
                    int leftHookIndex=leftHook.Items.Cast<object>().OfType<HookChoice>().ToList().FindIndex(h=>h.Type?.Id==bar.StartHook?.Id);
                    int rightHookIndex=rightHook.Items.Cast<object>().OfType<HookChoice>().ToList().FindIndex(h=>h.Type?.Id==bar.EndHook?.Id);
                    if(leftHookIndex>=0)leftHook.SelectedIndex=leftHookIndex;
                    if(rightHookIndex>=0)rightHook.SelectedIndex=rightHookIndex;
                    syncingHooks=false;
                    double leftSpan=first>0 ? pointStations[first]-pointStations[first-1] : 0;
                    double rightSpan=last<pointStations.Count-1 ? pointStations[last+1]-pointStations[last] : 0;
                    leftLengthBox.Text=(leftSpan*bar.LeftRatio).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
                    rightLengthBox.Text=(rightSpan*bar.RightRatio).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
                }
                void UpdateAnchorageAndStations()
                {
                    if (syncingDetails || pointStations.Count == 0) return;
                    BarGeometry bar=CurrentGeometry(row);
                    int first=Math.Max(0,Math.Min(pointStations.Count-1,startPointBox.SelectedIndex));
                    int last=Math.Max(first,Math.Min(pointStations.Count-1,endPointBox.SelectedIndex));
                    bar.StartPointIndex=first; bar.EndPointIndex=last;
                    bar.LeftRatio=Math.Max(0,Math.Min(1,Number(leftRatioBox.Text,bar.LeftRatio)));
                    bar.RightRatio=Math.Max(0,Math.Min(1,Number(rightRatioBox.Text,bar.RightRatio)));
                    double leftSpan=first>0 ? pointStations[first]-pointStations[first-1] : 0;
                    double rightSpan=last<pointStations.Count-1 ? pointStations[last+1]-pointStations[last] : 0;
                    double leftLength=leftSpan*bar.LeftRatio, rightLength=rightSpan*bar.RightRatio;
                    bar.StartMm=Math.Max(0,pointStations[first]-leftLength);
                    bar.EndMm=Math.Min(beamLengthMm,pointStations[last]+rightLength);
                    if (bar.EndMm <= bar.StartMm) bar.EndMm=Math.Min(beamLengthMm,bar.StartMm+25);
                    SyncRowSummary(row, bar);
                    syncingDetails=true;
                    leftLengthBox.Text=leftLength.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
                    rightLengthBox.Text=rightLength.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
                    syncingDetails=false;
                    drawParameterSketch(); redraw();
                }
                if (additional)
                {
                    layerCombo = new ComboBox { Width=88, ItemsSource=new[] { "Lớp 1", "Lớp 2" }, SelectedIndex=0, Margin=new Thickness(3) };
                    toolbar.Children.Add(new TextBlock { Text = "Lớp", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,2,0) });
                    toolbar.Children.Add(layerCombo);
                    layerCombo.SelectionChanged += (s,e) =>
                    {
                        row = rows.First(r => r.Key == (upper ? (layerCombo.SelectedIndex == 0 ? "top1" : "top2") : (layerCombo.SelectedIndex == 0 ? "bottom1" : "bottom2")));
                        ResizeBarGeometries(row,Math.Max(1,row.Count)); row.SelectedBarIndex=0; SyncRowSummary(row,row.Bars[0]);
                        barSelect.ItemsSource=Enumerable.Range(1,Math.Max(1,row.Count)).Select(i=>"Thanh "+i).ToList(); barSelect.SelectedIndex=0;
                        selectPreviewRow(row);
                        syncingControls = syncingDetails = true;
                        countCombo.SelectedIndex = row.Count > 0 ? Math.Min(11,row.Count-1) : 0;
                        typeCombo.SelectedIndex = Math.Max(0,types.ToList().FindIndex(t=>t.Id==row.Type?.Id));
                        infoCount.SelectedIndex = row.Count > 0 ? Math.Min(11,row.Count-1) : 0;
                        infoType.SelectedIndex = Math.Max(0,types.ToList().FindIndex(t=>t.Id==row.Type?.Id));
                        syncingControls = syncingDetails = false;
                        SyncParameterControls(CurrentGeometry(row));
                        layerValue.Text=LayerName(row);
                        rowCaption.Text = row.Caption + " theo nhịp";
                        summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1";
                        redraw();
                    };
                }
                void ApplyToolbarValues()
                {
                    if (syncingControls) return;
                    row.Count = CountValue(countCombo);
                    row.Type = (typeCombo.SelectedItem as BarChoice)?.Type ?? row.Type;
                    ResizeBarGeometries(row, row.Count);
                    barSelect.ItemsSource = Enumerable.Range(1, Math.Max(1, row.Count)).Select(i => "Thanh " + i).ToList();
                    row.SelectedBarIndex = Math.Min(row.SelectedBarIndex, Math.Max(0,row.Count-1));
                    barSelect.SelectedIndex = row.SelectedBarIndex;
                    BarGeometry activeBar = row.Bars[Math.Max(0,row.SelectedBarIndex)];
                    activeBar.Type = row.Type; CopyGeometry(row, activeBar);
                    summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1";
                    syncingControls = true;
                    infoCount.SelectedIndex = Math.Max(0,Math.Min(11,row.Count-1));
                    infoType.SelectedIndex = Math.Max(0,types.ToList().FindIndex(t=>t.Id==row.Type?.Id));
                    syncingControls = false;
                    redraw();
                }
                countCombo.SelectionChanged += (s,e) => ApplyToolbarValues();
                typeCombo.SelectionChanged += (s,e) => { if(!syncingControls) row.QuickTypeChanged=true; ApplyToolbarValues(); };
                var apply = Button("Áp dụng cho nhịp", 130); apply.Margin = new Thickness(8,0,0,0); apply.Click += (s,e) => { row.Count = CountValue(countCombo); row.Type = (typeCombo.SelectedItem as BarChoice)?.Type ?? row.Type; summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1"; redraw(); };
                toolbar.Children.Add(apply);
                stack.Children.Add(Card(new StackPanel { Children = { rowCaption, toolbar } }, new Thickness(10)));
                var summary = new DockPanel { Margin = new Thickness(4,8,4,4), LastChildFill = false };
                summary.Children.Add(summaryLabel);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var add = Button("Thêm", 54); add.Background = Blue; add.Foreground = Brushes.White;
                var next = Button("Kế tiếp", 62); var del = Button("Xóa", 54); var clear = Button("Xóa hết", 64);
                add.Click += (s,e) => { row.Count = CountValue(countCombo); row.Type = (typeCombo.SelectedItem as BarChoice)?.Type ?? row.Type; summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1"; redraw(); };
                next.Click += (s,e) => { int i = Math.Max(0, types.ToList().FindIndex(t => t.Id == row.Type?.Id)); typeCombo.SelectedIndex = (i + 1) % Math.Max(1, types.Count); };
                del.ToolTip = "Xóa thanh thép đang chọn trong nhóm";
                del.Click += (s,e) =>
                {
                    if (onDeleteSelectedBar != null) { onDeleteSelectedBar(); return; }
                    if (!row.Optional && row.Bars.Count <= 1) return;
                    if (row.Bars.Count == 0) return;
                    int idx = Math.Max(0, Math.Min(row.Bars.Count - 1, row.SelectedBarIndex));
                    row.Bars.RemoveAt(idx);
                    if (!row.HasMultipleIntervals) row.Count = row.Bars.Count;
                    else if (row.Bars.Count == 0) row.Count = 0;
                    row.SelectedBarIndex = Math.Max(0, Math.Min(row.Bars.Count - 1, idx));
                    syncingControls = true;
                    barSelect.ItemsSource = Enumerable.Range(1, Math.Max(1, row.Bars.Count)).Select(i => "Thanh " + i).ToList();
                    barSelect.SelectedIndex = row.SelectedBarIndex;
                    countCombo.SelectedIndex = row.Count > 0 ? Math.Min(11, row.Count - 1) : 0;
                    infoCount.SelectedIndex = row.Count > 0 ? Math.Min(11, row.Count - 1) : 0;
                    syncingControls = false;
                    if (row.Bars.Count > 0) { SyncRowSummary(row, row.Bars[row.SelectedBarIndex]); SyncParameterControls(row.Bars[row.SelectedBarIndex]); }
                    summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1";
                    drawParameterSketch();
                    redraw();
                };
                clear.Click += (s,e) => { if (row.Optional) { syncingControls = true; row.Count = 0; row.Bars.Clear(); barSelect.ItemsSource = new[] { "Thanh 1" }; row.SelectedBarIndex = 0; barSelect.SelectedIndex = 0; countCombo.SelectedIndex = 0; infoCount.SelectedIndex = 0; syncingControls = false; } summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1"; redraw(); };
                buttons.Children.Add(add); buttons.Children.Add(next); buttons.Children.Add(del); buttons.Children.Add(clear);
                DockPanel.SetDock(buttons, Dock.Right); summary.Children.Add(buttons);
                stack.Children.Add(Card(summary, new Thickness(8,6,8,6)));
                var parameterSketch = new Canvas { Height = 132, Background = Brushes.White, ClipToBounds = true };
                drawParameterSketch = () => { BarGeometry bar=CurrentGeometry(row); CopyGeometry(row, bar); DrawBarParameterSketch(parameterSketch, row, bar, beamLengthMm); };
                parameterSketch.SizeChanged += (s,e) => drawParameterSketch();
                var expander = new Expander { Header = "Sơ đồ tham số", IsExpanded = true, Margin = new Thickness(4,0,4,6), Foreground = new SolidColorBrush(Color.FromRgb(63, 91, 131)) };
                expander.Content = Card(new StackPanel { Margin = new Thickness(4), Children = {
                    new TextBlock { Text = ParameterSketchCaption(row), FontWeight = FontWeights.SemiBold },
                    parameterSketch
                }}, new Thickness(8));
                stack.Children.Add(expander);
                barSelect.SelectionChanged += (s,e) =>
                {
                    if (syncingControls || row.Bars.Count == 0) return;
                    row.SelectedBarIndex = Math.Max(0, Math.Min(row.Bars.Count - 1, barSelect.SelectedIndex));
                    BarGeometry selectedBar = row.Bars[row.SelectedBarIndex]; SyncRowSummary(row, selectedBar);
                    syncingControls = true;
                    int selectedTypeIndex = types.ToList().FindIndex(t=>t.Id==selectedBar.Type?.Id);
                    typeCombo.SelectedIndex = selectedTypeIndex < 0 ? 0 : selectedTypeIndex;
                    infoType.SelectedIndex = selectedTypeIndex < 0 ? 0 : selectedTypeIndex;
                    syncingControls = false;
                    syncingHooks = true;
                    var leftChoices=leftHook.Items.Cast<object>().OfType<HookChoice>().ToList();
                    var rightChoices=rightHook.Items.Cast<object>().OfType<HookChoice>().ToList();
                    int leftIndex=leftChoices.FindIndex(h=>h.Type?.Id==selectedBar.StartHook?.Id); int rightIndex=rightChoices.FindIndex(h=>h.Type?.Id==selectedBar.EndHook?.Id);
                    if(leftIndex>=0)leftHook.SelectedIndex=leftIndex; if(rightIndex>=0)rightHook.SelectedIndex=rightIndex;
                    syncingHooks = false;
                    SyncParameterControls(selectedBar); drawParameterSketch(); redraw();
                };
                registerSync?.Invoke(targetRow =>
                {
                    if (targetRow == null) return;
                    row = targetRow;
                    syncingControls = syncingDetails = true;
                    if (layerCombo != null)
                    {
                        bool isLayer2 = row.Key == "top2" || row.Key == "bottom2";
                        layerCombo.SelectedIndex = isLayer2 ? 1 : 0;
                    }
                    int barCount = Math.Max(1, row.Bars.Count);
                    row.SelectedBarIndex = row.Bars.Count > 0
                        ? Math.Max(0, Math.Min(row.Bars.Count - 1, row.SelectedBarIndex))
                        : 0;
                    barSelect.ItemsSource = Enumerable.Range(1, barCount).Select(i => "Thanh " + i).ToList();
                    barSelect.SelectedIndex = row.SelectedBarIndex;
                    countCombo.SelectedIndex = row.Count > 0 ? Math.Min(11, row.Count - 1) : 0;
                    infoCount.SelectedIndex = row.Count > 0 ? Math.Min(11, row.Count - 1) : 0;
                    int typeIdx = Math.Max(0, types.ToList().FindIndex(t => t.Id == row.Type?.Id));
                    typeCombo.SelectedIndex = typeIdx;
                    infoType.SelectedIndex = typeIdx;
                    layerValue.Text = LayerName(row);
                    rowCaption.Text = row.Caption + " theo nhịp";
                    summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1";
                    syncingControls = syncingDetails = false;
                    if (row.Bars.Count > 0)
                    {
                        SyncParameterControls(row.Bars[row.SelectedBarIndex]);
                        drawParameterSketch();
                    }
                });
                infoType.SelectionChanged += (s,e) => { if(syncingControls)return; row.Type = (infoType.SelectedItem as BarChoice)?.Type ?? row.Type; BarGeometry selectedBar = CurrentGeometry(row); selectedBar.Type = row.Type; summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1"; syncingControls=true; typeCombo.SelectedIndex=Math.Max(0,types.ToList().FindIndex(t=>t.Id==row.Type?.Id)); syncingControls=false; redraw(); };
                infoCount.SelectionChanged += (s,e) => { if (syncingControls || (row.Optional && row.Count == 0)) return; row.Count = CountValue(infoCount); ResizeBarGeometries(row,row.Count); barSelect.ItemsSource=Enumerable.Range(1,Math.Max(1,row.Count)).Select(i=>"Thanh "+i).ToList(); barSelect.SelectedIndex=row.SelectedBarIndex; summaryLabel.Text = "Count:" + row.Count + "-" + ShortType(row.Type) + "-S:0-E:1"; syncingControls=true; countCombo.SelectedIndex=Math.Max(0,Math.Min(11,row.Count-1)); syncingControls=false; redraw(); };
                startPointBox.SelectionChanged += (s,e) => UpdateAnchorageAndStations();
                endPointBox.SelectionChanged += (s,e) => UpdateAnchorageAndStations();
                leftRatioBox.TextChanged += (s,e) => UpdateAnchorageAndStations();
                rightRatioBox.TextChanged += (s,e) => UpdateAnchorageAndStations();
                hookLeftX.TextChanged += (s,e) => { if (syncingDetails) return; BarGeometry b=CurrentGeometry(row); row.LeftHookMm=b.LeftHookMm=Math.Max(0,Number(hookLeftX.Text,b.LeftHookMm)); drawParameterSketch(); redraw(); };
                hookRightX.TextChanged += (s,e) => { if (syncingDetails) return; BarGeometry b=CurrentGeometry(row); row.RightHookMm=b.RightHookMm=Math.Max(0,Number(hookRightX.Text,b.RightHookMm)); drawParameterSketch(); redraw(); };
                hookDownBox.TextChanged += (s,e) => { if (syncingDetails) return; BarGeometry b=CurrentGeometry(row); row.HookDownMm=b.HookDownMm=Math.Max(0,Number(hookDownBox.Text,b.HookDownMm)); drawParameterSketch(); redraw(); };
                positionBox.TextChanged += (s,e) => { if (syncingDetails) return; BarGeometry b=CurrentGeometry(row); row.Position=b.Position=Math.Max(0,Math.Min(4,Number(positionBox.Text,b.Position))); redraw(); };
                // The hook selections are stored in the window-level controls, but each
                // page owns its own ComboBoxes. Never insert a control already attached to
                // a page into another page's Grid.
                leftHook.SelectionChanged += (s,e) => { if(syncingHooks)return; leftHookState.SelectedItem = leftHook.SelectedItem; CurrentGeometry(row).StartHook=(leftHook.SelectedItem as HookChoice)?.Type; drawParameterSketch(); redraw(); };
                rightHook.SelectionChanged += (s,e) => { if(syncingHooks)return; rightHookState.SelectedItem = rightHook.SelectedItem; CurrentGeometry(row).EndHook=(rightHook.SelectedItem as HookChoice)?.Type; drawParameterSketch(); redraw(); };
                stack.Children.Add(Card(new StackPanel { Children = {
                    new TextBlock { Text = "Thông tin thép", FontWeight = FontWeights.SemiBold, Margin = new Thickness(2,0,0,7) },
                    SteelInfoGrid(new object[] {
                        "Lớp", layerValue, "Đường kính", infoType,
                        "Điểm bắt đầu", startPointBox, "Điểm kết thúc", endPointBox,
                        "Kiểu bắt đầu", leftHook, "Kiểu kết thúc", rightHook,
                        "Tỷ lệ trái", leftRatioBox, "Tỷ lệ phải", rightRatioBox,
                        "Chiều dài trái (mm)", leftLengthBox, "Chiều dài phải (mm)", rightLengthBox,
                        "Số lượng", infoCount, "Vị trí trong mặt cắt", positionBox
                    }),
                    new Expander { Header="Thông số neo bổ sung", Margin=new Thickness(2,6,2,0), Content=SteelInfoGrid(new object[] {
                        "Neo X trái (mm)", hookLeftX, "Neo X phải (mm)", hookRightX,
                        "Móc xuống Ly (mm)", hookDownBox
                    }) }
                }}, new Thickness(8)));
                SyncParameterControls(CurrentGeometry(row));
            }
            return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        private static UIElement FormRows(object[] items)
        {
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i=0;i<items.Length;i+=2)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                UIElement left = items[i] as UIElement ?? new TextBlock { Text = items[i]?.ToString(), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3,5,5,5) };
                UIElement right = i+1<items.Length ? items[i+1] as UIElement ?? new TextBlock { Text = items[i+1]?.ToString(), VerticalAlignment = VerticalAlignment.Center } : new TextBlock();
                Grid.SetRow(left,i/2); Grid.SetColumn(left,0); grid.Children.Add(left); Grid.SetRow(right,i/2); Grid.SetColumn(right,1); grid.Children.Add(right);
            }
            return grid;
        }

        private static List<double> SupportNodeStations(IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> supports, double beamLengthMm)
        {
            double length=Math.Max(1,beamLengthMm);
            var stations=new List<double>{0,length};
            foreach(var support in (supports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>()).Where(s=>s!=null).OrderBy(s=>s.StartMm))
            {
                double center=(support.StartMm+support.EndMm)*0.5;
                if(center<=150 || center>=length-150 || stations.Any(value=>Math.Abs(value-center)<80)) continue;
                stations.Add(center);
            }
            return stations.OrderBy(value=>value).ToList();
        }

        private static string SectionQuantityKey(IList<BarRow> rows, double station)
        {
            return string.Join("|", rows.Where(row => row.Count > 0 && row.Key != "tie")
                .Select(row =>
                {
                    int count;
                    if (row.Key == "side") count = row.Count;
                    else
                    {
                        var crossing = row.Bars.Where(bar => bar.StartMm <= station && bar.EndMm >= station).ToList();
                        count = row.HasMultipleIntervals ? (crossing.Count > 0 ? row.Count : 0) : crossing.Count;
                    }
                    return row.Key + "=" + count;
                })
                .OrderBy(value => value, StringComparer.Ordinal));
        }

        private static UIElement SteelInfoGrid(object[] items)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
            int pairs = (items.Length + 3) / 4;
            for (int r = 0; r < pairs; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < items.Length; i += 2)
            {
                int pair = i / 2;
                int row = pair / 2;
                int col = (pair % 2) * 2;
                UIElement label = items[i] as UIElement ?? new TextBlock { Text = items[i]?.ToString(), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 5, 5, 5), Foreground = new SolidColorBrush(Color.FromRgb(77, 107, 158)) };
                UIElement field = i + 1 < items.Length ? items[i + 1] as UIElement ?? new TextBlock { Text = items[i + 1]?.ToString(), VerticalAlignment = VerticalAlignment.Center } : new TextBlock();
                if (label is TextBlock text) text.Margin = new Thickness(4, 5, 5, 5);
                if (field is WpfControl control) { control.Margin = new Thickness(3, 2, 6, 2); control.VerticalAlignment = VerticalAlignment.Center; }
                Grid.SetRow(label, row); Grid.SetColumn(label, col); grid.Children.Add(label);
                Grid.SetRow(field, row); Grid.SetColumn(field, col + 1); grid.Children.Add(field);
            }
            return grid;
        }

        private static UIElement CompactFormRows(object[] items)
        {
            // Shared stacked label/value form for the compact configuration and inspector.
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int fieldCount = (items.Length + 1) / 2;
            for (int i = 0; i < fieldCount; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                object rawLabel = items[i * 2];
                object rawField = i * 2 + 1 < items.Length ? items[i * 2 + 1] : null;
                UIElement label;
                if (rawLabel is UIElement rawEl)
                    label = rawEl;
                else
                {
                    var textBlock = new TextBlock
                    {
                        Text = rawLabel?.ToString() ?? string.Empty,
                        Margin = new Thickness(3, 8, 5, 5),
                        TextWrapping = TextWrapping.Wrap
                    };
                    textBlock.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                    label = textBlock;
                }
                UIElement field = rawField as UIElement ?? new TextBlock { Text = rawField?.ToString() ?? string.Empty };
                if (field is WpfControl control)
                {
                    control.Width = double.NaN;
                    control.HorizontalAlignment = HorizontalAlignment.Stretch;
                    control.Margin = new Thickness(2, 4, 3, 5);
                }
                Grid.SetRow(label, i); Grid.SetColumn(label, 0); grid.Children.Add(label);
                Grid.SetRow(field, i); Grid.SetColumn(field, 1); grid.Children.Add(field);
            }
            return grid;
        }

        private static UIElement ReadOnlyValue(double value) => new TextBlock
        {
            Text = value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            Height = 28,
            Padding = new Thickness(8, 5, 6, 4),
            Background = new SolidColorBrush(Color.FromRgb(244, 246, 249)),
            VerticalAlignment = VerticalAlignment.Center
        };

        private static UIElement ReadOnlyValue(string value) => new TextBlock
        {
            Text = value ?? string.Empty,
            Height = 28,
            Padding = new Thickness(8, 5, 6, 4),
            Background = new SolidColorBrush(Color.FromRgb(244, 246, 249)),
            VerticalAlignment = VerticalAlignment.Center
        };

        private static void DrawBarParameterSketch(Canvas canvas, BarRow row, BarGeometry selectedBar, double beamLengthMm)
        {
            canvas.Children.Clear();
            double width = Math.Max(300, canvas.ActualWidth), height = Math.Max(120, canvas.ActualHeight);
            double left = 44, right = width - 44, span = Math.Max(1, beamLengthMm), scale = (right - left) / span;
            double x1 = left + Math.Max(0, Math.Min(span, row.StartMm)) * scale;
            double x2 = left + Math.Max(0, Math.Min(span, row.EndMm)) * scale;
            if (x2 < x1) { double swap=x1; x1=x2; x2=swap; }
            double beamTop = Math.Max(30, height * 0.28), beamBottom = Math.Min(height - 42, height * 0.64);
            Brush barColor = row.Key == "bottom" || row.Key == "bottom1" ? Teal : Blue;
            bool mainBar = row.Key == "top" || row.Key == "bottom";
            if (mainBar) DrawMainBarParameter(canvas,row,selectedBar,width,left,right,beamTop,beamBottom,x1,x2,scale,span,barColor);
            else if (row.Key == "top1" || row.Key == "top2") DrawTopAdditionalParameter(canvas,row,width,left,right,beamTop,beamBottom,x1,x2,scale,span,barColor);
            else DrawBottomAdditionalParameter(canvas,row,width,left,right,beamTop,beamBottom,x1,x2,scale,span,barColor);
            AddCanvasText(canvas, "Thanh " + (row.SelectedBarIndex + 1) + " · " + ShortType(selectedBar?.Type ?? row.Type) + " · L=" + Math.Max(0,row.EndMm-row.StartMm).ToString("0.#") + " mm",
                Math.Max(4,(left+right)/2-95),height-17,new SolidColorBrush(Color.FromRgb(72,96,134)),9);
        }

        private static string ParameterSketchCaption(BarRow row)
        {
            if (row.Key == "top") return "Thép chủ trên · Lx trái/phải và Ly neo tại gối";
            if (row.Key == "bottom") return "Thép chủ dưới · Lx trái/phải và Ly neo tại gối";
            if (row.Key == "top1" || row.Key == "top2") return "Thép gia cường trên · chiều dài hai phía nút/gối";
            return "Thép gia cường dưới · chiều dài thanh và phần kéo qua gối";
        }

        private static void DrawMainBarParameter(Canvas canvas, BarRow row, BarGeometry selected, double width, double left, double right,
            double beamTop, double beamBottom, double x1, double x2, double scale, double span, Brush color)
        {
            DrawSketchBeam(canvas,left,right,beamTop,beamBottom);
            double y = row.Key == "top" ? beamTop + 10 : beamBottom - 10;
            double hook = 34;
            double hxLeft = Math.Min(Math.Max(0,selected?.LeftHookMm ?? row.LeftHookMm)*scale,Math.Max(0,x2-x1-5));
            double hxRight = Math.Min(Math.Max(0,selected?.RightHookMm ?? row.RightHookMm)*scale,Math.Max(0,x2-x1-5));
            if (selected?.StartHook != null && hxLeft < 5) hxLeft = hook;
            if (selected?.EndHook != null && hxRight < 5) hxRight = hook;
            bool top = row.Key == "top";
            double downMm = Math.Max(0, selected?.HookDownMm ?? row.HookDownMm);
            double downPx = top && downMm > 0 ? Math.Min(downMm * scale, Math.Max(0, beamBottom - y - 4)) : hook;
            double leftLeg = downPx, rightLeg = downPx;
            var path = new Polyline { Stroke=color, StrokeThickness=3, StrokeLineJoin=PenLineJoin.Round, Points = top
                ? new PointCollection { new Point(x1+hxLeft,y+leftLeg),new Point(x1,y+leftLeg),new Point(x1,y),new Point(x2,y),new Point(x2,y+rightLeg),new Point(x2-hxRight,y+rightLeg) }
                : new PointCollection { new Point(x1,y-hook),new Point(x1,y),new Point(x2,y),new Point(x2,y-hook) } };
            canvas.Children.Add(path);
            DrawDimension(canvas,x1,x1+hxLeft,beamTop-12,"Lx1",-6);
            DrawDimension(canvas,x2-hxRight,x2,beamTop-12,"Lx2",-6);
            string lyLabel = top && downMm > 0 ? "Ly " + downMm.ToString("0") : "90°";
            DrawVerticalDimension(canvas,x1-22,top?y:y-hook,top?y+downPx:y,lyLabel);
            DrawVerticalDimension(canvas,x2+22,top?y:y-hook,top?y+downPx:y,lyLabel);
            DrawDimension(canvas,x1,x1+hxLeft,beamTop-12,"Lx1",-6);
            DrawDimension(canvas,x2-hxRight,x2,beamTop-12,"Lx2",-6);
            DrawVerticalDimension(canvas,top?x1-22:x1-22,top?y:y-hook,top?y+hook:y,"Ly");
            DrawVerticalDimension(canvas,top?x2+22:x2+22,top?y:y-hook,top?y+hook:y,"Ly");
            AddCanvasText(canvas,"S="+row.StartMm.ToString("0.#"),Math.Max(0,x1-28),beamBottom+4,Blue,8);
            AddCanvasText(canvas,"E="+row.EndMm.ToString("0.#"),Math.Min(width-64,x2-22),beamBottom+4,Blue,8);
        }

        private static void DrawTopAdditionalParameter(Canvas canvas, BarRow row, double width, double left, double right,
            double beamTop, double beamBottom, double x1, double x2, double scale, double span, Brush color)
        {
            double center=(left+right)/2, columnWidth=Math.Max(26,(right-left)*0.055), columnLeft=center-columnWidth/2, columnRight=center+columnWidth/2;
            DrawSketchBeam(canvas,left,right,beamTop,beamBottom);
            DrawSketchSupport(canvas,center,beamTop-14,beamBottom+14,columnWidth);
            double yUpper=beamTop+12, yLower=beamBottom-10;
            // Scheme 1: bar starts/ends at the selected central joint and extends into one side.
            double activeStart=Math.Max(left,Math.Min(right,x1)), activeEnd=Math.Max(activeStart,Math.Min(right,x2));
            if (activeEnd-activeStart < 12) { activeStart=columnLeft; activeEnd=right-20; }
            var jointBar=new Polyline { Stroke=color,StrokeThickness=3,StrokeLineJoin=PenLineJoin.Round,
                Points=new PointCollection{new Point(Math.Max(columnLeft,activeStart),yUpper+20),new Point(Math.Max(columnLeft,activeStart),yUpper),new Point(activeEnd,yUpper)} };
            canvas.Children.Add(jointBar);
            DrawDimension(canvas,columnLeft,columnRight,beamTop-10,"Lx",-2);
            DrawDimension(canvas,Math.Max(columnRight,activeStart),activeEnd,beamTop-10,"L2",-2);
            // Scheme 2: full-length straight reinforcement, split dimensioned at the joint.
            var throughBar=new Line{X1=x1,X2=x2,Y1=yLower,Y2=yLower,Stroke=color,StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round}; canvas.Children.Add(throughBar);
            DrawDimension(canvas,x1,center,beamBottom+12,"L1",4);
            DrawDimension(canvas,center,x2,beamBottom+12,"L2",4);
            AddSketchAxis(canvas,center,beamTop-16,beamBottom+16);
            AddCanvasText(canvas,"S="+row.StartMm.ToString("0.#")+" mm",Math.Max(2,x1-20),beamTop+3,Blue,8);
            AddCanvasText(canvas,"E="+row.EndMm.ToString("0.#")+" mm",Math.Min(width-70,x2-24),beamTop+3,Blue,8);
        }

        private static void DrawBottomAdditionalParameter(Canvas canvas, BarRow row, double width, double left, double right,
            double beamTop, double beamBottom, double x1, double x2, double scale, double span, Brush color)
        {
            DrawSketchBeam(canvas,left,right,beamTop,beamBottom);
            DrawSketchSupport(canvas,left+8,beamTop-12,beamBottom+12,28);
            DrawSketchSupport(canvas,right-8,beamTop-12,beamBottom+12,28);
            double y=(beamTop+beamBottom)/2;
            var bar=new Line{X1=x1,X2=x2,Y1=y,Y2=y,Stroke=color,StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};canvas.Children.Add(bar);
            double middle=(x1+x2)/2;
            DrawDimension(canvas,left,x1,beamTop-19,"L3",-3);
            DrawDimension(canvas,x1,middle,beamTop-19,"L1",-3);
            DrawDimension(canvas,middle,x2,beamTop-19,"L2",-3);
            DrawDimension(canvas,x2,right,beamTop-19,"L3",-3);
            DrawDimension(canvas,left,right,beamBottom+20,"L = "+Math.Max(0,row.EndMm-row.StartMm).ToString("0.#")+" mm",5);
            AddCanvasText(canvas,"S="+row.StartMm.ToString("0.#")+" mm",Math.Max(2,x1-20),y+8,Teal,8);
            AddCanvasText(canvas,"E="+row.EndMm.ToString("0.#")+" mm",Math.Min(width-70,x2-24),y+8,Teal,8);
        }

        private static void DrawSketchBeam(Canvas canvas,double left,double right,double top,double bottom)
        {
            var beam=new Rectangle{Width=Math.Max(1,right-left),Height=Math.Max(1,bottom-top),Fill=new SolidColorBrush(Color.FromRgb(235,241,247)),Stroke=BorderBrush,StrokeThickness=1};
            Canvas.SetLeft(beam,left);Canvas.SetTop(beam,top);canvas.Children.Add(beam);
        }

        private static void DrawSketchSupport(Canvas canvas,double center,double top,double bottom,double supportWidth)
        {
            var support=new Rectangle{Width=supportWidth,Height=Math.Max(1,bottom-top),Fill=new SolidColorBrush(Color.FromRgb(220,228,238)),Stroke=BorderBrush,StrokeThickness=1};
            Canvas.SetLeft(support,center-supportWidth/2);Canvas.SetTop(support,top);canvas.Children.Add(support);
        }

        private static void AddSketchAxis(Canvas canvas,double x,double top,double bottom)
        {
            canvas.Children.Add(new Line{X1=x,X2=x,Y1=top,Y2=bottom,Stroke=Brushes.SlateGray,StrokeThickness=0.8,StrokeDashArray=new DoubleCollection{2,2}});
        }

        private static void DrawDimension(Canvas canvas,double x1,double x2,double y,string label,double textOffset)
        {
            double a=Math.Min(x1,x2),b=Math.Max(x1,x2);
            canvas.Children.Add(new Line{X1=a,X2=b,Y1=y,Y2=y,Stroke=new SolidColorBrush(Color.FromRgb(112,132,160)),StrokeThickness=0.8});
            foreach(double x in new[]{a,b}) canvas.Children.Add(new Line{X1=x-2,X2=x+2,Y1=y+3,Y2=y-3,Stroke=new SolidColorBrush(Color.FromRgb(112,132,160)),StrokeThickness=0.8});
            AddCanvasText(canvas,label,(a+b)/2-12,y+textOffset,new SolidColorBrush(Color.FromRgb(72,96,134)),8);
        }

        private static void DrawVerticalDimension(Canvas canvas, double x, double y1, double y2, string label, bool labelOnRight = false)
        {
            canvas.Children.Add(new Line { X1 = x, X2 = x, Y1 = y1, Y2 = y2, Stroke = new SolidColorBrush(Color.FromRgb(112, 132, 160)), StrokeThickness = 0.8 });
            foreach (double y in new[] { y1, y2 }) canvas.Children.Add(new Line { X1 = x - 3, X2 = x + 3, Y1 = y - 2, Y2 = y + 2, Stroke = new SolidColorBrush(Color.FromRgb(112, 132, 160)), StrokeThickness = 0.8 });
            double textX = labelOnRight ? x + 5 : Math.Max(2, x - 34);
            AddCanvasText(canvas, label, textX, (y1 + y2) / 2 - 5, new SolidColorBrush(Color.FromRgb(72, 96, 134)), 8);
        }

        private static void UpdateSectionTabs(IList<Button> tabs, int selected)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                tabs[i].Background = i == selected ? new SolidColorBrush(Color.FromRgb(232, 240, 255)) : Brushes.White;
                tabs[i].Foreground = i == selected ? Blue : Brushes.Black;
                tabs[i].BorderBrush = i == selected ? new SolidColorBrush(Color.FromRgb(216, 228, 250)) : BorderBrush;
            }
        }

        private static Border Card(UIElement content, Thickness padding)
        {
            var border = new Border
            {
                Child = content,
                BorderThickness = new Thickness(1, 1, 1, 1), CornerRadius = new CornerRadius(10),
                Padding = padding, Margin = new Thickness(7),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                { Color = Color.FromRgb(15, 23, 42), Opacity = 0.08, BlurRadius = 12, ShadowDepth = 2 }
            };
            border.SetResourceReference(Border.BackgroundProperty, "ThemeCard");
            border.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            return border;
        }
        private static TextBox Input(double value, double width) => new TextBox
        {
            Text = value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            Width = width, Height = 30, Margin = new Thickness(3),
            Padding = new Thickness(6, 2, 5, 2),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        private static Button Button(string text, double width) => new Button
        {
            Content = text, Width = width, Height = 32,
            Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(3),
            FontWeight = FontWeights.Medium
        };
        private static ComboBox CountCombo(int count) => new ComboBox { Width=64, Height=30, ItemsSource=Enumerable.Range(1,12).Select(x=>x.ToString()).ToList(), SelectedIndex=Math.Max(0,Math.Min(11,count-1)), Margin=new Thickness(3) };
        private static int CountValue(ComboBox combo)
        {
            string selected = combo.SelectedItem?.ToString();
            if (int.TryParse(selected, out int count)) return Math.Max(1, Math.Min(12, count));
            return int.TryParse(combo.Text, out count) ? Math.Max(1, Math.Min(12, count)) : 1;
        }
        private static ComboBox MakeTypeCombo(IList<RebarBarType> types, BarRow row)
        {
            var combo = new ComboBox { Width=110, Height=30, ItemsSource=types.Select(t=>new BarChoice(t)).ToList(), DisplayMemberPath="Display", Margin=new Thickness(3) };
            int index=types.ToList().FindIndex(t=>t.Id==row.Type?.Id); combo.SelectedIndex=index<0?0:index; return combo;
        }
        private sealed class BarChoice { public RebarBarType Type { get; private set; } public string Display { get; private set; } public BarChoice(RebarBarType type) { Type=type; Display=type.Name; } }
        private sealed class HookChoice { public RebarHookType Type { get; private set; } public string Display { get; private set; } public HookChoice(RebarHookType type) { Type=type; Display=type==null?"Không dùng neo":type.Name; } }
        private static ComboBox HookCombo(IList<HookChoice> choices, RebarHookType selected) { var c=new ComboBox { Width=180, ItemsSource=choices, DisplayMemberPath="Display", Margin=new Thickness(3) }; c.SelectedIndex=Math.Max(0,choices.ToList().FindIndex(x=>x.Type?.Id==selected?.Id)); return c; }
        private static ComboBox CloneHookCombo(ComboBox source)
        {
            var choices = source.ItemsSource as IList<HookChoice> ?? source.Items.Cast<HookChoice>().ToList();
            RebarHookType selected = (source.SelectedItem as HookChoice)?.Type;
            return HookCombo(choices, selected);
        }
        private static string ShortType(RebarBarType type) => type == null ? "Ø?" : "Ø" + UnitUtils.ConvertFromInternalUnits(type.BarNominalDiameter, UnitTypeId.Millimeters).ToString("0");
        private static double Number(string text, double fallback) => TryNumber(text, out double value) ? value : fallback;
        private static bool TryNumber(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string normalized = text.Trim().Replace(',', '.');
            return double.TryParse(normalized,
                System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static void DrawSection(Canvas canvas, IList<BarRow> rows, IList<RebarBarType> types, BarRow activeRow, int sectionIndex,
            double beamLengthMm, double beamWidthMm, double beamHeightMm, double coverMm, double layerGapMm)
        {
            canvas.Children.Clear();
            double width = Math.Max(180, canvas.ActualWidth), height = Math.Max(180, canvas.ActualHeight);
            double ratio = Math.Max(0.15, Math.Min(5.0, beamWidthMm / Math.Max(1.0, beamHeightMm)));
            double sectionHeight = Math.Min(height - 46, (width - 36) / ratio);
            double sectionWidth = sectionHeight * ratio;
            double x = (width - sectionWidth) / 2.0, y = (height - sectionHeight) / 2.0;
            var rect = new Rectangle { Width = sectionWidth, Height = sectionHeight, Stroke = new SolidColorBrush(Color.FromRgb(211,139,36)), StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(235,241,247)) };
            Canvas.SetLeft(rect, x); Canvas.SetTop(rect, y); canvas.Children.Add(rect);
            double station = GetSectionStation(activeRow, sectionIndex, beamLengthMm);
            int ActiveCount(BarRow row) => row.Bars.Count > 0 ? row.Bars.Count(b => station >= b.StartMm && station <= b.EndMm) : IsAtStation(row, station) ? Math.Max(0, row.Count) : 0;
            double coverPx = Math.Max(3, Math.Min(sectionHeight * 0.22, Math.Max(0, coverMm) * sectionHeight / Math.Max(1, beamHeightMm)));
            double layerPx = Math.Max(2, Math.Min(sectionHeight * 0.15, Math.Max(0, layerGapMm) * sectionHeight / Math.Max(1, beamHeightMm)));
            double leftBars = x + sectionWidth * 0.12, barWidth = sectionWidth * 0.76;
            double topY = y + coverPx, bottomY = y + sectionHeight - coverPx;
            if (activeRow != null && activeRow.Key.StartsWith("top")) topY += (activeRow.Position - 1) * layerPx;
            if (activeRow != null && activeRow.Key.StartsWith("bottom")) bottomY -= (activeRow.Position - 1) * layerPx;
            BarRow top = rows.First(r => r.Key == "top"), bottom = rows.First(r => r.Key == "bottom");
            AddDots(canvas, leftBars, topY, barWidth, Blue, ActiveCount(top), BarDotSize(top.Type));
            AddDots(canvas, leftBars, bottomY, barWidth, Teal, ActiveCount(bottom), BarDotSize(bottom.Type));
            if(activeRow==top&&ActiveCount(top)>0)AddDotHighlight(canvas,leftBars,barWidth,topY,ActiveCount(top),Math.Min(top.SelectedBarIndex,ActiveCount(top)-1),BarDotSize(top.Type));
            if(activeRow==bottom&&ActiveCount(bottom)>0)AddDotHighlight(canvas,leftBars,barWidth,bottomY,ActiveCount(bottom),Math.Min(bottom.SelectedBarIndex,ActiveCount(bottom)-1),BarDotSize(bottom.Type));
            foreach (string key in new[] { "top1", "top2", "bottom1", "bottom2" })
            {
                BarRow row = rows.First(r => r.Key == key); bool upper = key.StartsWith("top");
                double fraction = key == "top1" ? 0.24 : key == "top2" ? 0.34 : key == "bottom2" ? 0.76 : 0.66;
                double barY = y + sectionHeight * fraction;
                if (row == activeRow) barY += (row.Position - 1) * (upper ? layerPx : -layerPx);
                int activeCount = ActiveCount(row);
                AddDots(canvas, leftBars, barY, barWidth, row == activeRow ? Blue : MutedBlue, activeCount, BarDotSize(row.Type));
                if (row == activeRow && activeCount > 0) AddDotHighlight(canvas,leftBars,barWidth,barY,activeCount,Math.Min(row.SelectedBarIndex,activeCount-1),BarDotSize(row.Type));
            }
            BarRow side = rows.First(r => r.Key == "side");
            AddDots(canvas, x + 4, y + sectionHeight * 0.25, 5, Teal, side.Count, BarDotSize(side.Type));
            AddDots(canvas, x + sectionWidth - 9, y + sectionHeight * 0.25, 5, Teal, side.Count, BarDotSize(side.Type));
            AddCanvasText(canvas, beamWidthMm.ToString("0") + " × " + beamHeightMm.ToString("0") + " mm", x, y + sectionHeight + 5, Brushes.SlateGray, 10);
        }
        private static double BarDotSize(RebarBarType type)
        {
            if (type == null) return 8;
            double mm=UnitUtils.ConvertFromInternalUnits(type.BarNominalDiameter,UnitTypeId.Millimeters);
            return Math.Max(5,Math.Min(13,mm*0.4));
        }
        private static void AddDots(Canvas canvas,double x,double y,double width,Brush brush,int count,double diameter=8)
        {
            count=Math.Max(0,Math.Min(12,count)); if(count==0)return; int cols=Math.Min(count,6), rows=(int)Math.Ceiling(count/(double)cols);
            for(int i=0;i<count;i++){int r=i/cols,c=i%cols;double xx=x+(cols==1?width/2:width*c/(cols-1.0));var dot=new Ellipse{Width=diameter,Height=diameter,Fill=brush,Stroke=Brushes.White,StrokeThickness=1};Canvas.SetLeft(dot,xx-diameter/2);Canvas.SetTop(dot,y+(r-(rows-1)/2.0)*12-diameter/2);canvas.Children.Add(dot);}
        }
        private static void AddDotHighlight(Canvas canvas,double x,double width,double y,int count,int index,double diameter)
        {
            if(count<=0)return; int cols=Math.Min(count,6), rows=(int)Math.Ceiling(count/(double)cols); index=Math.Max(0,Math.Min(count-1,index));
            int r=index/cols,c=index%cols; double xx=x+(cols==1?width/2:width*c/(cols-1.0)); double yy=y+(r-(rows-1)/2.0)*12;
            var ring=new Ellipse{Width=diameter+5,Height=diameter+5,Stroke=Blue,StrokeThickness=2,Fill=Brushes.Transparent}; Canvas.SetLeft(ring,xx-(diameter+5)/2);Canvas.SetTop(ring,yy-(diameter+5)/2);canvas.Children.Add(ring);
        }
        private static bool IsAtStation(BarRow row,double station) => row != null && station >= row.StartMm && station <= row.EndMm;
        private static double GetSectionStation(BarRow activeRow, int sectionIndex, double beamLengthMm)
        {
            double fraction = new[] { 0.12, 0.50, 0.88 }[Math.Max(0, Math.Min(2, sectionIndex))];
            double station = beamLengthMm * fraction;
            if (activeRow == null || activeRow.Count <= 0 || IsAtStation(activeRow, station)) return station;
            double start = Math.Max(0, Math.Min(beamLengthMm, activeRow.StartMm));
            double end = Math.Max(start, Math.Min(beamLengthMm, activeRow.EndMm));
            return end > start ? (start + end) * 0.5 : station;
        }

        private static void DrawBeam(Canvas canvas, IList<BarRow> rows, IList<RebarBarType> types,
            IList<ReinforceStraightBeamsCommand.BeamPreviewSupport> supports, bool visible, bool tiesVisible,
            BarRow activeRow, int sectionIndex, double beamLengthMm, bool zonedTies,
            double uniformSpacing, double endSpacing, double middleSpacing, double zoneLength,
            double highlightStartMm = -1, double highlightEndMm = -1, double beamWidthMm = 200, double beamHeightMm = 400,
            double supportOffsetMm = 50, double coverMm = 30,
            IList<ReinforceStraightBeamsCommand.BeamPreviewSection> beamSections = null,
            bool showColumnBreakLines = true, IList<double[]> breakLineSegments = null)
        {
            canvas.Children.Clear();
            if (!visible) return;

            double w = Math.Max(300, canvas.ActualWidth);
            double h = Math.Max(360, canvas.ActualHeight);
            beamLengthMm = Math.Max(1, beamLengthMm);
            uniformSpacing = Math.Max(25, Math.Min(1000, uniformSpacing));
            endSpacing = Math.Max(25, Math.Min(1000, endSpacing));
            middleSpacing = Math.Max(25, Math.Min(1000, middleSpacing));
            zoneLength = Math.Max(0, zoneLength);

            double left = 68, right = w - 68;
            double top = Math.Max(100, h * 0.30);
            double beamHeight = Math.Max(64, Math.Min(104, h * 0.23));
            double bottom = top + beamHeight;
            var actualSections = (beamSections ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSection>())
                .Where(section => section != null && section.EndMm > section.StartMm)
                .OrderBy(section => section.StartMm).ToList();
            if (actualSections.Count == 0)
                actualSections.Add(new ReinforceStraightBeamsCommand.BeamPreviewSection
                {
                    StartMm = 0, EndMm = beamLengthMm, WidthMm = beamWidthMm, HeightMm = beamHeightMm,
                    TopElevationMm = beamHeightMm, BottomElevationMm = 0, Label = beamWidthMm.ToString("0") + "×" + beamHeightMm.ToString("0") + " mm"
                });
            double maxElevation = actualSections.Max(section => section.TopElevationMm);
            double minElevation = actualSections.Min(section => section.BottomElevationMm);
            double elevationRange = Math.Max(1, maxElevation - minElevation);
            double commonTopElevation = actualSections.Min(section => section.TopElevationMm);
            double commonBottomElevation = actualSections.Max(section => section.BottomElevationMm);
            double SectionTop(double station)
            {
                var profile = actualSections.FirstOrDefault(section => station >= section.StartMm && station <= section.EndMm)
                    ?? actualSections.OrderBy(section => Math.Abs((section.StartMm + section.EndMm) / 2 - station)).First();
                return top + (maxElevation - profile.TopElevationMm) * beamHeight / elevationRange;
            }
            double SectionBottom(double station)
            {
                var profile = actualSections.FirstOrDefault(section => station >= section.StartMm && station <= section.EndMm)
                    ?? actualSections.OrderBy(section => Math.Abs((section.StartMm + section.EndMm) / 2 - station)).First();
                return top + (maxElevation - profile.BottomElevationMm) * beamHeight / elevationRange;
            }
            double dimY = top - 36;
            bool fullBeamOverview = !(highlightEndMm > highlightStartMm && highlightStartMm >= 0);
            double axisY = Math.Min(h - 24, bottom + 96);
            double scale = (right - left) / beamLengthMm;
            var bgBrushInit = canvas.Background as SolidColorBrush;
            bool darkCanvas = bgBrushInit != null && (bgBrushInit.Color.R + bgBrushInit.Color.G + bgBrushInit.Color.B) < 384;
            var neutral = darkCanvas ? new SolidColorBrush(Color.FromRgb(203, 213, 225)) : new SolidColorBrush(Color.FromRgb(100, 116, 139));
            var thin = darkCanvas ? new SolidColorBrush(Color.FromRgb(100, 116, 139)) : new SolidColorBrush(Color.FromRgb(148, 163, 184));
            var concrete = darkCanvas ? new SolidColorBrush(Color.FromRgb(226, 232, 240)) : new SolidColorBrush(Color.FromRgb(239, 242, 246));
            var concreteEdge = darkCanvas ? new SolidColorBrush(Color.FromRgb(148, 163, 184)) : new SolidColorBrush(Color.FromRgb(112, 128, 148));
            var stirrup = darkCanvas
                ? new SolidColorBrush(Color.FromRgb(148, 163, 184))
                : new SolidColorBrush(Color.FromRgb(96, 106, 119));

            var visibleSupports = (supports ?? new List<ReinforceStraightBeamsCommand.BeamPreviewSupport>())
                .Where(s => s != null && s.EndMm >= 0 && s.StartMm <= beamLengthMm)
                .OrderBy(s => s.StartMm).ToList();

            var nodes = new List<double> { 0 };
            foreach (var support in visibleSupports)
            {
                double center = (support.StartMm + support.EndMm) * 0.5;
                if (center <= 150 || center >= beamLengthMm - 150) continue;
                if (!nodes.Any(x => Math.Abs(x - center) < 80)) nodes.Add(center);
            }
            nodes.Add(beamLengthMm);
            nodes = nodes.OrderBy(x => x).ToList();
            var cleanNodes = new List<double>();
            foreach (double node in nodes)
                if (cleanNodes.Count == 0 || node - cleanNodes[cleanNodes.Count - 1] > 80) cleanNodes.Add(node);
            if (cleanNodes.Count < 2) cleanNodes = new List<double> { 0, beamLengthMm };

            double X(double mm) => left + Math.Max(0, Math.Min(beamLengthMm, mm)) * scale;
            ReinforceStraightBeamsCommand.BeamPreviewSupport SupportAt(double mm)
            {
                return visibleSupports.OrderBy(s => Math.Abs((s.StartMm + s.EndMm) * 0.5 - mm)).FirstOrDefault(s =>
                    Math.Abs((s.StartMm + s.EndMm) * 0.5 - mm) < Math.Max(350, s.WidthMm * 0.75));
            }
            void AddDoubleArrow(double x1, double x2, double y, string label)
            {
                if (x2 - x1 < 9) return;
                canvas.Children.Add(new Line { X1 = x1, X2 = x2, Y1 = y, Y2 = y, Stroke = neutral, StrokeThickness = 1 });
                canvas.Children.Add(new Polygon
                {
                    Points = new PointCollection { new Point(x1, y), new Point(x1 + 7, y - 3.5), new Point(x1 + 7, y + 3.5) },
                    Fill = neutral
                });
                canvas.Children.Add(new Polygon
                {
                    Points = new PointCollection { new Point(x2, y), new Point(x2 - 7, y - 3.5), new Point(x2 - 7, y + 3.5) },
                    Fill = neutral
                });
                double spanPx = x2 - x1;
                string displayLabel = spanPx < 68 && label.EndsWith(" mm", StringComparison.Ordinal)
                    ? label.Substring(0, label.Length - 3)
                    : label;
                double boxW = Math.Max(40, Math.Min(96, spanPx - 2));
                var dimText = new TextBlock
                {
                    Text = displayLabel,
                    Width = boxW,
                    FontSize = spanPx < 60 ? 9 : 10,
                    Foreground = neutral,
                    TextAlignment = TextAlignment.Center,
                    Background = canvas.Background ?? Brushes.Transparent
                };
                Canvas.SetLeft(dimText, (x1 + x2) * 0.5 - boxW * 0.5);
                Canvas.SetTop(dimText, y - 18);
                canvas.Children.Add(dimText);
            }
            bool useShortSpanBadges = false;
            for (int si = 0; si < cleanNodes.Count - 1; si++)
            {
                if (X(cleanNodes[si + 1]) - X(cleanNodes[si]) < 56) { useShortSpanBadges = true; break; }
            }
            void AddSpanBadge(double center, int index, bool selected, double spanWidthPx)
            {
                double badgeW = Math.Max(34, Math.Min(useShortSpanBadges ? 46 : 72, spanWidthPx - 4));
                string caption = useShortSpanBadges ? ("N" + (index + 1)) : ("Nhịp " + (index + 1));
                var badgeBg = darkCanvas
                    ? (selected ? new SolidColorBrush(Color.FromRgb(38, 59, 89)) : new SolidColorBrush(Color.FromRgb(31, 41, 55)))
                    : (selected ? new SolidColorBrush(Color.FromRgb(235, 242, 255)) : Brushes.White);
                var badgeBorder = darkCanvas
                    ? (selected ? new SolidColorBrush(Color.FromRgb(59, 130, 246)) : new SolidColorBrush(Color.FromRgb(71, 85, 105)))
                    : (selected ? Blue : thin);
                var badgeText = darkCanvas
                    ? (selected ? new SolidColorBrush(Color.FromRgb(147, 197, 253)) : new SolidColorBrush(Color.FromRgb(226, 232, 240)))
                    : (selected ? Blue : Brushes.Black);
                var badge = new Border
                {
                    Width = badgeW, Height = 22,
                    Background = badgeBg,
                    BorderBrush = badgeBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Cursor = Cursors.Hand,
                    ToolTip = "Nhấn để zoom vào Nhịp " + (index + 1),
                    Child = new TextBlock
                    {
                        Text = caption,
                        Foreground = badgeText,
                        FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                        FontSize = 10,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextAlignment = TextAlignment.Center
                    }
                };
                Canvas.SetLeft(badge, center - badgeW * 0.5); Canvas.SetTop(badge, 4); canvas.Children.Add(badge);
            }
            double supportBottom = Math.Min(axisY - 28, bottom + 76);
            for (int i = 0; i < cleanNodes.Count; i++)
            {
                double x = X(cleanNodes[i]);
                var support = SupportAt(cleanNodes[i]);
                if (support == null) continue;
                if (support.Kind == "Dầm chính gối")
                {
                    double girderWidthMm = support.WidthMm > 0 ? support.WidthMm : 300;
                    double girderWidth = Math.Max(26, Math.Min(70, girderWidthMm * scale));
                    var girderFill = darkCanvas ? new SolidColorBrush(Color.FromRgb(30, 58, 138)) : new SolidColorBrush(Color.FromRgb(219, 234, 254));
                    var girderStroke = darkCanvas ? new SolidColorBrush(Color.FromRgb(96, 165, 250)) : Blue;
                    var girder = new Rectangle
                    {
                        Width = girderWidth, Height = beamHeight + 10,
                        Fill = girderFill, Stroke = girderStroke, StrokeThickness = 1.2,
                        StrokeDashArray = new DoubleCollection { 4, 2 },
                        Opacity = 0.6
                    };
                    Canvas.SetLeft(girder, x - girderWidth / 2); Canvas.SetTop(girder, top - 5);
                    canvas.Children.Add(girder);
                    AddCanvasText(canvas, "Dầm chính", x - 26, top - 24, girderStroke, 9);
                    continue;
                }
                if (support.Kind == "Dầm phụ giao" || support.Kind == "Dầm giao")
                {
                    double secondaryWidthMm = support.WidthMm > 0 ? support.WidthMm : 300;
                    double secondaryWidth = Math.Max(30, Math.Min(80, secondaryWidthMm * scale));
                    var secondaryColor = darkCanvas ? new SolidColorBrush(Color.FromRgb(245, 158, 11)) : Earth;
                    var secondary = new Rectangle { Width = secondaryWidth, Height = 10,
                        Fill = secondaryColor, Stroke = secondaryColor, StrokeThickness = 1 };
                    Canvas.SetLeft(secondary, x - secondaryWidth / 2); Canvas.SetTop(secondary, top - 9);
                    canvas.Children.Add(secondary);
                    AddCanvasText(canvas, "Dầm phụ", x - 24, top - 25, secondaryColor, 9);
                    continue;
                }
                if (support.Kind != "Cột giao" && support.Kind != "Móng giao") continue;
                double widthMm = support?.WidthMm > 0 ? support.WidthMm : 300;
                double supportWidth = Math.Max(22, Math.Min(46, widthMm * scale));
                double colLeft = x - supportWidth / 2;
                double colRight = x + supportWidth / 2;
                double colTop = bottom - 2;
                double colHeight = Math.Max(20, supportBottom - bottom + 12);
                double colBottom = colTop + colHeight;
                var column = new Rectangle
                {
                    Width = supportWidth,
                    Height = colHeight,
                    Fill = darkCanvas
                        ? new SolidColorBrush(Color.FromRgb(51, 65, 85))
                        : new SolidColorBrush(Color.FromRgb(232, 236, 241))
                };
                Canvas.SetLeft(column, colLeft); Canvas.SetTop(column, colTop); canvas.Children.Add(column);
                canvas.Children.Add(new Line { X1 = colLeft, X2 = colLeft, Y1 = colTop, Y2 = colBottom, Stroke = concreteEdge, StrokeThickness = 1 });
                canvas.Children.Add(new Line { X1 = colRight, X2 = colRight, Y1 = colTop, Y2 = colBottom, Stroke = concreteEdge, StrokeThickness = 1 });
                if (showColumnBreakLines)
                    RevitDraftingPrimitives.DrawBreakLineH(canvas, colLeft, colRight, colBottom, concreteEdge, 1.0, 4.0, 3.5, 3.5, breakLineSegments);
                else
                    canvas.Children.Add(new Line { X1 = colLeft, X2 = colRight, Y1 = colBottom, Y2 = colBottom, Stroke = concreteEdge, StrokeThickness = 1 });

                var axis = new Line { X1 = x, X2 = x, Y1 = dimY + 9, Y2 = axisY - 12, Stroke = thin, StrokeThickness = 0.8, StrokeDashArray = new DoubleCollection { 3, 3 } };
                canvas.Children.Add(axis);
            }

            foreach (var profile in actualSections)
            {
                double x1 = X(profile.StartMm), x2 = X(profile.EndMm);
                var body = new Polygon
                {
                    Points = new PointCollection
                    {
                        new Point(x1, SectionTop(profile.StartMm)),
                        new Point(x2, SectionTop(profile.EndMm)),
                        new Point(x2, SectionBottom(profile.EndMm)),
                        new Point(x1, SectionBottom(profile.StartMm))
                    },
                    Fill = concrete, Stroke = concreteEdge, StrokeThickness = 1.2
                };
                canvas.Children.Add(body);
                if (fullBeamOverview && x2 - x1 >= 82)
                {
                    double labelY = Math.Min(SectionTop(profile.StartMm), SectionTop(profile.EndMm)) - 15;
                    AddCanvasText(canvas, profile.WidthMm.ToString("0") + "×" + profile.HeightMm.ToString("0"),
                        (x1 + x2) * 0.5 - 24, labelY, neutral, 8);
                }
            }

            if (highlightEndMm > highlightStartMm && highlightStartMm >= 0)
            {
                double x1 = X(highlightStartMm), x2 = X(highlightEndMm);
                var selectedSpan = new Rectangle
                {
                    Width = Math.Max(0, x2 - x1), Height = bottom - top,
                    Fill = new SolidColorBrush(Color.FromArgb(58, 39, 99, 245)),
                    Stroke = Blue, StrokeThickness = 1.2
                };
                Canvas.SetLeft(selectedSpan, x1); Canvas.SetTop(selectedSpan, top); canvas.Children.Add(selectedSpan);
            }

            for (double px = left + 10; px < right - 4; px += 22)
                for (double py = top + 8 + ((int)((px - left) / 22) % 2) * 7; py < bottom - 5; py += 18)
                {
                    var grain = new Ellipse { Width = 1.5, Height = 1.5, Fill = new SolidColorBrush(Color.FromRgb(195, 202, 211)) };
                    Canvas.SetLeft(grain, px); Canvas.SetTop(grain, py); canvas.Children.Add(grain);
                }

            for (int i = 0; i < cleanNodes.Count; i++)
            {
                double x = X(cleanNodes[i]);
                var support = SupportAt(cleanNodes[i]);
                if (support == null || support.Kind != "Cột giao") continue;
                double supportWidthMm = support?.WidthMm > 0 ? support.WidthMm : 300;
                double supportWidth = Math.Max(22, Math.Min(46, supportWidthMm * scale));
                double capLeft = x - supportWidth / 2;
                double capRight = x + supportWidth / 2;
                double capTop = top - 9;
                double capBottom = capTop + 10;
                var columnCap = new Rectangle { Width = supportWidth, Height = 10, Fill = concrete };
                Canvas.SetLeft(columnCap, capLeft); Canvas.SetTop(columnCap, capTop); canvas.Children.Add(columnCap);
                canvas.Children.Add(new Line { X1 = capLeft, X2 = capLeft, Y1 = capTop, Y2 = capBottom, Stroke = concreteEdge, StrokeThickness = 1 });
                canvas.Children.Add(new Line { X1 = capRight, X2 = capRight, Y1 = capTop, Y2 = capBottom, Stroke = concreteEdge, StrokeThickness = 1 });
                if (showColumnBreakLines)
                    RevitDraftingPrimitives.DrawBreakLineH(canvas, capLeft, capRight, capTop, concreteEdge, 1.0, 4.0, 3.5, 3.5, breakLineSegments);
                else
                    canvas.Children.Add(new Line { X1 = capLeft, X2 = capRight, Y1 = capTop, Y2 = capTop, Stroke = concreteEdge, StrokeThickness = 1 });
                double columnDimY = bottom + (tiesVisible ? 48 : 24);
                canvas.Children.Add(new Line { X1 = x - supportWidth / 2, X2 = x - supportWidth / 2, Y1 = bottom + 3, Y2 = columnDimY, Stroke = thin, StrokeThickness = 0.7 });
                canvas.Children.Add(new Line { X1 = x + supportWidth / 2, X2 = x + supportWidth / 2, Y1 = bottom + 3, Y2 = columnDimY, Stroke = thin, StrokeThickness = 0.7 });
                AddDoubleArrow(x - supportWidth / 2, x + supportWidth / 2, columnDimY, supportWidthMm.ToString("0") + " mm");
            }

            var tieStations = new List<double>();
            if (tiesVisible)
            {
                double tieDiameterMm = rows.First(r => r.Key == "tie").Type == null ? 10 :
                    UnitUtils.ConvertFromInternalUnits(rows.First(r => r.Key == "tie").Type.BarNominalDiameter, UnitTypeId.Millimeters);
                double edgeMm = Math.Max(0, coverMm + tieDiameterMm / 2.0);
                var columns = visibleSupports.Where(s => s.Kind == "Cột giao" && s.EndMm > 0 && s.StartMm < beamLengthMm)
                    .OrderBy(s => s.StartMm).ToList();
                var tieSpans = new List<Tuple<double, double>>();
                if (columns.Count == 0)
                {
                    tieSpans.Add(Tuple.Create(edgeMm, Math.Max(edgeMm, beamLengthMm - edgeMm)));
                }
                else
                {
                    double start = edgeMm;
                    double minGap = Math.Max(50, coverMm * 2);
                    foreach (var support in columns)
                    {
                        double supportStart = Math.Max(0, support.StartMm);
                        double supportEnd = Math.Min(beamLengthMm, support.EndMm);
                        double end = Math.Max(0, supportStart - Math.Max(0, supportOffsetMm));
                        if (end - start >= minGap) tieSpans.Add(Tuple.Create(start, end));
                        start = Math.Min(beamLengthMm, supportEnd + Math.Max(0, supportOffsetMm));
                    }
                    double finalEnd = beamLengthMm - edgeMm;
                    if (finalEnd - start >= minGap) tieSpans.Add(Tuple.Create(start, finalEnd));
                    if (tieSpans.Count == 0) tieSpans.Add(Tuple.Create(edgeMm, Math.Max(edgeMm, beamLengthMm - edgeMm)));
                }
                foreach (Tuple<double, double> span in tieSpans)
                {
                    double start = span.Item1, end = span.Item2;
                    double zone = Math.Min(zoneLength, (end - start) / 2);
                    if (zonedTies && zone > 0)
                    {
                        AddRepresentativeStations(tieStations, start, start + zone, 3);
                        if (end - zone - (start + zone) > 0.1)
                            AddRepresentativeStations(tieStations, start + zone, end - zone, 3);
                        AddRepresentativeStations(tieStations, end - zone, end, 3);
                    }
                    else AddRepresentativeStations(tieStations, start, end, 9);
                }
                foreach (double mm in tieStations.Distinct())
                {
                    double x = X(mm);
                    canvas.Children.Add(new Line { X1 = x, X2 = x, Y1 = SectionTop(mm) + 8, Y2 = SectionBottom(mm) - 8, Stroke = stirrup, StrokeThickness = 0.85 });
                }
                foreach (var secondary in visibleSupports.Where(s => s.Kind == "Dầm phụ giao" || s.Kind == "Dầm giao"))
                {
                    double center = (secondary.StartMm + secondary.EndMm) * 0.5;
                    double width = secondary.WidthMm > 0 ? secondary.WidthMm : 300;
                    double height = secondary.HeightMm > 0 ? secondary.HeightMm : beamHeightMm;
                    double zone = Math.Min(beamLengthMm, width + 2 * height);
                    var supplementary = new List<double>();
                    AddRepresentativeStations(supplementary, Math.Max(0, center - zone / 2),
                        Math.Min(beamLengthMm, center + zone / 2), 5);
                    foreach (double mm in supplementary)
                    {
                        double x = X(mm);
                        canvas.Children.Add(new Line { X1 = x, X2 = x, Y1 = SectionTop(mm) + 8,
                            Y2 = SectionBottom(mm) - 8, Stroke = Earth, StrokeThickness = 1.6 });
                    }
                    double zoneMidX = X(Math.Max(0, Math.Min(beamLengthMm, center)));
                    double labelY = Math.Max(2, SectionTop(center) - 18);
                    AddCanvasText(canvas, "a50", zoneMidX - 11, labelY, Earth, 9.5);
                }
            }

            void DrawLayer(string key, double y, Brush color, bool topLayer)
            {
                BarRow row = rows.First(r => r.Key == key);
                if (row.Count <= 0) return;
                var dimensionedSegments = new HashSet<Tuple<double, double>>();
                var bars = row.Bars.Count > 0
                    ? row.Bars.Take(12).ToList()
                    : new List<BarGeometry> { new BarGeometry { StartMm = row.StartMm, EndMm = row.EndMm, LeftHookMm = row.LeftHookMm, RightHookMm = row.RightHookMm } };
                for (int i = 0; i < bars.Count; i++)
                {
                    BarGeometry bar = bars[i];
                    if (bar.EndMm <= bar.StartMm) continue;
                    bool splitBySpan = key == "top2" || key == "bottom1" || key == "bottom2";
                    var segments = new List<Tuple<double, double>>();
                    if (splitBySpan)
                    {
                        for (int span = 0; span < cleanNodes.Count - 1; span++)
                        {
                            double segmentStart = Math.Max(bar.StartMm, cleanNodes[span]);
                            double segmentEnd = Math.Min(bar.EndMm, cleanNodes[span + 1]);
                            if (segmentEnd - segmentStart >= 50) segments.Add(Tuple.Create(segmentStart, segmentEnd));
                        }
                    }
                    else segments.Add(Tuple.Create(bar.StartMm, bar.EndMm));
                    double offset = (i - (bars.Count - 1) / 2.0) * 1.8;
                    double hook = 8;
                    foreach (Tuple<double, double> segment in segments)
                    {
                        double x1 = X(segment.Item1), x2 = X(segment.Item2);
                        double lineY = y + offset;
                        double topLeg = topLayer && (key != "top" || bar.HookDownMm > 0) ? Math.Min(Math.Max(0, bar.HookDownMm * scale), Math.Max(0, bottom - lineY - 4)) : hook;
                        double leftLeg = segment.Item1 <= 1e-6 ? topLeg : 0;
                        double rightLeg = segment.Item2 >= beamLengthMm - 1e-6 ? topLeg : 0;
                        double leftFoot = key == "top" ? Math.Min(Math.Max(0, bar.LeftHookMm * scale), Math.Max(0, x2 - x1 - 5)) : 0;
                        double rightFoot = key == "top" ? Math.Min(Math.Max(0, bar.RightHookMm * scale), Math.Max(0, x2 - x1 - 5)) : 0;
                        bool isSelectedBar = row == activeRow && i == row.SelectedBarIndex;
                        var steel = new Polyline
                        {
                            Stroke = color,
                            StrokeThickness = isSelectedBar ? 3 : (key == "top" || key == "bottom" ? 2.2 : 1.5),
                            StrokeLineJoin = PenLineJoin.Round,
                            Cursor = Cursors.Hand,
                            ToolTip = row.Caption + " · Thanh " + (i + 1) + "/" + bars.Count + " (" +
                                bar.StartMm.ToString("0") + "–" + bar.EndMm.ToString("0") + " mm) — Nhấn để chọn, kéo hai đầu để chỉnh, Delete để xóa",
                            Tag = new RenderedBarInfo
                            {
                                Row = row,
                                BarIndex = i,
                                StartX = x1,
                                EndX = x2,
                                Y = lineY,
                                Left = left,
                                Scale = scale,
                                BeamLengthMm = beamLengthMm,
                                HasStartHandle = !splitBySpan || Math.Abs(segment.Item1 - bar.StartMm) < 1,
                                HasEndHandle = !splitBySpan || Math.Abs(segment.Item2 - bar.EndMm) < 1
                            },
                            Points = topLayer
                                ? new PointCollection { new Point(x1 + leftFoot, lineY + leftLeg), new Point(x1, lineY + leftLeg), new Point(x1, lineY), new Point(x2, lineY), new Point(x2, lineY + rightLeg), new Point(x2 - rightFoot, lineY + rightLeg) }
                                : new PointCollection { new Point(x1, lineY - hook), new Point(x1, lineY), new Point(x2, lineY), new Point(x2, lineY - hook) }
                        };
                        if (isSelectedBar) System.Windows.Controls.Panel.SetZIndex(steel, 10);
                        canvas.Children.Add(steel);
                            if (!fullBeamOverview && (key == "top1" || key == "top2" || key == "bottom1" || key == "bottom2") &&
                                dimensionedSegments.Add(segment))
                            {
                                double layerOffset = key.EndsWith("2", StringComparison.Ordinal) ? 44 : 0;
                                double dimensionY = topLayer ? top - 32 - layerOffset : bottom + 38 + layerOffset;
                                double startAxis = cleanNodes.OrderBy(node => Math.Abs(node - segment.Item1)).First();
                                double endAxis = cleanNodes.OrderBy(node => Math.Abs(node - segment.Item2)).First();
                                if (Math.Abs(startAxis - segment.Item1) > 1)
                                {
                                    canvas.Children.Add(new Line { X1 = X(startAxis), X2 = X(startAxis), Y1 = y, Y2 = dimensionY, Stroke = color, StrokeThickness = 0.6 });
                                    canvas.Children.Add(new Line { X1 = x1, X2 = x1, Y1 = y, Y2 = dimensionY, Stroke = color, StrokeThickness = 0.6 });
                                    DrawDimension(canvas, Math.Min(X(startAxis), x1), Math.Max(X(startAxis), x1),
                                        dimensionY, Math.Abs(segment.Item1 - startAxis).ToString("0") + " mm", -4);
                                }
                                if (Math.Abs(endAxis - segment.Item2) > 1)
                                {
                                    double endDimensionY = dimensionY - (startAxis == endAxis ? 18 : 0);
                                    canvas.Children.Add(new Line { X1 = X(endAxis), X2 = X(endAxis), Y1 = y, Y2 = endDimensionY, Stroke = color, StrokeThickness = 0.6 });
                                    canvas.Children.Add(new Line { X1 = x2, X2 = x2, Y1 = y, Y2 = endDimensionY, Stroke = color, StrokeThickness = 0.6 });
                                    DrawDimension(canvas, Math.Min(X(endAxis), x2), Math.Max(X(endAxis), x2),
                                        endDimensionY, Math.Abs(segment.Item2 - endAxis).ToString("0") + " mm", -4);
                                }
                            }
                        if (row == activeRow && i == row.SelectedBarIndex)
                        {
                            if (topLayer && leftLeg > 0)
                                DrawVerticalDimension(canvas, x1 - 22, y, y + leftLeg, bar.HookDownMm > 0 ? bar.HookDownMm.ToString("0") + " mm" : "90°", labelOnRight: false);
                            if (topLayer && rightLeg > 0)
                                DrawVerticalDimension(canvas, x2 + 22, y, y + rightLeg, bar.HookDownMm > 0 ? bar.HookDownMm.ToString("0") + " mm" : "90°", labelOnRight: true);
                            var handleXs = new List<double>();
                            if (!splitBySpan || Math.Abs(segment.Item1 - bar.StartMm) < 1) handleXs.Add(x1);
                            if (!splitBySpan || Math.Abs(segment.Item2 - bar.EndMm) < 1) handleXs.Add(x2);
                            foreach (double handleX in handleXs)
                            {
                                var handle = new Ellipse { Width = 12, Height = 12, Fill = Brushes.White, Stroke = color, StrokeThickness = 2, Cursor = Cursors.SizeWE, ToolTip = "Kéo để chỉnh chiều dài" };
                                System.Windows.Controls.Panel.SetZIndex(handle, 12);
                                Canvas.SetLeft(handle, handleX - 6); Canvas.SetTop(handle, lineY - 6);
                                canvas.Children.Add(handle);
                            }
                        }
                    }
                }
            }

            double topMainY = top + (maxElevation - commonTopElevation) * beamHeight / elevationRange + 16;
            double bottomMainY = top + (maxElevation - commonBottomElevation) * beamHeight / elevationRange - 16;
            var detailSteel = darkCanvas ? new SolidColorBrush(Color.FromRgb(203, 213, 225)) : MutedBlue;
            var topSteel = darkCanvas ? new SolidColorBrush(Color.FromRgb(96, 165, 250)) : Blue;
            var bottomSteel = darkCanvas ? new SolidColorBrush(Color.FromRgb(251, 146, 60)) : Teal;
            DrawLayer("top1", topMainY + 15, detailSteel, true);
            DrawLayer("top2", topMainY + 28, detailSteel, true);
            DrawLayer("top", topMainY, topSteel, true);
            DrawLayer("bottom1", bottomMainY - 15, detailSteel, false);
            DrawLayer("bottom2", bottomMainY - 28, detailSteel, false);
            DrawLayer("bottom", bottomMainY, bottomSteel, false);

            if (rows.First(r => r.Key == "side").Count > 0)
                canvas.Children.Add(new Line { X1 = left + 8, X2 = right - 8, Y1 = (top + bottom) / 2, Y2 = (top + bottom) / 2, Stroke = bottomSteel, StrokeThickness = 1.2 });


            for (int i = 0; i < cleanNodes.Count - 1; i++)
            {
                double start = cleanNodes[i], end = cleanNodes[i + 1];
                double x1 = X(start), x2 = X(end), center = (x1 + x2) * 0.5;
                bool selected = highlightEndMm > highlightStartMm &&
                    Math.Abs(start - highlightStartMm) < 100 && Math.Abs(end - highlightEndMm) < 100;
                AddSpanBadge(center, i, selected, x2 - x1);
                canvas.Children.Add(new Line { X1 = x1, X2 = x1, Y1 = dimY + 2, Y2 = top - 3, Stroke = thin, StrokeThickness = 0.8 });
                canvas.Children.Add(new Line { X1 = x2, X2 = x2, Y1 = dimY + 2, Y2 = top - 3, Stroke = thin, StrokeThickness = 0.8 });
                AddDoubleArrow(x1 + 3, x2 - 3, dimY, (end - start).ToString("N0") + " mm");
            }
            if (tiesVisible && !fullBeamOverview && tieStations.Count > 1)
            {
                double rangeStart = highlightEndMm > highlightStartMm && highlightStartMm >= 0 ? highlightStartMm : 0;
                double rangeEnd = highlightEndMm > highlightStartMm && highlightStartMm >= 0 ? highlightEndMm : beamLengthMm;
                var visibleTieStations = tieStations.Distinct().Where(mm => mm >= rangeStart && mm <= rangeEnd).OrderBy(mm => mm).ToList();
                if (visibleTieStations.Count < 2) visibleTieStations = tieStations.Distinct().OrderBy(mm => mm).ToList();
                var gap = visibleTieStations.Zip(visibleTieStations.Skip(1), (a, b) => new { A = a, B = b }).OrderByDescending(pair => pair.B - pair.A).FirstOrDefault();
                if (gap != null)
                {
                    double y = bottom + 19, x1 = X(gap.A), x2 = X(gap.B);
                    canvas.Children.Add(new Line { X1 = x1, X2 = x1, Y1 = bottom - 3, Y2 = y + 3, Stroke = stirrup, StrokeThickness = 0.8 });
                    canvas.Children.Add(new Line { X1 = x2, X2 = x2, Y1 = bottom - 3, Y2 = y + 3, Stroke = stirrup, StrokeThickness = 0.8 });
                    AddDoubleArrow(x1, x2, y, (gap.B - gap.A).ToString("0") + " mm");
                }
            }
            DrawVerticalDimension(canvas, left - 25, top, bottom, beamHeightMm.ToString("0") + " mm");

            // Put three cuts in every span: near the left support, at midspan and
            // near the right support. Equal reinforcement quantities share a name.
            var sectionMarkers = new List<SectionMarker>();
            var labelsByQuantity = new Dictionary<string, string>();
            bool overviewHasSingleCut = fullBeamOverview;
            int spanIndex = 0;
            foreach (var span in cleanNodes.Zip(cleanNodes.Skip(1), (start, end) => Tuple.Create(start, end)))
            {
                var fractions = overviewHasSingleCut ? new[] { 0.50 } : new[] { 0.12, 0.50, 0.88 };
                foreach (double fraction in fractions)
                {
                    double station = span.Item1 + (span.Item2 - span.Item1) * fraction;
                    string label;
                    if (overviewHasSingleCut)
                    {
                        label = "N" + (spanIndex + 1);
                        labelsByQuantity["overview-" + spanIndex] = label;
                    }
                    else
                    {
                        string quantityKey = SectionQuantityKey(rows, station);
                        if (!labelsByQuantity.TryGetValue(quantityKey, out label))
                        {
                            label = "MC-" + (labelsByQuantity.Count + 1);
                            labelsByQuantity[quantityKey] = label;
                        }
                    }
                    sectionMarkers.Add(new SectionMarker { Station = station, Label = label });
                    double sectionX = X(station);
                    if (!overviewHasSingleCut)
                    {
                        canvas.Children.Add(new Line { X1 = sectionX, X2 = sectionX, Y1 = top - 12, Y2 = bottom + 12,
                            Stroke = Blue, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 5, 3 } });
                        // One label per cut is sufficient; duplicate labels above
                        // and below the beam caused most of the visual collisions.
                        AddCanvasText(canvas, label, sectionX - 14, top - 27, Blue, 10);
                    }
                }
                spanIndex++;
            }
            var sectionSummaryBrush = darkCanvas ? new SolidColorBrush(Color.FromRgb(147, 197, 253)) : Blue;
            AddCanvasText(canvas, "Mặt cắt: " + sectionMarkers.Count + " vị trí · " + labelsByQuantity.Count + " kiểu",
                left, 31, sectionSummaryBrush, 10.5);
            canvas.Tag = sectionMarkers;

            canvas.Children.Add(new Line
            {
                X1 = left, X2 = right, Y1 = axisY, Y2 = axisY,
                Stroke = thin, StrokeThickness = 0.8
            });
            for (int i = 0; i < cleanNodes.Count; i++)
            {
                var axisSupport = SupportAt(cleanNodes[i]);
                if (axisSupport == null || axisSupport.Kind != "Cột giao") continue;
                double x = X(cleanNodes[i]);
                var leader = new Line { X1 = x, X2 = x, Y1 = supportBottom, Y2 = axisY - 10, Stroke = thin, StrokeThickness = 0.8 };
                canvas.Children.Add(leader);
                var bubbleFill = darkCanvas ? new SolidColorBrush(Color.FromRgb(31, 41, 55)) : Brushes.White;
                var bubbleFg = darkCanvas ? new SolidColorBrush(Color.FromRgb(241, 245, 249)) : Brushes.Black;
                var bubble = new Ellipse { Width = 22, Height = 22, Fill = bubbleFill, Stroke = neutral, StrokeThickness = 1 };
                Canvas.SetLeft(bubble, x - 11); Canvas.SetTop(bubble, axisY - 11); canvas.Children.Add(bubble);
                string axisName = SupportAt(cleanNodes[i])?.AxisLabel;
                if (string.IsNullOrWhiteSpace(axisName))
                    axisName = SupportAt(cleanNodes[i])?.Label ?? "?";
                double bubbleWidth = axisName.Length > 2 ? 42 : 28;
                bubble.Width = bubbleWidth; Canvas.SetLeft(bubble, x - bubbleWidth / 2);
                var axisText = new TextBlock { Text = axisName, Width = bubbleWidth, Height = 22, FontSize = 10, Foreground = bubbleFg, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ToolTip = SupportAt(cleanNodes[i])?.Label };
                Canvas.SetLeft(axisText, x - bubbleWidth / 2); Canvas.SetTop(axisText, axisY - 11); canvas.Children.Add(axisText);
            }
        }
        private static void DrawHook(Canvas canvas,double x,double y,double lengthMm,double scale,bool leftSide,double direction)
        {
            double length=Math.Max(0,Math.Min(400,lengthMm))*scale;
            if(length<=0)return;
            double endX=x+(leftSide?length:-length);
            var hook=new Polyline{Stroke=Blue,StrokeThickness=1.5,Points=new PointCollection{new System.Windows.Point(x,y),new System.Windows.Point(x,y+direction*8),new System.Windows.Point(endX,y+direction*8)}};
            canvas.Children.Add(hook);
        }

        private static void DrawBarDimension(Canvas canvas, double x1, double x2, double y, string label)
        {
            if (x2 - x1 < 20) return;
            var line = new Line { X1 = x1, X2 = x2, Y1 = y, Y2 = y, Stroke = new SolidColorBrush(Color.FromRgb(105,126,158)), StrokeThickness = 0.8 };
            canvas.Children.Add(line);
            foreach (double x in new[] { x1, x2 })
            {
                var tick = new Line { X1 = x, X2 = x, Y1 = y - 3, Y2 = y + 3, Stroke = new SolidColorBrush(Color.FromRgb(105,126,158)), StrokeThickness = 0.8 };
                canvas.Children.Add(tick);
            }
            AddCanvasText(canvas, label, (x1 + x2) / 2 - 20, y - 12, new SolidColorBrush(Color.FromRgb(72,96,134)), 8);
        }

        private static void AddReviewTag(Canvas canvas, string number, string text,
            double anchorX, double anchorY, double tagX, double tagY, Brush color)
        {
            canvas.Children.Add(new Line { X1 = anchorX, Y1 = anchorY, X2 = tagX + 9, Y2 = tagY + 9,
                Stroke = color, StrokeThickness = 0.8 });
            var circle = new Ellipse { Width = 18, Height = 18, Fill = Brushes.White,
                Stroke = color, StrokeThickness = 1 };
            Canvas.SetLeft(circle, tagX); Canvas.SetTop(circle, tagY); canvas.Children.Add(circle);
            var tag = new TextBlock { Text = number, Width = 18, Height = 18, Foreground = color,
                FontSize = 9, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent };
            Canvas.SetLeft(tag, tagX); Canvas.SetTop(tag, tagY + 1); canvas.Children.Add(tag);
            AddCanvasText(canvas, text, tagX + 22, tagY + 2, color, 8);
        }

        private static void AddCanvasText(Canvas canvas, string text, double left, double top, Brush foreground, double size)
        {
            var label = new TextBlock { Text = text, Foreground = foreground, FontSize = size, Background = canvas.Background ?? Brushes.Transparent };
            Canvas.SetLeft(label, left); Canvas.SetTop(label, top); canvas.Children.Add(label);
        }
    }
}
