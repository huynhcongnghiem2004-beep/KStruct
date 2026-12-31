using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Autodesk.Revit.DB;
using Grid = System.Windows.Controls.Grid;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public sealed class StairDrawingDialogResult
    {
        public StairDrawingOptions Options { get; set; }
        public List<StairRunDrawingInfo> SelectedRuns { get; set; } = new List<StairRunDrawingInfo>();
        public View SelectedViewTemplate { get; set; }
        public FamilySymbol SelectedTitleBlock { get; set; }
    }

    /// <summary>
    /// Hộp thoại WPF triển khai bản vẽ cầu thang BTCT (KL Stair Detailer):
    /// Nhận diện vế thang -> cấu hình mặt cắt, chế độ thép, ghi chú -> xem trước bố cục dàn trang Sheet.
    /// </summary>
    public sealed class StairDrawingWindow : Window
    {
        private sealed class TemplateItem
        {
            public View View { get; }
            public string Label { get; }
            public TemplateItem(View v, string label) { View = v; Label = label; }
            public override string ToString() => Label;
        }

        private sealed class TitleBlockItem
        {
            public FamilySymbol Symbol { get; }
            public string Label { get; }
            public TitleBlockItem(FamilySymbol s, string label) { Symbol = s; Label = label; }
            public override string ToString() => Label;
        }

        private readonly StairDrawingAnalysis _analysis;
        private readonly List<View> _templates;
        private readonly List<FamilySymbol> _titleBlocks;
        private bool _isDarkMode = true;

        private readonly List<(CheckBox chk, StairRunDrawingInfo run)> _runCheckboxes = new List<(CheckBox, StairRunDrawingInfo)>();
        private TextBox _txtCluster;
        private TextBox _txtRunPrefix;
        private ComboBox _cbScale;
        private ComboBox _cbViewKind;
        private ComboBox _cbTemplate;
        private ComboBox _cbRebarMode;
        private CheckBox _chkPlan2D;
        private CheckBox _chkDevSec2D;
        private CheckBox _chkRebarDiag2D;
        private CheckBox _chkModel3DSec;
        private CheckBox _chkSplit3Sheets;
        private CheckBox _chkInvertDir;
        private CheckBox _chkDims;
        private CheckBox _chkSpots;
        private CheckBox _chkTags;
        private CheckBox _chkSheet;
        private TextBox _txtSheetNumber;
        private TextBox _txtSheetName;
        private ComboBox _cbTitleBlock;
        private CheckBox _chkSchedule;
        private Canvas _sheetPreviewCanvas;
        private TextBlock _lblPreviewNote;
        private Border _leftCard;
        private Border _rightCard;

        public StairDrawingDialogResult DialogOutput { get; private set; }

        public StairDrawingWindow(
            IntPtr ownerHwnd,
            StairDrawingAnalysis analysis,
            List<View> templates,
            List<FamilySymbol> titleBlocks)
        {
            _analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
            _templates = templates ?? new List<View>();
            _titleBlocks = titleBlocks ?? new List<FamilySymbol>();

            Title = "KStruct - Tạo Bản Vẽ Cầu Thang BTCT (KL Stair Detailer)";
            Width = 1040;
            Height = 700;
            MinWidth = 920;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            new WindowInteropHelper(this).Owner = ownerHwnd;

            BuildUi();
            ApplyTheme();
            RefreshSheetPreview();
        }

        private void BuildUi()
        {
            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            var headerDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var titleStack = new StackPanel();
            titleStack.Children.Add(new TextBlock
            {
                Text = $"TRIỂN KHAI BẢN VẼ CẦU THANG — {_analysis.HostElement?.Name ?? "Chưa xác định"}",
                FontSize = 15,
                FontWeight = FontWeights.Bold
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = $"Nhận diện {_analysis.Runs.Count} vế thang. Tạo mặt cắt thuận tay phải (đầu thấp bên trái), Dim chuỗi ngang, Spot Elevation, Tag thép & Dàn trang.",
                FontSize = 11.5,
                Opacity = 0.82,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
            DockPanel.SetDock(titleStack, Dock.Left);
            headerDock.Children.Add(titleStack);

            var btnTheme = new Button
            {
                Content = "☀ Sáng / Âm bản",
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            btnTheme.Click += (s, e) => { _isDarkMode = !_isDarkMode; ApplyTheme(); RefreshSheetPreview(); };
            DockPanel.SetDock(btnTheme, Dock.Right);
            headerDock.Children.Add(btnTheme);

            Grid.SetRow(headerDock, 0);
            root.Children.Add(headerDock);

            // Body
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(410) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Card
            _leftCard = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12), BorderThickness = new Thickness(1) };
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var form = new StackPanel();

            form.Children.Add(new TextBlock { Text = "1. Vế thang nhận diện (chọn vế xuất mặt cắt):", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var run in _analysis.Runs)
            {
                var chk = new CheckBox
                {
                    Content = $"{run.RunKey} | Ngang: {run.HorizontalChainLabel} | hb={run.Geometry.WaistThicknessMm:0}mm | Thép: {run.ExistingRebarCount}",
                    IsChecked = true,
                    Margin = new Thickness(2, 2, 0, 3)
                };
                chk.Checked += (s, e) => RefreshSheetPreview();
                chk.Unchecked += (s, e) => RefreshSheetPreview();
                _runCheckboxes.Add((chk, run));
                form.Children.Add(chk);
            }

            // Mã cụm & mã vế
            _txtCluster = CreateTextBox("CT-01");
            _txtRunPrefix = CreateTextBox("THANG-");
            AddTwoCol(form, "Mã cụm cầu thang:", _txtCluster, "Tiền tố mã vế:", _txtRunPrefix);

            form.Children.Add(new TextBlock { Text = "Bộ 3 bản vẽ chuẩn (theo mẫu PDF KC-01 / KC-02 / KC-03):", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 3) });
            _chkPlan2D = new CheckBox { Content = "KC-01: Mặt bằng định vị cầu thang (đánh số bậc, mũi tên, Dim)", IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
            _chkDevSec2D = new CheckBox { Content = "KC-02: Mặt cắt khai triển theo đường đi (duỗi thẳng, cao độ)", IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
            _chkRebarDiag2D = new CheckBox { Content = "KC-03: Sơ đồ cốt thép (T1..T5) & Bảng thống kê mẫu", IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
            _chkModel3DSec = new CheckBox { Content = "Tạo thêm mặt cắt 3D thật (ViewSection) trên mô hình", IsChecked = false, Margin = new Thickness(0, 2, 0, 6) };
            _chkPlan2D.Checked += (s, e) => RefreshSheetPreview();
            _chkPlan2D.Unchecked += (s, e) => RefreshSheetPreview();
            _chkDevSec2D.Checked += (s, e) => RefreshSheetPreview();
            _chkDevSec2D.Unchecked += (s, e) => RefreshSheetPreview();
            _chkRebarDiag2D.Checked += (s, e) => RefreshSheetPreview();
            _chkRebarDiag2D.Unchecked += (s, e) => RefreshSheetPreview();
            form.Children.Add(_chkPlan2D);
            form.Children.Add(_chkDevSec2D);
            form.Children.Add(_chkRebarDiag2D);
            form.Children.Add(_chkModel3DSec);

            // Tỷ lệ & Loại View
            _cbScale = new ComboBox { Height = 26, Margin = new Thickness(0, 2, 0, 6) };
            _cbScale.Items.Add("1:20 (chuẩn chi tiết)");
            _cbScale.Items.Add("1:25");
            _cbScale.Items.Add("1:50");
            _cbScale.SelectedIndex = 0;

            _cbViewKind = new ComboBox { Height = 26, Margin = new Thickness(0, 2, 0, 6) };
            _cbViewKind.Items.Add("Section (Mặt cắt kết cấu)");
            _cbViewKind.Items.Add("Detail View");
            _cbViewKind.SelectedIndex = 0;
            AddTwoCol(form, "Tỷ lệ mặt cắt:", _cbScale, "Loại View:", _cbViewKind);

            // View Template
            _cbTemplate = new ComboBox { Height = 26, Margin = new Thickness(0, 2, 0, 6) };
            _cbTemplate.Items.Add(new TemplateItem(null, "(Không gắn View Template)"));
            int bestTplIdx = 0;
            for (int i = 0; i < _templates.Count; i++)
            {
                _cbTemplate.Items.Add(new TemplateItem(_templates[i], _templates[i].Name));
                if (bestTplIdx == 0 && _templates[i].Name.IndexOf("Thang", StringComparison.OrdinalIgnoreCase) >= 0)
                    bestTplIdx = i + 1;
            }
            _cbTemplate.SelectedIndex = bestTplIdx;
            AddLabeled(form, "View Template mặt cắt:", _cbTemplate);

            // Chế độ thép
            _cbRebarMode = new ComboBox { Height = 26, Margin = new Thickness(0, 2, 0, 6) };
            _cbRebarMode.Items.Add("Chỉ đọc & tag thép có sẵn (mặc định)");
            _cbRebarMode.Items.Add("Bỏ qua thép (chỉ xuất hình học & Dim)");
            _cbRebarMode.Items.Add("Tạo cốt thép 3D chuẩn TCVN trước khi xuất");
            _cbRebarMode.SelectedIndex = 0;
            _cbRebarMode.SelectionChanged += (s, e) => RefreshSheetPreview();
            AddLabeled(form, "Chế độ xử lý cốt thép:", _cbRebarMode);

            _chkInvertDir = new CheckBox { Content = "Đảo hướng nhìn mặt cắt (đầu cao bên trái)", IsChecked = false, Margin = new Thickness(0, 2, 0, 4) };
            _chkDims = new CheckBox { Content = "Ghi chuỗi Dim ngang, tổng ngang, chênh cao & dày bản hb", IsChecked = true, Margin = new Thickness(0, 2, 0, 3) };
            _chkSpots = new CheckBox { Content = "Đặt Spot Elevation tại mặt bản kết cấu", IsChecked = true, Margin = new Thickness(0, 2, 0, 3) };
            _chkTags = new CheckBox { Content = "Gắn Rebar Tag cho các thanh thép cắt qua mặt cắt", IsChecked = true, Margin = new Thickness(0, 2, 0, 6) };
            form.Children.Add(_chkInvertDir);
            form.Children.Add(_chkDims);
            form.Children.Add(_chkSpots);
            form.Children.Add(_chkTags);

            // Dàn trang Sheet
            form.Children.Add(new TextBlock { Text = "2. Dàn trang & Bảng thống kê thép:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
            _chkSheet = new CheckBox { Content = "Tự động tạo tờ bản vẽ (ViewSheet) và dàn Viewport", IsChecked = true, Margin = new Thickness(0, 2, 0, 3) };
            _chkSheet.Checked += (s, e) => RefreshSheetPreview();
            _chkSheet.Unchecked += (s, e) => RefreshSheetPreview();
            form.Children.Add(_chkSheet);

            _chkSplit3Sheets = new CheckBox { Content = "Tách 3 tờ A3 riêng (KC-01 / KC-02 / KC-03) đúng mẫu PDF", IsChecked = true, Margin = new Thickness(16, 0, 0, 4) };
            _chkSplit3Sheets.Checked += (s, e) => RefreshSheetPreview();
            _chkSplit3Sheets.Unchecked += (s, e) => RefreshSheetPreview();
            form.Children.Add(_chkSplit3Sheets);

            _txtSheetNumber = CreateTextBox("KC-01");
            _txtSheetName = CreateTextBox("CHI TIẾT CẦU THANG BỘ");
            AddTwoCol(form, "Số hiệu tờ:", _txtSheetNumber, "Tên tờ bản vẽ:", _txtSheetName);

            _cbTitleBlock = new ComboBox { Height = 26, Margin = new Thickness(0, 2, 0, 6) };
            _cbTitleBlock.Items.Add(new TitleBlockItem(null, "(Không dùng khung tên / Sheet trống)"));
            int bestTbIdx = _titleBlocks.Count > 0 ? 1 : 0;
            for (int i = 0; i < _titleBlocks.Count; i++)
            {
                string label = $"{_titleBlocks[i].FamilyName} : {_titleBlocks[i].Name}";
                _cbTitleBlock.Items.Add(new TitleBlockItem(_titleBlocks[i], label));
                if (label.IndexOf("A1", StringComparison.OrdinalIgnoreCase) >= 0)
                    bestTbIdx = i + 1;
            }
            _cbTitleBlock.SelectedIndex = bestTbIdx;
            AddLabeled(form, "Khung tên (Title Block):", _cbTitleBlock);

            _chkSchedule = new CheckBox { Content = "Tạo & đặt Bảng thống kê cốt thép (Structural Rebar Schedule)", IsChecked = true, Margin = new Thickness(0, 2, 0, 4) };
            _chkSchedule.Checked += (s, e) => RefreshSheetPreview();
            _chkSchedule.Unchecked += (s, e) => RefreshSheetPreview();
            form.Children.Add(_chkSchedule);

            scroll.Content = form;
            _leftCard.Child = scroll;
            Grid.SetColumn(_leftCard, 0);
            body.Children.Add(_leftCard);

            // Right Card: Sheet Layout Preview
            _rightCard = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12), BorderThickness = new Thickness(1) };
            var rightDock = new DockPanel();
            var rightTitle = new TextBlock
            {
                Text = "XEM TRƯỚC BỐ CỤC DÀN TRANG (A1 NGANG: 01 / 03 TRÊN • 02 / BẢNG THÉP DƯỚI)",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            };
            DockPanel.SetDock(rightTitle, Dock.Top);
            rightDock.Children.Add(rightTitle);

            _lblPreviewNote = new TextBlock { FontSize = 11, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(_lblPreviewNote, Dock.Bottom);
            rightDock.Children.Add(_lblPreviewNote);

            _sheetPreviewCanvas = new Canvas { ClipToBounds = true };
            _sheetPreviewCanvas.SizeChanged += (s, e) => RefreshSheetPreview();
            rightDock.Children.Add(_sheetPreviewCanvas);

            _rightCard.Child = rightDock;
            Grid.SetColumn(_rightCard, 2);
            body.Children.Add(_rightCard);

            Grid.SetRow(body, 1);
            root.Children.Add(body);

            // Footer
            var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var btnCancel = new Button { Content = "Hủy", Width = 90, Height = 32, IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
            var btnOk = new Button { Content = "Tạo Bản Vẽ Cầu Thang", Width = 175, Height = 32, IsDefault = true, FontWeight = FontWeights.Bold };
            btnOk.Click += OnSubmit;
            footer.Children.Add(btnCancel);
            footer.Children.Add(btnOk);

            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Content = root;
        }

        private TextBox CreateTextBox(string def)
        {
            var tb = new TextBox { Height = 26, Text = def, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(0, 2, 0, 6) };
            tb.TextChanged += (s, e) => RefreshSheetPreview();
            return tb;
        }

        private static void AddLabeled(StackPanel parent, string label, UIElement ctrl)
        {
            parent.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 2) });
            parent.Children.Add(ctrl);
        }

        private static void AddTwoCol(StackPanel parent, string l1, UIElement c1, string l2, UIElement c2)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var s1 = new StackPanel();
            s1.Children.Add(new TextBlock { Text = l1, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 2) });
            s1.Children.Add(c1);
            Grid.SetColumn(s1, 0);

            var s2 = new StackPanel();
            s2.Children.Add(new TextBlock { Text = l2, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 2) });
            s2.Children.Add(c2);
            Grid.SetColumn(s2, 2);

            g.Children.Add(s1);
            g.Children.Add(s2);
            parent.Children.Add(g);
        }

        private void ApplyTheme()
        {
            Background = BrushFrom(_isDarkMode ? "#0B1120" : "#F8FAFC");
            Foreground = BrushFrom(_isDarkMode ? "#F1F5F9" : "#0F172A");
            _leftCard.Background = BrushFrom(_isDarkMode ? "#131C2E" : "#FFFFFF");
            _leftCard.BorderBrush = BrushFrom(_isDarkMode ? "#24324D" : "#CBD5E1");
            _rightCard.Background = BrushFrom(_isDarkMode ? "#131C2E" : "#FFFFFF");
            _rightCard.BorderBrush = BrushFrom(_isDarkMode ? "#24324D" : "#CBD5E1");
            _sheetPreviewCanvas.Background = BrushFrom(_isDarkMode ? "#090E1A" : "#E2E8F0");
        }

        private static SolidColorBrush BrushFrom(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex);

        private void RefreshSheetPreview()
        {
            if (_sheetPreviewCanvas == null) return;
            _sheetPreviewCanvas.Children.Clear();

            double cw = _sheetPreviewCanvas.ActualWidth;
            double ch = _sheetPreviewCanvas.ActualHeight;
            if (cw < 100 || ch < 100) return;

            string prefix = string.IsNullOrWhiteSpace(_txtRunPrefix?.Text) ? "THANG-" : _txtRunPrefix.Text.Trim();
            var selectedKeys = _runCheckboxes
                .Where(x => x.chk.IsChecked == true)
                .Select(x => $"{prefix}{x.run.FlightIndex:00}")
                .ToList();

            bool includeSched = _chkSchedule?.IsChecked == true && (_cbRebarMode?.SelectedIndex ?? 0) != 1;
            var placements = StairSheetLayoutPlanner.PlanLayout(selectedKeys, includeSched, 841.0, 594.0);
            var sheet0 = placements.Where(p => p.SheetIndex == 0).ToList();
            int totalSheets = placements.Count > 0 ? placements.Max(p => p.SheetIndex) + 1 : 0;

            double pad = 24.0;
            double scale = Math.Min((cw - 2 * pad) / 841.0, (ch - 2 * pad) / 594.0);
            double offX = 0.5 * (cw - 841.0 * scale);
            double offY = 0.5 * (ch - 594.0 * scale);

            // Khung giấy A1
            var paperRect = new System.Windows.Shapes.Rectangle
            {
                Width = 841.0 * scale,
                Height = 594.0 * scale,
                Fill = BrushFrom(_isDarkMode ? "#0F172A" : "#FFFFFF"),
                Stroke = BrushFrom(_isDarkMode ? "#64748B" : "#334155"),
                StrokeThickness = 1.6
            };
            Canvas.SetLeft(paperRect, offX);
            Canvas.SetTop(paperRect, offY);
            _sheetPreviewCanvas.Children.Add(paperRect);

            // Khung tên bên phải (120mm)
            var tbRect = new System.Windows.Shapes.Rectangle
            {
                Width = 115.0 * scale,
                Height = 544.0 * scale,
                Fill = BrushFrom(_isDarkMode ? "#1E293B" : "#F1F5F9"),
                Stroke = BrushFrom("#475569"),
                StrokeThickness = 1.0
            };
            Canvas.SetLeft(tbRect, offX + (841.0 - 135.0) * scale);
            Canvas.SetTop(tbRect, offY + 25.0 * scale);
            _sheetPreviewCanvas.Children.Add(tbRect);

            // Vẽ các ô Viewport / Schedule trên tờ 01
            foreach (var slot in sheet0)
            {
                double x = offX + (slot.CenterXMm - 0.5 * slot.SlotWidthMm) * scale;
                double y = offY + (594.0 - (slot.CenterYMm + 0.5 * slot.SlotHeightMm)) * scale;
                double w = slot.SlotWidthMm * scale;
                double h = slot.SlotHeightMm * scale;

                var box = new System.Windows.Shapes.Rectangle
                {
                    Width = w,
                    Height = h,
                    Fill = BrushFrom(slot.IsSchedule ? (_isDarkMode ? "#1E293B" : "#FEF3C7") : (_isDarkMode ? "#172554" : "#E0F2FE")),
                    Stroke = BrushFrom(slot.IsSchedule ? "#F59E0B" : "#38BDF8"),
                    StrokeThickness = 1.4,
                    StrokeDashArray = new DoubleCollection { 4, 2 }
                };
                Canvas.SetLeft(box, x);
                Canvas.SetTop(box, y);
                _sheetPreviewCanvas.Children.Add(box);

                var lbl = new TextBlock
                {
                    Text = slot.Title,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFrom(slot.IsSchedule ? "#FBBF24" : "#38BDF8")
                };
                Canvas.SetLeft(lbl, x + 8);
                Canvas.SetTop(lbl, y + 6);
                _sheetPreviewCanvas.Children.Add(lbl);
            }

            _lblPreviewNote.Text = _chkSheet?.IsChecked == true
                ? $"Dự kiến tạo {selectedKeys.Count} mặt cắt dọc{(includeSched ? " + 1 Bảng thống kê thép" : "")}, dàn trên {Math.Max(1, totalSheets)} tờ (tờ đầu: {_txtSheetNumber?.Text})."
                : $"Chế độ không dàn Sheet: chỉ tạo {selectedKeys.Count} mặt cắt dọc{(includeSched ? " + 1 Bảng thống kê thép" : "")}.";
        }

        private void OnSubmit(object sender, RoutedEventArgs e)
        {
            var selectedRuns = _runCheckboxes.Where(x => x.chk.IsChecked == true).Select(x => x.run).ToList();
            if (selectedRuns.Count == 0)
            {
                MessageBox.Show("Vui lòng chọn ít nhất một vế thang để triển khai bản vẽ.", "KStruct", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string prefix = string.IsNullOrWhiteSpace(_txtRunPrefix.Text) ? "THANG-" : _txtRunPrefix.Text.Trim();
            foreach (var r in selectedRuns)
                r.RunKey = $"{prefix}{r.FlightIndex:00}";

            int scale = _cbScale.SelectedIndex == 1 ? 25 : (_cbScale.SelectedIndex == 2 ? 50 : 20);
            var tplItem = _cbTemplate.SelectedItem as TemplateItem;
            var tbItem = _cbTitleBlock.SelectedItem as TitleBlockItem;

            DialogOutput = new StairDrawingDialogResult
            {
                SelectedRuns = selectedRuns,
                SelectedViewTemplate = tplItem?.View,
                SelectedTitleBlock = tbItem?.Symbol,
                Options = new StairDrawingOptions
                {
                    ClusterCode = string.IsNullOrWhiteSpace(_txtCluster.Text) ? "CT-01" : _txtCluster.Text.Trim(),
                    RunCodePrefix = prefix,
                    ViewScale = scale,
                    CreatePlanDraftingView = _chkPlan2D.IsChecked == true,
                    CreateDevelopedSectionDraftingView = _chkDevSec2D.IsChecked == true,
                    CreateRebarDiagramDraftingView = _chkRebarDiag2D.IsChecked == true,
                    CreateModel3DSections = _chkModel3DSec.IsChecked == true,
                    UseSectionViewInsteadOfDetail = _cbViewKind.SelectedIndex == 0,
                    InvertViewDirection = _chkInvertDir.IsChecked == true,
                    RebarMode = (StairDrawingRebarMode)Math.Max(0, _cbRebarMode.SelectedIndex),
                    CreateDimensions = _chkDims.IsChecked == true,
                    CreateSpotElevations = _chkSpots.IsChecked == true,
                    CreateRebarTags = _chkTags.IsChecked == true,
                    CreateSheet = _chkSheet.IsChecked == true,
                    SplitIntoThreeA3Sheets = _chkSplit3Sheets.IsChecked == true,
                    SheetNumber = string.IsNullOrWhiteSpace(_txtSheetNumber.Text) ? "KC-01" : _txtSheetNumber.Text.Trim(),
                    SheetName = string.IsNullOrWhiteSpace(_txtSheetName.Text) ? "CHI TIẾT CẦU THANG BỘ" : _txtSheetName.Text.Trim(),
                    CreateRebarSchedule = _chkSchedule.IsChecked == true
                }
            };

            DialogResult = true;
        }
    }
}
