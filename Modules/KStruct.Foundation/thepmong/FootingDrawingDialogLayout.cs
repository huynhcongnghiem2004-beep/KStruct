using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Transform = Autodesk.Revit.DB.Transform;
using Grid = System.Windows.Controls.Grid;
using Point = System.Windows.Point;
using WpfVisibility = System.Windows.Visibility;
using WpfLine = System.Windows.Shapes.Line;
using WpfRect = System.Windows.Shapes.Rectangle;
using WpfEllipse = System.Windows.Shapes.Ellipse;
using WpfPolyline = System.Windows.Shapes.Polyline;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal sealed partial class FootingDrawingSettingsWindow
    {
        private readonly List<Tuple<CheckBox, FamilyInstance, bool>> _hostChoices = new List<Tuple<CheckBox, FamilyInstance, bool>>();
        private readonly ComboBox _sourcePlan = new ComboBox();
        private readonly CheckBox _remember = new CheckBox { Content = "Tự nhớ cho project này", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        private readonly CheckBox _templateOnce = new CheckBox { Content = "Chỉ sao chép template (không liên kết)" };
        private readonly CheckBox _beamBreaks = new CheckBox { Content = "Đặt Breakline tại dầm cắt biên crop", IsChecked = true };
        private readonly CheckBox _reverseBreak = new CheckBox { Content = "Đảo phía che của Breakline" };
        private readonly ComboBox _breakLine = new ComboBox();
        private readonly TextBox _breakPadding = new TextBox { Text = "1" };
        private readonly CheckBox _fourSides = new CheckBox { Content = "Dim hai lớp × bốn cạnh", IsChecked = true };
        private readonly CheckBox _reverseX = new CheckBox { Content = "Đảo chiều A–A" };
        private readonly CheckBox _reverseY = new CheckBox { Content = "Đảo chiều B–B" };
        private readonly TextBox _sectionDepth = new TextBox { Text = "100" };
        private readonly CheckBox _autoSectionX = new CheckBox
            { Content = "Tự căn A–A qua hàng tim cọc", IsChecked = true };
        private readonly CheckBox _autoSectionY = new CheckBox
            { Content = "Tự căn B–B qua hàng tim cọc", IsChecked = true };
        private readonly TextBox _sectionXOffset = new TextBox { Text = "0" };
        private readonly TextBox _sectionYOffset = new TextBox { Text = "0" };
        private readonly TextBox _dimOffset = new TextBox { Text = "8" };
        private readonly TextBox _dimGap = new TextBox { Text = "6.5" };
        private readonly TextBox _reserveRight = new TextBox { Text = "70" };
        private readonly TextBox _reserveBottom = new TextBox { Text = "35" };
        private readonly TextBox _sheetMargin = new TextBox { Text = "10" };
        private readonly CheckBox _rebarSchedule = new CheckBox { Content = "Tạo bảng thống kê cốt thép (lọc theo Mark)", IsChecked = true, Margin = new Thickness(0, 6, 0, 2) };
        private readonly TextBox _scheduleWidth = new TextBox { Text = "120" };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        private readonly TextBlock _hostSummary = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        private readonly TextBlock _layerSummary = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, FontWeight = FontWeights.SemiBold };
        private readonly TextBlock _tagDetectNote = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
        private readonly TextBlock _previewSubtitle = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5 };
        private readonly TextBlock _revitScaleBadge = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        private readonly TextBlock _revitCutBadge = new TextBlock { FontSize = 11.5 };
        private UIElement _sourcePlanWrap;
        private UIElement _sectionXOffsetWrap;
        private UIElement _sectionYOffsetWrap;
        private UIElement _planTopDetailWrap;
        private UIElement _newSheetFields;
        private UIElement _existingSheetField;
        private UIElement _breakFields;
        private UIElement _planBendingFields;
        private UIElement _plan2DFields;
        private UIElement _pile2DFields;
        private UIElement _advancedPanel;
        private Button _toggleAdvancedBtn;
        private bool _advancedVisible;
        private Button _modeSheetBtn;
        private Button _modePlanBotBtn;
        private Button _modePlanTopBtn;
        private Button _modeSectionABtn;
        private Button _modeSectionBBtn;
        private Border _previewPaper;
        private Border _previewWorkspace;
        private readonly ScaleTransform _previewScale = new ScaleTransform(1.0, 1.0);
        private readonly TranslateTransform _previewPan = new TranslateTransform(0.0, 0.0);
        private bool _isPanningPreview;
        private Point _panStart;
        private string _previewMode = "sheet"; // "sheet" | "planBot" | "planTop" | "sectionA" | "sectionB"
        private FamilyInstance _previewHost;
        private readonly Dictionary<long, List<XYZ>> _previewVertices = new Dictionary<long, List<XYZ>>();
        private readonly Dictionary<long, List<List<XYZ>>> _previewBars = new Dictionary<long, List<List<XYZ>>>();
        private readonly Dictionary<long, List<XYZ>> _previewPiles = new Dictionary<long, List<XYZ>>();
        internal bool RequestSelection { get; private set; }
        private IList<FamilyInstance> CheckedFootings => _hostChoices.Where(x => x.Item1.IsChecked == true).Select(x => x.Item2).ToList();
        private string SessionKey => _doc.ProjectInformation.UniqueId + "|" +
            (string.IsNullOrWhiteSpace(_doc.PathName) ? _doc.Title : _doc.PathName).ToUpperInvariant();

        private UIElement BuildMockupLayout(IList<FamilyInstance> footings)
        {
            var root = new Grid { Margin = new Thickness(10) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Compact Header
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2 columns
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // 1. Compact Top Bar: Title + Preset quick select + Repick + Advanced toggle
            root.Children.Add(BuildTopPresetBar());

            // 2. Streamlined 2-Column Main Grid: Left (Revit Sim Preview) | Right (Compact Settings + collapsible Advanced)
            var columns = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star), MinWidth = 400 });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 360 });
            Grid.SetRow(columns, 1);
            root.Children.Add(columns);

            AddColumn(columns, BuildRevitPreviewColumn(), 0);
            AddColumn(columns, BuildCompactSettingsColumn(footings), 1);

            // 3. Compact Footer (Status + Primary Actions)
            var footerBorder = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7, 10, 7)
            };
            footerBorder.SetResourceReference(Border.BackgroundProperty, "ThemeCard");
            footerBorder.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            var footer = new DockPanel();
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            actions.Children.Add(new Button { Content = "Hủy", IsCancel = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) });
            var create = new Button
            {
                Content = "Tạo hồ sơ",
                IsDefault = true,
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(22, 6, 22, 6),
                Margin = new Thickness(0)
            };
            create.SetResourceReference(Button.BackgroundProperty, "ThemeAccent");
            create.SetResourceReference(Button.BorderBrushProperty, "ThemeAccentBorder");
            create.Click += (s, e) => Accept();
            actions.Children.Add(create);
            DockPanel.SetDock(actions, Dock.Right);
            footer.Children.Add(actions);
            _status.VerticalAlignment = VerticalAlignment.Center;
            _status.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            _status.Margin = new Thickness(0, 0, 12, 0);
            footer.Children.Add(_status);
            footerBorder.Child = footer;
            Grid.SetRow(footerBorder, 2);
            root.Children.Add(footerBorder);

            // Relax legacy minimum widths so controls fit cleanly
            foreach (ComboBox box in new[] { _profiles, _planType, _detailType, _titleBlock, _planTemplate, _sectionTemplate,
                _rebarTag, _bendingDetailType, _planTopDetail, _planBotDetail, _pileSectionFamily, _foundationTag, _dimension, _existingSheet, _sourcePlan, _breakLine })
                box.MinWidth = 0;
            foreach (TextBox box in new[] { _sheetPrefix, _sheetName, _viewName, _profileName, _planScale, _sectionScale, _cropMargin, _cropBottomMargin })
                box.MinWidth = 0;

            foreach (TextBox box in new[] { _breakPadding, _sectionDepth, _sectionXOffset, _sectionYOffset, _dimOffset, _dimGap,
                _reserveRight, _reserveBottom, _sheetMargin, _scheduleWidth, _sheetPrefix, _sheetName, _planCoverMm, _pileDiameterParameter })
                box.TextChanged += (s, e) => RefreshPreviews();
            foreach (TextBox box in _planExpressions)
                box.TextChanged += (s, e) => RefreshPreviews();
            _pileFamilyFilter.TextChanged += (s, e) => { _previewPiles.Clear(); RefreshPreviews(); };
            foreach (CheckBox box in new[] { _fourSides, _reverseX, _reverseY, _autoSectionX, _autoSectionY, _beamBreaks, _reverseBreak,
                _rebarSchedule,
                _noteBot, _noteTop, _alignRebarCover, _readHostCover })
            {
                box.Checked += (s, e) => RefreshPreviews();
                box.Unchecked += (s, e) => RefreshPreviews();
            }
            foreach (ComboBox box in new[] { _planTopDetail, _planBotDetail, _pileSectionFamily })
                box.SelectionChanged += (s, e) => RefreshPreviews();

            _previewHost = footings.FirstOrDefault();
            UpdateHostLabels();
            return root;
        }

        private UIElement BuildTopPresetBar()
        {
            var bar = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7, 10, 7)
            };
            bar.SetResourceReference(Border.BackgroundProperty, "ThemeCard");
            bar.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            var dock = new DockPanel();
            var titleStack = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            var mainTitle = new TextBlock
            {
                Text = "KStruct  |  Tạo hồ sơ móng cọc & móng đơn",
                FontSize = 14.5,
                FontWeight = FontWeights.Bold
            };
            mainTitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            titleStack.Children.Add(mainTitle);
            _hostSummary.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            _hostSummary.FontSize = 11.5;
            titleStack.Children.Add(_hostSummary);
            DockPanel.SetDock(titleStack, Dock.Left);
            dock.Children.Add(titleStack);

            var topActions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var themeLbl = new TextBlock { Text = "Giao diện:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), FontSize = 12 };
            themeLbl.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            topActions.Children.Add(themeLbl);
            _initializingTheme = true;
            _themeSelector.Items.Clear();
            _themeSelector.Items.Add("Sáng");
            _themeSelector.Items.Add("Tối");
            _themeSelector.SelectedIndex = _isDarkTheme ? 1 : 0;
            _themeSelector.Margin = new Thickness(0, 0, 8, 0);
            _themeSelector.SelectionChanged += (s, e) =>
            {
                if (_initializingTheme) return;
                ApplyThemeMode(_themeSelector.SelectedIndex == 1, true);
            };
            _initializingTheme = false;
            topActions.Children.Add(_themeSelector);

            var presetLbl = new TextBlock { Text = "Mẫu:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0), FontSize = 12 };
            presetLbl.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            topActions.Children.Add(presetLbl);
            _profiles.Width = 140;
            _profiles.Margin = new Thickness(0, 0, 6, 0);
            _profiles.SelectionChanged += (s, e) =>
            {
                if (_initializingWindow) return;
                if (_profiles.SelectedItem is FootingDrawingProfile p)
                {
                    ApplyProfile(p);
                    RefreshPreviews();
                }
            };
            topActions.Children.Add(_profiles);

            var repick = new Button
            {
                Content = "Chọn lại móng",
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 6, 0),
                FontSize = 12,
                ToolTip = "Đóng cửa sổ và chọn lại móng trong Revit; không thay đổi mô hình."
            };
            repick.Click += (s, e) => { RequestSelection = true; DialogResult = false; };
            topActions.Children.Add(repick);

            _toggleAdvancedBtn = new Button
            {
                Content = "⚙ Nâng cao ▾",
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                ToolTip = "Mở rộng/thu gọn các thông số Template, tuyến cắt, Breakline, Ký hiệu 2D và quản lý Preset."
            };
            _toggleAdvancedBtn.Click += (s, e) => ToggleAdvancedPanel();
            topActions.Children.Add(_toggleAdvancedBtn);

            dock.Children.Add(topActions);

            bar.Child = dock;
            return bar;
        }

        private void ToggleAdvancedPanel()
        {
            _advancedVisible = !_advancedVisible;
            if (_advancedPanel != null)
                _advancedPanel.Visibility = _advancedVisible ? WpfVisibility.Visible : WpfVisibility.Collapsed;
            UpdateAdvancedToggleStyle();
        }

        private void UpdateAdvancedToggleStyle()
        {
            if (_toggleAdvancedBtn == null) return;
            _toggleAdvancedBtn.Content = _advancedVisible ? "⚙ Thu gọn ▴" : "⚙ Nâng cao ▾";
            _toggleAdvancedBtn.SetResourceReference(Button.BackgroundProperty, _advancedVisible ? "ThemeBlueSurface" : "ThemeCard");
            _toggleAdvancedBtn.SetResourceReference(Button.ForegroundProperty, _advancedVisible ? "ThemeBlueHeading" : "ThemeBlueText");
        }

        private UIElement BuildHostExpander(IList<FamilyInstance> footings)
        {
            var hostList = new StackPanel();
            var quickRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            var btnAll = new Button { Content = "Chọn tất cả", Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(7, 2, 7, 2), FontSize = 11.5 };
            btnAll.Click += (s, e) => { foreach (var item in _hostChoices) item.Item1.IsChecked = true; _previewHost = CheckedFootings.FirstOrDefault(); RefreshPreviews(); };
            var btnNone = new Button { Content = "Bỏ chọn", Padding = new Thickness(7, 2, 7, 2), FontSize = 11.5 };
            btnNone.Click += (s, e) => { foreach (var item in _hostChoices) item.Item1.IsChecked = false; _previewHost = null; RefreshPreviews(); };
            quickRow.Children.Add(btnAll);
            quickRow.Children.Add(btnNone);
            hostList.Children.Add(quickRow);

            var existingHosts = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>()
                .Select(v => FootingDrawingStorage.TryRead(v, out string h, out string r, out double m) ? h : null).Where(h => h != null));
            foreach (FamilyInstance host in footings)
            {
                bool existing = existingHosts.Contains(host.UniqueId);
                var check = new CheckBox { IsChecked = true, Margin = new Thickness(2, 3, 2, 3), Padding = new Thickness(4) };
                _hostChoices.Add(Tuple.Create(check, host, existing));
                check.Checked += (s, e) => SelectPreviewHost(host);
                check.Unchecked += (s, e) => { _previewHost = CheckedFootings.FirstOrDefault(); RefreshPreviews(); };
                check.PreviewMouseDown += (s, e) => SelectPreviewHost(host);
                hostList.Children.Add(check);
            }

            return new Expander
            {
                Header = "Danh sách móng đã chọn (" + footings.Count + ")",
                IsExpanded = footings.Count > 1 && footings.Count <= 4,
                Margin = new Thickness(0, 0, 0, 6),
                Content = new ScrollViewer
                {
                    Content = hostList,
                    MaxHeight = 120,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Margin = new Thickness(4, 4, 0, 2)
                }
            };
        }

        private UIElement BuildRevitPreviewColumn()
        {
            var body = new DockPanel();

            // Top view mode switcher: Sheet A3 | MB BOT | MB TOP | MC A-A | MC B-B
            var headerDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var modeBar = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            _modeSheetBtn = MakeModeButton("Sheet", "sheet");
            _modePlanBotBtn = MakeModeButton("MB BOT", "planBot");
            _modePlanTopBtn = MakeModeButton("MB TOP", "planTop");
            _modeSectionABtn = MakeModeButton("MC A–A", "sectionA");
            _modeSectionBBtn = MakeModeButton("MC B–B", "sectionB");
            modeBar.Children.Add(_modeSheetBtn);
            modeBar.Children.Add(_modePlanBotBtn);
            modeBar.Children.Add(_modePlanTopBtn);
            modeBar.Children.Add(_modeSectionABtn);
            modeBar.Children.Add(_modeSectionBBtn);
            DockPanel.SetDock(modeBar, Dock.Right);
            headerDock.Children.Add(modeBar);
            _previewSubtitle.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            _previewSubtitle.VerticalAlignment = VerticalAlignment.Center;
            headerDock.Children.Add(_previewSubtitle);
            DockPanel.SetDock(headerDock, Dock.Top);
            body.Children.Add(headerDock);

            // Bottom mini Revit View Control Bar + Zoom controls
            var controlBar = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 6, 0, 0)
            };
            controlBar.SetResourceReference(Border.BackgroundProperty, "ThemeSurface");
            controlBar.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            var barDock = new DockPanel();
            var zoomPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            var zoomOutBtn = new Button { Content = "−", Width = 24, Height = 22, Padding = new Thickness(0), Margin = new Thickness(0, 0, 3, 0), FontSize = 12, ToolTip = "Thu nhỏ preview" };
            zoomOutBtn.Click += (s, e) => AdjustPreviewZoom(1 / 1.2);
            var zoomResetBtn = new Button { Content = "1:1", Padding = new Thickness(6, 0, 6, 0), Height = 22, Margin = new Thickness(0, 0, 3, 0), FontSize = 11, ToolTip = "Đặt lại phóng đại 100%" };
            zoomResetBtn.Click += (s, e) => ResetPreviewZoom();
            var zoomInBtn = new Button { Content = "+", Width = 24, Height = 22, Padding = new Thickness(0), Margin = new Thickness(0), FontSize = 12, ToolTip = "Phóng to preview" };
            zoomInBtn.Click += (s, e) => AdjustPreviewZoom(1.2);
            zoomPanel.Children.Add(zoomOutBtn);
            zoomPanel.Children.Add(zoomResetBtn);
            zoomPanel.Children.Add(zoomInBtn);
            DockPanel.SetDock(zoomPanel, Dock.Right);
            barDock.Children.Add(zoomPanel);

            _revitCutBadge.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            _revitCutBadge.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(_revitCutBadge, Dock.Right);
            barDock.Children.Add(_revitCutBadge);
            var leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _revitScaleBadge.Margin = new Thickness(0, 0, 10, 0);
            _revitScaleBadge.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            leftInfo.Children.Add(_revitScaleBadge);
            var detailBadge = new TextBlock { Text = "Fine • Structural", FontSize = 11.5 };
            detailBadge.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            leftInfo.Children.Add(detailBadge);
            barDock.Children.Add(leftInfo);
            controlBar.Child = barDock;
            DockPanel.SetDock(controlBar, Dock.Bottom);
            body.Children.Add(controlBar);

            // Drafting Workspace (Revit canvas with Zoom & Pan)
            var transformGroup = new TransformGroup();
            transformGroup.Children.Add(_previewScale);
            transformGroup.Children.Add(_previewPan);
            _revitCanvas = new Canvas { Width = 640, Height = 455, RenderTransform = transformGroup, RenderTransformOrigin = new Point(0.5, 0.5) };
            var viewbox = new Viewbox { Child = _revitCanvas, Stretch = Stretch.Uniform };
            _previewPaper = new Border
            {
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Child = viewbox
            };
            _previewPaper.MouseWheel += (s, e) =>
            {
                AdjustPreviewZoom(e.Delta > 0 ? 1.15 : 1.0 / 1.15);
                e.Handled = true;
            };
            _previewPaper.MouseLeftButtonDown += (s, e) =>
            {
                _isPanningPreview = true;
                _panStart = e.GetPosition(_previewPaper);
                _previewPaper.CaptureMouse();
            };
            _previewPaper.MouseMove += (s, e) =>
            {
                if (!_isPanningPreview) return;
                Point current = e.GetPosition(_previewPaper);
                _previewPan.X += (current.X - _panStart.X);
                _previewPan.Y += (current.Y - _panStart.Y);
                _panStart = current;
            };
            _previewPaper.MouseLeftButtonUp += (s, e) =>
            {
                if (!_isPanningPreview) return;
                _isPanningPreview = false;
                _previewPaper.ReleaseMouseCapture();
            };

            _previewWorkspace = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8),
                Child = _previewPaper
            };
            _previewWorkspace.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            body.Children.Add(_previewWorkspace);

            UpdatePreviewFrameTheme();
            UpdateModeButtonStyles();
            return CreateCard("XEM TRƯỚC GIẢ LẬP REVIT", "Cuộn chuột để zoom, kéo để di chuyển • Hình học & Tag thực từ project", body);
        }

        private void AdjustPreviewZoom(double factor)
        {
            double next = Math.Max(0.6, Math.Min(3.5, _previewScale.ScaleX * factor));
            _previewScale.ScaleX = _previewScale.ScaleY = next;
        }

        private void ResetPreviewZoom()
        {
            _previewScale.ScaleX = _previewScale.ScaleY = 1.0;
            _previewPan.X = _previewPan.Y = 0.0;
        }

        private void UpdatePreviewFrameTheme()
        {
            FootingPreviewPalette pal = FootingDrawingTheme.GetPreviewPalette(_isDarkTheme);
            if (_previewWorkspace != null) _previewWorkspace.Background = pal.WorkspaceBg;
            if (_previewPaper != null) { _previewPaper.Background = pal.PaperBg; _previewPaper.BorderBrush = pal.PaperBorder; }
            if (_revitCanvas != null) _revitCanvas.Background = pal.PaperBg;
        }

        private UIElement BuildCompactSettingsColumn(IList<FamilyInstance> footings)
        {
            _callouts.Content = "Mặt bằng (Callout)";
            _callouts.IsEnabled = true;
            foreach (CheckBox detail in new[] { _detailA, _detailB })
                detail.Checked += (s, e) => { _callouts.IsChecked = true; if (_topLayer.IsChecked != true && _bottomLayer.IsChecked != true) _bottomLayer.IsChecked = true; };
            _dimensions.Content = "Dim kích thước";
            _tags.Content = "Gắn Tag móng & thép";

            Populate(_sourcePlan, new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                .Where(v => !v.IsTemplate && (v.ViewType == ViewType.EngineeringPlan || v.ViewType == ViewType.FloorPlan))
                .Select(v => new Item { Text = v.Name, Element = v }), null, true);
            if (_parent != null) _sourcePlan.SelectedItem = _sourcePlan.Items.Cast<Item>().FirstOrDefault(i => i.Element?.Id == _parent.Id);

            Populate(_breakLine, new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                .Where(s => s.Family.FamilyPlacementType == FamilyPlacementType.CurveBasedDetail || s.Family.FamilyPlacementType == FamilyPlacementType.ViewBased)
                .Select(s => new Item { Text = s.FamilyName + " : " + s.Name, Element = s }), "break", true);

            var rootStack = new StackPanel();

            // 1. Compact host list (collapsible)
            rootStack.Children.Add(BuildHostExpander(footings));

            // 2. Views to generate + layer summary
            var viewsBox = new StackPanel();
            var viewsHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            _layerSummary.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            _layerSummary.FontSize = 11.5;
            DockPanel.SetDock(_layerSummary, Dock.Right);
            viewsHeader.Children.Add(_layerSummary);
            viewsHeader.Children.Add(GroupTitle("Bản vẽ cần tạo"));
            viewsBox.Children.Add(viewsHeader);
            var cutChecks = new WrapPanel();
            _callouts.Margin = new Thickness(0, 2, 14, 2);
            _planRing.Content = "Mặt bằng thép Vòng"; _planRing.Margin = new Thickness(0, 2, 14, 2);
            _detailA.Content = "Mặt cắt A–A"; _detailA.Margin = new Thickness(0, 2, 14, 2);
            _detailB.Content = "Mặt cắt B–B"; _detailB.Margin = new Thickness(0, 2, 0, 2);
            cutChecks.Children.Add(_callouts);
            cutChecks.Children.Add(_planRing);
            cutChecks.Children.Add(_detailA);
            cutChecks.Children.Add(_detailB);
            viewsBox.Children.Add(cutChecks);
            rootStack.Children.Add(SectionBox(viewsBox));

            // 3. Scale row (2 core inputs)
            var scaleGrid = TwoColumnGrid();
            AddLabeledColumn(scaleGrid, 0, "Tỷ lệ mặt bằng 1:", _planScale);
            AddLabeledColumn(scaleGrid, 1, "Tỷ lệ mặt cắt 1:", _sectionScale);
            rootStack.Children.Add(SectionBox(scaleGrid));

            // 4. Sheet & Title Block
            var sheetBox = new StackPanel();
            sheetBox.Children.Add(_newSheet);
            var newSheetStack = new StackPanel();
            Field(newSheetStack, "Title Block", _titleBlock);
            var nameRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var prefixStack = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            Field(prefixStack, "Tiền tố", _sheetPrefix);
            var titleStack = new StackPanel();
            Field(titleStack, "Tên sheet", _sheetName);
            Grid.SetColumn(prefixStack, 0); Grid.SetColumn(titleStack, 1);
            nameRow.Children.Add(prefixStack); nameRow.Children.Add(titleStack);
            newSheetStack.Children.Add(nameRow);
            _newSheetFields = newSheetStack;
            sheetBox.Children.Add(newSheetStack);

            var existWrap = new StackPanel();
            Field(existWrap, "Sheet có sẵn (chỉ hỗ trợ 1 móng mỗi lần)", _existingSheet);
            _existingSheetField = existWrap;
            sheetBox.Children.Add(existWrap);
            sheetBox.Children.Add(_rebarSchedule);
            rootStack.Children.Add(SectionBox(sheetBox));

            // 5. Annotations (2 checkboxes + auto-detected tag note)
            var annoBox = new StackPanel();
            var annoRow = new WrapPanel();
            _dimensions.Margin = new Thickness(0, 2, 18, 2);
            _tags.Margin = new Thickness(0, 2, 0, 2);
            annoRow.Children.Add(_dimensions);
            annoRow.Children.Add(_tags);
            annoBox.Children.Add(annoRow);
            _tagDetectNote.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueText");
            _tagDetectNote.Margin = new Thickness(0, 4, 0, 0);
            annoBox.Children.Add(_tagDetectNote);
            rootStack.Children.Add(SectionBox(annoBox));

            // 6. Collapsible Advanced Tabs (streamlined with progressive disclosure)
            var advTabs = new TabControl { Margin = new Thickness(0, 6, 0, 0) };

            // Advanced Tab 1: View & Cắt (only frequent controls upfront; technical defaults collapsed)
            var advView = new StackPanel();
            var kindRow = TwoColumnGrid();
            AddLabeledColumn(kindRow, 0, "Loại móng", _footingKind);
            var srcPanel = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            Field(srcPanel, "View nguồn (Callout)", _sourcePlan);
            _sourcePlanWrap = srcPanel;
            Grid.SetColumn(srcPanel, 1);
            kindRow.Children.Add(srcPanel);
            advView.Children.Add(SectionBox(kindRow));

            var tplBox = new StackPanel();
            tplBox.Children.Add(GroupTitle("View Template"));
            var tplGrid2 = TwoColumnGrid();
            AddLabeledColumn(tplGrid2, 0, "Template mặt bằng", _planTemplate);
            AddLabeledColumn(tplGrid2, 1, "Template mặt cắt", _sectionTemplate);
            tplBox.Children.Add(tplGrid2);
            tplBox.Children.Add(_templateOnce);
            advView.Children.Add(SectionBox(tplBox));

            var cutDetailBox = new StackPanel();
            cutDetailBox.Children.Add(GroupTitle("Tuyến cắt A–A / B–B"));
            var cutCols = TwoColumnGrid();
            var colA = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            colA.Children.Add(_autoSectionX);
            var offAWrap = new StackPanel();
            Field(offAWrap, "Lệch A–A theo Y (mm)", _sectionXOffset);
            _sectionXOffsetWrap = offAWrap;
            colA.Children.Add(offAWrap);
            colA.Children.Add(_reverseX);
            var colB = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            colB.Children.Add(_autoSectionY);
            var offBWrap = new StackPanel();
            Field(offBWrap, "Lệch B–B theo X (mm)", _sectionYOffset);
            _sectionYOffsetWrap = offBWrap;
            colB.Children.Add(offBWrap);
            colB.Children.Add(_reverseY);
            Grid.SetColumn(colA, 0); Grid.SetColumn(colB, 1);
            cutCols.Children.Add(colA); cutCols.Children.Add(colB);
            cutDetailBox.Children.Add(cutCols);
            advView.Children.Add(SectionBox(cutDetailBox));

            var techViewBody = new StackPanel { Margin = new Thickness(4, 4, 4, 2) };
            var tplGrid1 = TwoColumnGrid();
            AddLabeledColumn(tplGrid1, 0, "View Type mặt bằng", _planType);
            AddLabeledColumn(tplGrid1, 1, "Detail Type (A–A / B–B)", _detailType);
            techViewBody.Children.Add(tplGrid1);
            var cropGrid = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            for (int c = 0; c < 3; c++) cropGrid.ColumnDefinitions.Add(new ColumnDefinition());
            AddCompactField(cropGrid, 0, "Crop mép (mm)", _cropMargin, "Mở rộng vùng crop quanh móng");
            AddCompactField(cropGrid, 1, "Đáy cọc (mm)", _cropBottomMargin, "Mở rộng đáy mặt cắt xuống dưới đài");
            AddCompactField(cropGrid, 2, "Sâu cắt (mm)", _sectionDepth, "Chiều sâu nhìn của mặt cắt Detail");
            techViewBody.Children.Add(cropGrid);
            Field(techViewBody, "Mẫu tên View ({Role}, {Mark}, {Id})", _viewName);
            advView.Children.Add(new Expander
            {
                Header = "Cấu hình View Type, Crop & Tên View (mặc định)",
                IsExpanded = false,
                Margin = new Thickness(0, 4, 0, 2),
                Content = techViewBody
            });
            AddTab(advTabs, "View & Cắt", advView);

            // Advanced Tab 2: Dim, Tag & Lề (only type selectors upfront; numeric spacing collapsed)
            var advAnno = new StackPanel();
            var dtBox = new StackPanel();
            dtBox.Children.Add(GroupTitle("Loại Dim, Tag & Breakline"));
            Field(dtBox, "Dimension Type", _dimension);
            dtBox.Children.Add(_fourSides);
            var tagGrid = TwoColumnGrid();
            AddLabeledColumn(tagGrid, 0, "Tag thép (Rebar Tag / MRA)", _rebarTag);
            AddLabeledColumn(tagGrid, 1, "Tag móng / cọc", _foundationTag);
            dtBox.Children.Add(tagGrid);
            dtBox.Children.Add(_beamBreaks);
            var brkPanel = new StackPanel { Margin = new Thickness(12, 2, 0, 0) };
            Field(brkPanel, "Family / Type Breakline", _breakLine);
            _breakFields = brkPanel;
            dtBox.Children.Add(brkPanel);
            advAnno.Children.Add(SectionBox(dtBox));

            var fineAnnoBody = new StackPanel { Margin = new Thickness(4, 4, 4, 2) };
            var dimGapGrid = new Grid();
            for (int c = 0; c < 3; c++) dimGapGrid.ColumnDefinitions.Add(new ColumnDefinition());
            AddCompactField(dimGapGrid, 0, "Lớp dim 1 (mm)", _dimOffset, "Khoảng cách lớp dim trong tính theo mm giấy");
            AddCompactField(dimGapGrid, 1, "Cách 2 lớp (mm)", _dimGap, "Khoảng cách giữa 2 lớp dim tính theo mm giấy");
            AddCompactField(dimGapGrid, 2, "Dư Breakline (mm)", _breakPadding, "Phần dư hai đầu nét cắt dầm (mm giấy)");
            fineAnnoBody.Children.Add(dimGapGrid);
            var noteRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            _noteBot.Margin = new Thickness(0, 2, 12, 2);
            _noteTop.Margin = new Thickness(0, 2, 12, 2);
            noteRow.Children.Add(_noteBot); noteRow.Children.Add(_noteTop); noteRow.Children.Add(_reverseBreak);
            fineAnnoBody.Children.Add(noteRow);
            var marginGrid = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            for (int c = 0; c < 4; c++) marginGrid.ColumnDefinitions.Add(new ColumnDefinition());
            AddCompactField(marginGrid, 0, "Lề sheet (mm)", _sheetMargin, "Lề khổ giấy (mm giấy)");
            AddCompactField(marginGrid, 1, "Chừa phải (mm)", _reserveRight, "Vùng dành cho khung tên bên phải");
            AddCompactField(marginGrid, 2, "Chừa dưới (mm)", _reserveBottom, "Vùng dành cho ghi chú phía dưới");
            AddCompactField(marginGrid, 3, "Rộng TKCT (mm)", _scheduleWidth, "Chiều rộng vùng dành cho bảng thống kê thép");
            fineAnnoBody.Children.Add(marginGrid);
            advAnno.Children.Add(new Expander
            {
                Header = "Khoảng cách Dim, Ghi chú & Lề Sheet (mm)",
                IsExpanded = false,
                Margin = new Thickness(0, 4, 0, 2),
                Content = fineAnnoBody
            });
            AddTab(advTabs, "Dim, Tag & Lề", advAnno);

            // Advanced Tab 3: Ký hiệu 2D & Mẫu (Bending Detail 2024 + legacy 2D Detail Component + Pile 2D)
            var detail2D = new StackPanel();
            var bendingBox = new StackPanel();
            bendingBox.Children.Add(_usePlanBendingDetail);
            var bendingPanel = new StackPanel { Margin = new Thickness(8, 4, 0, 0) };
            Field(bendingPanel, "Loại Bending Detail (RebarBendingDetailType)", _bendingDetailType);
            bendingPanel.Children.Add(_bendingDetailShowDims);
            _planBendingFields = bendingPanel;
            bendingBox.Children.Add(bendingPanel);
            detail2D.Children.Add(SectionBox(bendingBox));

            var plan2DBox = new StackPanel();
            plan2DBox.Children.Add(_usePlanDetail);
            var plan2DPanel = new StackPanel { Margin = new Thickness(8, 4, 0, 0) };
            var plan2DTypes = TwoColumnGrid();
            var top2DWrap = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            Field(top2DWrap, "Detail Item thép TOP", _planTopDetail);
            _planTopDetailWrap = top2DWrap;
            Grid.SetColumn(top2DWrap, 0);
            plan2DTypes.Children.Add(top2DWrap);
            AddLabeledColumn(plan2DTypes, 1, "Detail Item thép BOT", _planBotDetail);
            plan2DPanel.Children.Add(plan2DTypes);

            var planFormulaBody = new StackPanel { Margin = new Thickness(4, 4, 4, 2) };
            planFormulaBody.Children.Add(_alignRebarCover);
            planFormulaBody.Children.Add(_readHostCover);
            Field(planFormulaBody, "Lớp bảo vệ dự phòng C (mm)", _planCoverMm);
            var exprGrid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            for (int c = 0; c < 4; c++) exprGrid.ColumnDefinitions.Add(new ColumnDefinition());
            exprGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            exprGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < FootingPlanDetailComponentSizing.Names.Length; i++)
            {
                var cell = new StackPanel { Margin = new Thickness(i % 4 == 0 ? 0 : 4, 2, 0, 2) };
                var mapLbl = new TextBlock { Text = FootingPlanDetailComponentSizing.Names[i], FontSize = 11 };
                mapLbl.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                cell.Children.Add(mapLbl);
                _planExpressions[i].MinWidth = 0;
                cell.Children.Add(_planExpressions[i]);
                Grid.SetRow(cell, i / 4); Grid.SetColumn(cell, i % 4);
                exprGrid.Children.Add(cell);
            }
            planFormulaBody.Children.Add(exprGrid);
            plan2DPanel.Children.Add(new Expander
            {
                Header = "Công thức ánh xạ & lớp bảo vệ (L=B, W=H, C=50mm)",
                IsExpanded = false,
                Margin = new Thickness(0, 6, 0, 4),
                Content = planFormulaBody
            });
            var auditActions = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
            AddCompactButton(auditActions, "Kiểm tra Family", AuditPlanDetailFamily);
            plan2DPanel.Children.Add(auditActions);
            plan2DPanel.Children.Add(_planSizeConfirmed);
            _plan2DFields = plan2DPanel;
            plan2DBox.Children.Add(plan2DPanel);
            detail2D.Children.Add(SectionBox(plan2DBox));

            var pile2DBox = new StackPanel();
            pile2DBox.Children.Add(_pileSection2D);
            var pile2DPanel = new StackPanel { Margin = new Thickness(8, 4, 0, 0) };
            Field(pile2DPanel, "Detail Item Cọc 2D (ViewBased)", _pileSectionFamily);
            var pileMetaGrid = TwoColumnGrid();
            AddLabeledColumn(pileMetaGrid, 0, "Tham số đường kính", _pileDiameterParameter);
            AddLabeledColumn(pileMetaGrid, 1, "Từ khóa Family cọc", _pileFamilyFilter);
            pile2DPanel.Children.Add(new Expander
            {
                Header = "Bộ lọc & tham số đường kính cọc (tự động)",
                IsExpanded = false,
                Margin = new Thickness(0, 6, 0, 4),
                Content = pileMetaGrid
            });
            var pileAudit = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
            AddCompactButton(pileAudit, "Kiểm tra Family Cọc 2D", AuditPileFamily);
            pile2DPanel.Children.Add(pileAudit);
            pile2DPanel.Children.Add(_pileOriginConfirmed);
            _pile2DFields = pile2DPanel;
            pile2DBox.Children.Add(pile2DPanel);
            detail2D.Children.Add(SectionBox(pile2DBox));

            var presetBox = new StackPanel();
            presetBox.Children.Add(GroupTitle("Quản lý mẫu (Preset)"));
            var presetRow = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            var presetBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
            AddCompactButton(presetBtns, "Lưu", SaveProfile);
            AddCompactButton(presetBtns, "Xóa", DeleteProfile);
            AddCompactButton(presetBtns, "Nhập", ImportProfiles);
            AddCompactButton(presetBtns, "Xuất", ExportProfiles);
            DockPanel.SetDock(presetBtns, Dock.Right);
            presetRow.Children.Add(presetBtns);
            _profileName.ToolTip = "Nhập tên mẫu mới để lưu";
            presetRow.Children.Add(_profileName);
            presetBox.Children.Add(presetRow);
            presetBox.Children.Add(_remember);
            detail2D.Children.Add(SectionBox(presetBox));
            AddTab(advTabs, "2D & Mẫu", detail2D);

            advTabs.Visibility = WpfVisibility.Collapsed;
            _advancedPanel = advTabs;
            rootStack.Children.Add(advTabs);

            var scroller = new ScrollViewer
            {
                Content = rootStack,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            return CreateCard("THIẾT LẬP NHANH", "Cấu hình cốt lõi • Bấm ⚙ Nâng cao để chỉnh chi tiết", scroller);
        }

        private void SyncDependentPanels(bool isPile)
        {
            _layerSummary.Text = isPile ? "Xuất mặt bằng: BOT + TOP (2 view)" : "Xuất mặt bằng: Chỉ BOT (1 view)";

            bool callout = _callouts.IsChecked == true;
            _sourcePlan.IsEnabled = callout;
            if (_sourcePlanWrap != null) _sourcePlanWrap.Visibility = callout ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            if (_sectionXOffsetWrap != null)
                _sectionXOffsetWrap.Visibility = _detailA.IsChecked == true && _autoSectionX.IsChecked != true ? WpfVisibility.Visible : WpfVisibility.Collapsed;
            if (_sectionYOffsetWrap != null)
                _sectionYOffsetWrap.Visibility = _detailB.IsChecked == true && _autoSectionY.IsChecked != true ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            bool newSheet = _newSheet.IsChecked == true;
            _existingSheet.IsEnabled = !newSheet;
            if (_newSheetFields != null) _newSheetFields.Visibility = newSheet ? WpfVisibility.Visible : WpfVisibility.Collapsed;
            if (_existingSheetField != null) _existingSheetField.Visibility = newSheet ? WpfVisibility.Collapsed : WpfVisibility.Visible;

            bool dims = _dimensions.IsChecked == true;
            _dimension.IsEnabled = dims;
            _fourSides.IsEnabled = dims;
            _dimOffset.IsEnabled = dims && _fourSides.IsChecked == true;
            _dimGap.IsEnabled = dims && _fourSides.IsChecked == true;

            bool tags = _tags.IsChecked == true;
            bool planBending = _usePlanBendingDetail.IsChecked == true;
            bool plan2D = !planBending && _usePlanDetail.IsChecked == true;
            _rebarTag.IsEnabled = tags;
            _foundationTag.IsEnabled = tags;

            bool brk = _beamBreaks.IsChecked == true;
            if (_breakFields != null) _breakFields.Visibility = brk ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            _bendingDetailType.IsEnabled = planBending;
            _bendingDetailShowDims.IsEnabled = planBending && Selected(_bendingDetailType) == null;
            if (_planBendingFields != null) _planBendingFields.Visibility = planBending ? WpfVisibility.Visible : WpfVisibility.Collapsed;
            _planTopDetail.IsEnabled = plan2D && isPile;
            _planBotDetail.IsEnabled = plan2D;
            if (_planTopDetailWrap != null) _planTopDetailWrap.Visibility = isPile ? WpfVisibility.Visible : WpfVisibility.Collapsed;
            if (_plan2DFields != null) _plan2DFields.Visibility = plan2D ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            bool pile2D = _pileSection2D.IsChecked == true && _pileSection2D.IsEnabled;
            _pileSectionFamily.IsEnabled = pile2D;
            if (_pile2DFields != null) _pile2DFields.Visibility = _pileSection2D.IsChecked == true ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            // Update read-only project Tag Family detection summary
            Element foundTag = Selected(_foundationTag);
            Element chosenRebarTag = Selected(_rebarTag);
            string rebarTagDesc = chosenRebarTag is MultiReferenceAnnotationType mra
                ? "MRA: " + mra.Name
                : (chosenRebarTag != null ? FamilyName(chosenRebarTag) + " : " + TypeName(chosenRebarTag) : "(Chưa chọn)");
            FoundationTagPreviewShape foundShape = FootingDrawingTagPreviewStyle.DetectFoundationTag(FamilyName(foundTag), TypeName(foundTag));
            string bendingDesc = planBending
                ? " • Mặt bằng: Bending Detail (" + (TypeName(Selected(_bendingDetailType)) ?? "Mặc định") + ")"
                : "";
            _tagDetectNote.Text = tags
                ? "Tag thép: " + rebarTagDesc + " • Tag móng: " + FootingDrawingTagPreviewStyle.DescribeFoundationShape(foundShape) + bendingDesc
                : "Đang tắt gắn Tag" + bendingDesc;
        }

        private void UpdateHostLabels()
        {
            string kindMode = SelectedFootingKindMode();
            foreach (var entry in _hostChoices)
            {
                FamilyInstance host = entry.Item2;
                bool existing = entry.Item3;
                string mark = host.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                bool isPile = FootingDrawingLayerPolicy.IsPileCap(kindMode, IsPileCap(host));
                entry.Item1.Content = (string.IsNullOrWhiteSpace(mark) ? host.Id.Value.ToString() : mark) + "  |  " +
                    (isPile ? "Đài cọc" : "Móng đơn") + "\n" + (existing ? "Đã có hồ sơ" : "Chưa tạo hồ sơ");
            }
        }

        private Button MakeModeButton(string text, string mode)
        {
            var btn = new Button { Content = text, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(3, 0, 0, 0), FontSize = 11 };
            btn.Click += (s, e) => { _previewMode = mode; ResetPreviewZoom(); UpdateModeButtonStyles(); RefreshPreviews(); };
            return btn;
        }

        private void UpdateModeButtonStyles()
        {
            bool isPile = _previewHost != null && FootingDrawingLayerPolicy.IsPileCap(SelectedFootingKindMode(), IsPileCap(_previewHost));
            if (_modePlanTopBtn != null) _modePlanTopBtn.Visibility = isPile ? WpfVisibility.Visible : WpfVisibility.Collapsed;
            if (_modeSectionABtn != null) _modeSectionABtn.IsEnabled = _detailA.IsChecked == true;
            if (_modeSectionBBtn != null) _modeSectionBBtn.IsEnabled = _detailB.IsChecked == true;
            if (_previewMode == "planTop" && !isPile) _previewMode = "planBot";
            if (_previewMode == "sectionA" && _detailA.IsChecked != true) _previewMode = "sheet";
            if (_previewMode == "sectionB" && _detailB.IsChecked != true) _previewMode = "sheet";

            foreach (var pair in new[]
            {
                Tuple.Create(_modeSheetBtn, "sheet"),
                Tuple.Create(_modePlanBotBtn, "planBot"),
                Tuple.Create(_modePlanTopBtn, "planTop"),
                Tuple.Create(_modeSectionABtn, "sectionA"),
                Tuple.Create(_modeSectionBBtn, "sectionB")
            })
            {
                if (pair.Item1 == null) continue;
                bool active = _previewMode == pair.Item2;
                if (active)
                {
                    pair.Item1.SetResourceReference(Button.BackgroundProperty, "ThemeAccent");
                    pair.Item1.Foreground = Brushes.White;
                    pair.Item1.SetResourceReference(Button.BorderBrushProperty, "ThemeAccentBorder");
                }
                else
                {
                    pair.Item1.SetResourceReference(Button.BackgroundProperty, "ThemeCard");
                    pair.Item1.SetResourceReference(Button.ForegroundProperty, "ThemeBlueText");
                    pair.Item1.SetResourceReference(Button.BorderBrushProperty, "ThemeInputBorder");
                }
            }
        }

        private static Grid TwoColumnGrid()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition());
            return g;
        }

        private static Border SectionBox(UIElement content)
        {
            var border = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 6, 8, 8),
                Margin = new Thickness(0, 4, 0, 4),
                Child = content
            };
            border.SetResourceReference(Border.BackgroundProperty, "ThemeSurface");
            border.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            return border;
        }

        private static TextBlock GroupTitle(string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 3)
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            return tb;
        }

        private static void AddLabeledColumn(Grid grid, int col, string label, System.Windows.Controls.Control control)
        {
            var panel = new StackPanel { Margin = new Thickness(col == 0 ? 0 : 6, 0, col == 0 ? 6 : 0, 0) };
            Field(panel, label, control);
            Grid.SetColumn(panel, col);
            grid.Children.Add(panel);
        }

        private static void AddCompactField(Grid grid, int col, string label, System.Windows.Controls.Control control, string tooltip)
        {
            var panel = new StackPanel { Margin = new Thickness(col == 0 ? 0 : 5, 0, 0, 0), ToolTip = tooltip };
            var lbl = new TextBlock { Text = label, FontSize = 11, Margin = new Thickness(0, 2, 0, 2) };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            panel.Children.Add(lbl);
            control.MinWidth = 0;
            panel.Children.Add(control);
            Grid.SetColumn(panel, col);
            grid.Children.Add(panel);
        }

        private static void Field(StackPanel panel, string label, System.Windows.Controls.Control control)
        {
            control.MinWidth = 0;
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 5, 0, 2), FontSize = 12, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(control);
        }

        private static TextBlock Note(string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 4),
                FontSize = 11.5
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            return tb;
        }

        private static void AddColumn(Grid grid, UIElement element, int column)
        {
            Grid.SetColumn(element, column);
            if (element is FrameworkElement f) f.Margin = new Thickness(0, 0, column == 1 ? 0 : 8, 0);
            grid.Children.Add(element);
        }

        private static void AddTab(TabControl tabs, string name, UIElement content) => tabs.Items.Add(new TabItem
        {
            Header = name,
            Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8) }
        });

        private void AddCompactButton(System.Windows.Controls.Panel panel, string title, Action action)
        {
            var button = new Button { Content = title, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 5, 0), FontSize = 11.5 };
            button.Click += (s, e) => { try { action(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "KStruct"); } };
            panel.Children.Add(button);
        }

        private void AddButton(System.Windows.Controls.Panel panel, string title, Action action)
        {
            var button = new Button { Content = title, Margin = new Thickness(0, 4, 6, 4) };
            button.Click += (s, e) => { try { action(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "KStruct"); } };
            panel.Children.Add(button);
        }

        private void SelectPreviewHost(FamilyInstance host) { _previewHost = host; RefreshPreviews(); }

        private void RestoreSession()
        {
            try
            {
                FootingDrawingSession saved = FootingDrawingSessionStore.Load(SessionKey);
                if (saved == null) return;
                _remember.IsChecked = saved.Remember;
                if (saved.Remember && saved.Profile != null) ApplyProfile(saved.Profile);
            }
            catch (Exception ex) { MessageBox.Show(this, "Không đọc được lựa chọn lần trước; dùng cấu hình mặc định.\n" + ex.Message, "KStruct"); }
        }

        private void SaveSession()
        {
            try
            {
                FootingDrawingSessionStore.Save(SessionKey, new FootingDrawingSession
                {
                    Remember = _remember.IsChecked == true,
                    Profile = _remember.IsChecked == true ? ReadProfile() : null
                });
            }
            catch (Exception ex) { MessageBox.Show(this, "Không lưu được lựa chọn; vẫn tiếp tục tạo hồ sơ.\n" + ex.Message, "KStruct"); }
        }

        private bool ValidateExtraFields()
        {
            foreach (TextBox box in new[] { _breakPadding, _sectionDepth, _sectionXOffset, _sectionYOffset, _dimOffset, _dimGap, _reserveRight, _reserveBottom, _sheetMargin, _scheduleWidth })
            {
                if ((!AnyDetailSelected && box == _sectionDepth) ||
                    (box == _scheduleWidth && _rebarSchedule.IsChecked != true) ||
                    (box == _sectionXOffset && (_detailA.IsChecked != true || _autoSectionX.IsChecked == true)) ||
                    (box == _sectionYOffset && (_detailB.IsChecked != true || _autoSectionY.IsChecked == true))) continue;
                double value = ParseDouble(box.Text, double.NaN);
                if (double.IsNaN(value) || double.IsInfinity(value) ||
                    (box != _sectionXOffset && box != _sectionYOffset && value < 0))
                { MessageBox.Show(this, "Offset phải hữu hạn; khoảng cách dim và lề sheet không được âm.", "Thông số chưa hợp lệ"); box.Focus(); return false; }
            }
            if (_rebarSchedule.IsChecked == true)
            {
                double schedW = ParseDouble(_scheduleWidth.Text, 0);
                if (schedW < FootingRebarSchedulePolicy.MinScheduleWidthMm || schedW > FootingRebarSchedulePolicy.MaxScheduleWidthMm)
                {
                    MessageBox.Show(this, "Chiều rộng bảng thống kê cốt thép phải trong khoảng " +
                        FootingRebarSchedulePolicy.MinScheduleWidthMm + "–" + FootingRebarSchedulePolicy.MaxScheduleWidthMm + " mm.",
                        "Thông số chưa hợp lệ");
                    _scheduleWidth.Focus();
                    return false;
                }
            }
            if (AnyDetailSelected && ParseDouble(_sectionDepth.Text, 0) <= 0)
            { MessageBox.Show(this, "Chiều sâu nhìn phải lớn hơn 0.", "Chiều sâu mặt cắt"); return false; }
            if (_dimensions.IsChecked == true && _fourSides.IsChecked == true &&
                (ParseDouble(_dimOffset.Text, 0) <= 0 || ParseDouble(_dimGap.Text, 0) <= 0))
            { MessageBox.Show(this, "Hai lớp dim cần khoảng đặt và khoảng cách lớn hơn 0.", "Khoảng cách dim"); return false; }
            if (_dimensions.IsChecked == true && !(Selected(_dimension) is DimensionType))
            { MessageBox.Show(this, "Hãy chọn Dimension Type hoặc tắt tạo kích thước.", "Thiếu loại dim"); return false; }
            return true;
        }

        // ================= REVIT SIMULATION PREVIEW =================
        private double ComputeCutOffsetFt(bool isSectionA, double halfSpanFt, List<XYZ> pileLocals, double cxLocal, double cyLocal)
        {
            bool autoAlign = isSectionA ? _autoSectionX.IsChecked == true : _autoSectionY.IsChecked == true;
            double requestedMm = autoAlign ? 0 : ParseDouble(isSectionA ? _sectionXOffset.Text : _sectionYOffset.Text, 0);
            if (autoAlign && pileLocals.Count > 0)
            {
                double[] rowsMm = pileLocals
                    .Select(p => UnitUtils.ConvertFromInternalUnits(isSectionA ? (p.Y - cyLocal) : (p.X - cxLocal), UnitTypeId.Millimeters))
                    .ToArray();
                double halfMm = UnitUtils.ConvertFromInternalUnits(halfSpanFt, UnitTypeId.Millimeters);
                double selectedMm = FootingPileSectionAlignment.ChooseOffsetMm(requestedMm, false, rowsMm, halfMm, out _);
                return UnitUtils.ConvertToInternalUnits(selectedMm, UnitTypeId.Millimeters);
            }
            return UnitUtils.ConvertToInternalUnits(requestedMm, UnitTypeId.Millimeters);
        }

        private void DrawRevitPreview(Canvas canvas)
        {
            canvas.Children.Clear();
            FootingPreviewPalette pal = FootingDrawingTheme.GetPreviewPalette(_isDarkTheme);
            canvas.Background = pal.PaperBg;
            UpdateModeButtonStyles();

            string kindMode = SelectedFootingKindMode();
            bool isPile = _previewHost != null && FootingDrawingLayerPolicy.IsPileCap(kindMode, IsPileCap(_previewHost));
            string pScale = string.IsNullOrWhiteSpace(_planScale.Text) ? "20" : _planScale.Text.Trim();
            string sScale = string.IsNullOrWhiteSpace(_sectionScale.Text) ? "20" : _sectionScale.Text.Trim();
            bool isSectionMode = _previewMode == "sectionA" || _previewMode == "sectionB";
            _revitScaleBadge.Text = isSectionMode ? "1 : " + sScale : "1 : " + pScale;
            _revitCutBadge.Text = (_autoSectionX.IsChecked == true || _autoSectionY.IsChecked == true)
                ? "Tự căn qua hàng tim cọc" : "Offset tuyến cắt thủ công";

            if (_previewHost == null)
            {
                _hostSummary.Text = "Chưa chọn móng nào.";
                AddCanvasText(canvas, 20, 28, "Hãy tích chọn móng ở cột bên phải để xem bản vẽ giả lập Revit.", 13, pal.TextMuted);
                return;
            }

            BoundingBoxXYZ box = _previewHost.get_BoundingBox(null);
            if (box == null)
            {
                AddCanvasText(canvas, 20, 28, "Không đọc được hình học móng.", 13, pal.BotRebar);
                return;
            }

            Transform local = _previewHost.GetTransform();
            List<XYZ> vertices = GetCachedVertices(_previewHost);
            List<XYZ> pts = vertices.Select(local.Inverse.OfPoint).ToList();
            double w = Math.Max(1e-3, pts.Max(p => p.X) - pts.Min(p => p.X));
            double h = Math.Max(1e-3, pts.Max(p => p.Y) - pts.Min(p => p.Y));
            double d = Math.Max(1e-3, pts.Max(p => p.Z) - pts.Min(p => p.Z));
            double cxLocal = (pts.Max(p => p.X) + pts.Min(p => p.X)) * 0.5;
            double cyLocal = (pts.Max(p => p.Y) + pts.Min(p => p.Y)) * 0.5;

            string mark = _previewHost.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            if (string.IsNullOrWhiteSpace(mark)) mark = _previewHost.Id.Value.ToString();
            _hostSummary.Text = mark + "  •  " + _previewHost.Name + "  (" + Mm(w) + " × " + Mm(h) + " × " + Mm(d) + " mm)  •  Đang chọn: " + CheckedFootings.Count + " móng";

            List<XYZ> pileLocals = isPile ? GetCachedPileLocals(_previewHost, local) : new List<XYZ>();
            Element foundTag = Selected(_foundationTag);
            MultiReferenceAnnotationType mraType = Selected(_rebarTag) as MultiReferenceAnnotationType;
            Element mraChild = mraType == null ? null : _doc.GetElement(mraType.TagTypeId);
            FoundationTagPreviewShape foundShape = FootingDrawingTagPreviewStyle.DetectFoundationTag(FamilyName(foundTag), TypeName(foundTag));
            RebarMultiTagPreviewKind rebarKind = FootingDrawingTagPreviewStyle.DetectRebarMultiTag(mraType?.Name, FamilyName(mraChild), TypeName(mraChild));

            double offsetXFt = ComputeCutOffsetFt(true, h * 0.5, pileLocals, cxLocal, cyLocal);
            double offsetYFt = ComputeCutOffsetFt(false, w * 0.5, pileLocals, cxLocal, cyLocal);

            if (_previewMode == "planBot" || _previewMode == "planTop")
            {
                bool topLayer = _previewMode == "planTop" && isPile;
                string layerLabel = topLayer ? "LỚP TRÊN (TOP)" : "LỚP DƯỚI (BOT)";
                _previewSubtitle.Text = "Mặt bằng " + layerLabel + " — " + mark + " (1:" + pScale + ")";
                double scalePx = 215.0 / Math.Max(w, h);
                AddCanvasText(canvas, 14, 10, "MẶT BẰNG THÉP " + layerLabel + " - " + mark + "  (1:" + pScale + ")", 11.5, pal.TextMuted, true);
                DrawPlanGraphic(canvas, pal, _previewHost, box, local, w, h, cxLocal, cyLocal, pileLocals, offsetXFt, offsetYFt,
                    280, 228, scalePx, isPile, topLayer, false, mark, foundShape, rebarKind);
                string planModeText = _usePlanBendingDetail.IsChecked == true
                    ? "Bending Detail + Rebar Tag"
                    : (_usePlanDetail.IsChecked == true ? "Detail 2D + TextNote" : "Rebar thật + Tag");
                string calloutText = _callouts.IsChecked == true ? "Callout" : "Plan độc lập";
                AddCanvasText(canvas, 14, 434, calloutText + " • Crop +" + _cropMargin.Text + " mm • " + planModeText + " • " +
                    (_dimensions.IsChecked == true ? (_fourSides.IsChecked == true ? "Dim 2 lớp × 4 cạnh" : "Dim tổng thể") : "Tắt Dim"), 10.5, pal.AccentText);
            }
            else if (_previewMode == "sectionA" || _previewMode == "sectionB")
            {
                bool isSectionB = _previewMode == "sectionB";
                string cutName = isSectionB ? "B-B" : "A-A";
                double span = isSectionB ? h : w;
                double cutOffFt = isSectionB ? offsetYFt : offsetXFt;
                bool reversed = isSectionB ? _reverseY.IsChecked == true : _reverseX.IsChecked == true;
                _previewSubtitle.Text = "Mặt cắt " + cutName + " — " + mark + " (1:" + sScale + (reversed ? ", đảo chiều" : "") + ")";
                double scalePx = 245.0 / Math.Max(span, d * 2.2);
                AddCanvasText(canvas, 14, 10, "MẶT CẮT " + cutName + " - " + mark + "  (1:" + sScale + ", đáy +" + _cropBottomMargin.Text + " mm, sâu " + _sectionDepth.Text + " mm)", 11.5, pal.TextMuted, true);
                DrawSectionGraphic(canvas, pal, span, d, pileLocals, cxLocal, cyLocal, cutOffFt, isSectionB, reversed,
                    290, 210, scalePx, isPile, false, rebarKind);
                AddCanvasText(canvas, 14, 434, "Giữ vùng đáy +" + _cropBottomMargin.Text + " mm khi Update • " +
                    (_pileSection2D.IsChecked == true && isPile ? "Đặt Cọc 2D đúng tim thực (D Coc)" : "Cọc 3D mô hình"), 10.5, pal.AccentText);
            }
            else
            {
                string sheetNum = (string.IsNullOrWhiteSpace(_sheetPrefix.Text) ? (isPile ? "KSMC-" : "KSMD-") : _sheetPrefix.Text.Trim()) + _previewHost.Id.Value;
                string sheetTitle = (string.IsNullOrWhiteSpace(_sheetName.Text) ? (isPile ? "Đài cọc - {Mark}" : "Móng đơn - {Mark}") : _sheetName.Text.Trim()).Replace("{Mark}", mark);
                string sheetMode = _newSheet.IsChecked == true ? "Sheet mới" : "Sheet hiện có";
                _previewSubtitle.Text = sheetMode + ": " + sheetNum + " — " + sheetTitle + " (A3)";

                // Sheet A3 outer + dynamic margin & title block reserves (A3 = 420x297mm mapped to 620x435px)
                double sx = 10, sy = 10, sw = 620, sh = 435;
                double mmToPxX = sw / 420.0, mmToPxY = sh / 297.0;
                double mPxX = Math.Max(4, Math.Min(50, ParseDouble(_sheetMargin.Text, 10) * mmToPxX));
                double mPxY = Math.Max(4, Math.Min(40, ParseDouble(_sheetMargin.Text, 10) * mmToPxY));
                double resRightPx = Math.Max(28, Math.Min(180, ParseDouble(_reserveRight.Text, 70) * mmToPxX));
                double resBotPx = Math.Max(0, Math.Min(110, ParseDouble(_reserveBottom.Text, 35) * mmToPxY));

                AddRect(canvas, sx, sy, sw, sh, pal.PaperBg, pal.SheetOuterStroke, 1.6);
                AddRect(canvas, sx + mPxX, sy + mPxY, sw - 2 * mPxX, sh - 2 * mPxY, Brushes.Transparent, pal.SheetInnerStroke, 0.7);

                // Right Title Block reserve zone
                double tbX = sx + sw - mPxX - resRightPx;
                double tbY = sy + mPxY;
                double tbH = sh - 2 * mPxY;
                AddRect(canvas, tbX, tbY, resRightPx, tbH, pal.TitleBlockFill, pal.SheetOuterStroke, 1.1);
                if (resBotPx > 2)
                {
                    double botY = sy + sh - mPxY - resBotPx;
                    AddRect(canvas, sx + mPxX, botY, Math.Max(0, tbX - (sx + mPxX)), resBotPx, pal.ReserveFill, pal.SheetInnerStroke, 0.7);
                    AddCanvasText(canvas, sx + mPxX + 8, botY + Math.Max(2, resBotPx * 0.3), "Vùng dự trữ dưới (" + _reserveBottom.Text + " mm)", 8, pal.TextMuted);
                }

                DrawLine(canvas, tbX, tbY + tbH * 0.68, tbX + resRightPx, tbY + tbH * 0.68, pal.SheetOuterStroke, false);
                DrawLine(canvas, tbX, tbY + tbH * 0.83, tbX + resRightPx, tbY + tbH * 0.83, pal.SheetOuterStroke, false);
                DrawLine(canvas, tbX, tbY + tbH * 0.92, tbX + resRightPx, tbY + tbH * 0.92, pal.SheetOuterStroke, false);
                AddCanvasText(canvas, tbX + 8, tbY + 12, "KSTRUCT", 10.5, pal.AccentText, true);
                AddCanvasText(canvas, tbX + 8, tbY + 26, "REVIT 2024", 8, pal.TextMuted);
                AddCanvasText(canvas, tbX + 8, tbY + tbH * 0.68 + 5, "TÊN BẢN VẼ", 7.5, pal.TextMuted);
                AddCanvasText(canvas, tbX + 8, tbY + tbH * 0.68 + 18, sheetTitle.Length > 14 ? sheetTitle.Substring(0, 14) : sheetTitle, 8, pal.TextPrimary, true);
                AddCanvasText(canvas, tbX + 8, tbY + tbH * 0.83 + 4, "TỶ LỆ", 7.5, pal.TextMuted);
                AddCanvasText(canvas, tbX + 8, tbY + tbH * 0.83 + 16, "1:" + pScale + " / 1:" + sScale, 8, pal.TextPrimary, true);
                AddCanvasText(canvas, tbX + 8, tbY + tbH * 0.92 + 6, sheetNum, 9, pal.TextPrimary, true);

                var views = new List<Tuple<string, string, string>> { Tuple.Create("MB THÉP DƯỚI - " + mark, pScale, "planBot") };
                if (isPile) views.Add(Tuple.Create("MB THÉP TRÊN - " + mark, pScale, "planTop"));
                if (_planRing.IsChecked == true) views.Add(Tuple.Create("MB THÉP VÒNG - " + mark, pScale, "planTop"));
                if (_detailA.IsChecked == true) views.Add(Tuple.Create("MẶT CẮT A-A - " + mark, sScale, "secA"));
                if (_detailB.IsChecked == true) views.Add(Tuple.Create("MẶT CẮT B-B - " + mark, sScale, "secB"));

                double uLeft = sx + mPxX + 6;
                double uTop = sy + mPxY + 6;
                double fullUsableW = Math.Max(120, tbX - uLeft - 6);
                double uH = Math.Max(120, (sy + sh - mPxY - resBotPx) - uTop - 6);
                double uW = fullUsableW;
                if (_rebarSchedule.IsChecked == true)
                {
                    double schedPx = Math.Max(58, Math.Min(fullUsableW * 0.42,
                        FootingRebarSchedulePolicy.ClampScheduleWidthMm(ParseDouble(_scheduleWidth.Text, FootingRebarSchedulePolicy.DefaultScheduleWidthMm)) * mmToPxX));
                    double schedGap = 6;
                    if (fullUsableW - schedPx - schedGap >= 110)
                    {
                        uW = fullUsableW - schedPx - schedGap;
                        double schedX = uLeft + uW + schedGap;
                        double schedH = Math.Min(uH, 150);
                        AddRect(canvas, schedX, uTop, schedPx, schedH, pal.ReserveFill, pal.SheetOuterStroke, 0.9);
                        DrawLine(canvas, schedX, uTop + 16, schedX + schedPx, uTop + 16, pal.SheetOuterStroke, false);
                        DrawLine(canvas, schedX, uTop + 30, schedX + schedPx, uTop + 30, pal.SheetInnerStroke, false);
                        for (int rLine = 1; rLine <= 4; rLine++)
                            DrawLine(canvas, schedX, uTop + 30 + rLine * 22, schedX + schedPx, uTop + 30 + rLine * 22, pal.SheetInnerStroke, false);
                        AddCanvasText(canvas, schedX + 4, uTop + 3, "TKCT - " + mark, 7.5, pal.AccentText, true);
                        AddCanvasText(canvas, schedX + 4, uTop + 19, "SH | Ø | Hình | L | SL", 6.5, pal.TextMuted);
                    }
                }
                int cols = Math.Min(2, Math.Max(1, views.Count));
                int rows = (views.Count + cols - 1) / cols;
                double cellW = uW / cols;
                double cellH = uH / rows;
                double sPlan = Math.Min(cellW, cellH) * 0.44 / Math.Max(w, h);
                double sSecA = Math.Min(cellW, cellH) * 0.46 / Math.Max(w, d * 2.2);
                double sSecB = Math.Min(cellW, cellH) * 0.46 / Math.Max(h, d * 2.2);

                for (int i = 0; i < views.Count; i++)
                {
                    int r = i / cols, c = i % cols;
                    double slotX = uLeft + (c + 0.5) * cellW;
                    double slotY = uTop + (r + 0.45) * cellH;
                    string tag = views[i].Item3;
                    if (tag == "planBot")
                        DrawPlanGraphic(canvas, pal, _previewHost, box, local, w, h, cxLocal, cyLocal, pileLocals, offsetXFt, offsetYFt,
                            slotX, slotY, sPlan, isPile, false, true, mark, foundShape, rebarKind);
                    else if (tag == "planTop")
                        DrawPlanGraphic(canvas, pal, _previewHost, box, local, w, h, cxLocal, cyLocal, pileLocals, offsetXFt, offsetYFt,
                            slotX, slotY, sPlan, isPile, true, true, mark, foundShape, rebarKind);
                    else if (tag == "secA")
                        DrawSectionGraphic(canvas, pal, w, d, pileLocals, cxLocal, cyLocal, offsetXFt, false, _reverseX.IsChecked == true,
                            slotX, slotY - 4, sSecA, isPile, true, rebarKind);
                    else
                        DrawSectionGraphic(canvas, pal, h, d, pileLocals, cxLocal, cyLocal, offsetYFt, true, _reverseY.IsChecked == true,
                            slotX, slotY - 4, sSecB, isPile, true, rebarKind);

                    DrawViewportTitleRef(canvas, pal, slotX - Math.Min(72, cellW * 0.38), uTop + (r + 1) * cellH - 14, i + 1, views[i].Item1, views[i].Item2);
                }
            }

            _status.Text = "Đã chọn " + CheckedFootings.Count + " móng • " + (isPile ? "Đài cọc (BOT + TOP)" : "Móng đơn (BOT)") +
                " • Tỷ lệ 1:" + pScale + " / 1:" + sScale + " • Hủy không đổi mô hình.";
        }

        private void DrawPlanGraphic(Canvas canvas, FootingPreviewPalette pal, FamilyInstance host, BoundingBoxXYZ box, Transform local,
            double w, double h, double cxLocal, double cyLocal, List<XYZ> pileLocals, double offsetXFt, double offsetYFt,
            double cx, double cy, double scalePx, bool isPile, bool topLayer, bool compact,
            string mark, FoundationTagPreviewShape foundShape, RebarMultiTagPreviewKind rebarKind)
        {
            double pw = w * scalePx, ph = h * scalePx;
            double left = cx - pw / 2, top = cy - ph / 2;
            double cropPad = compact ? 6 : 12;

            // Revit Crop Box (blue dashed)
            var cropRect = AddRect(canvas, left - cropPad, top - cropPad, pw + 2 * cropPad, ph + 2 * cropPad, Brushes.Transparent, pal.CropBlue, 0.85);
            cropRect.StrokeDashArray = new DoubleCollection { 4, 2 };

            // Beam Breakline indicator when enabled
            if (_beamBreaks.IsChecked == true)
            {
                double bw = Math.Max(10, UnitUtils.ConvertToInternalUnits(300, UnitTypeId.Millimeters) * scalePx);
                double ext = compact ? 7 : 18;
                AddRect(canvas, left - cropPad - ext, cy - bw / 2, cropPad + ext, bw, pal.ReserveFill, pal.PileStroke, 0.9);
                double bx = left - cropPad;
                var zigzag = new WpfPolyline
                {
                    Stroke = pal.ConcreteStroke,
                    StrokeThickness = 1.1,
                    Points = new PointCollection
                    {
                        new Point(bx, cy - bw / 2 - 4), new Point(bx, cy - 4),
                        new Point(bx - 4, cy - 2), new Point(bx + 4, cy + 2),
                        new Point(bx, cy + 4), new Point(bx, cy + bw / 2 + 4)
                    }
                };
                canvas.Children.Add(zigzag);
            }

            // Footing outline
            AddRect(canvas, left, top, pw, ph, pal.ConcreteFill, pal.ConcreteStroke, 1.6);

            // Real piles from model (read-only)
            if (isPile && pileLocals.Count > 0)
            {
                double pr = Math.Max(3.5, UnitUtils.ConvertToInternalUnits(200, UnitTypeId.Millimeters) * scalePx);
                foreach (XYZ p in pileLocals)
                {
                    double x = cx + (p.X - cxLocal) * scalePx;
                    double y = cy - (p.Y - cyLocal) * scalePx;
                    var circle = new WpfEllipse { Width = pr * 2, Height = pr * 2, Stroke = pal.PileStroke, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 2 } };
                    Canvas.SetLeft(circle, x - pr); Canvas.SetTop(circle, y - pr);
                    canvas.Children.Add(circle);
                    DrawLine(canvas, x - pr - 3, y, x + pr + 3, y, pal.Centerline, true);
                    DrawLine(canvas, x, y - pr - 3, x, y + pr + 3, pal.Centerline, true);
                }
            }

            // Rebar rendering: Bending Detail 2024 / Plan Detail Component 2D vs Native Model Rebar
            Brush barBrush = topLayer ? pal.TopRebar : pal.BotRebar;
            bool use2D = _usePlanDetail.IsChecked == true || _usePlanBendingDetail.IsChecked == true;
            if (use2D)
            {
                double coverMm = Math.Max(20, ParseDouble(_planCoverMm.Text, 50));
                double envPad = Math.Max(compact ? 4 : 8, Math.Min(Math.Min(pw, ph) * 0.2,
                    UnitUtils.ConvertToInternalUnits(coverMm, UnitTypeId.Millimeters) * scalePx));
                var env = AddRect(canvas, left + envPad, top + envPad, Math.Max(4, pw - 2 * envPad), Math.Max(4, ph - 2 * envPad),
                    Brushes.Transparent, barBrush, compact ? 0.8 : 1.1);
                env.StrokeDashArray = new DoubleCollection { 4, 2 };
                // Representative symbolic X & Y 2D bars with hooks
                double yBar = top + ph * 0.68;
                double xBar = left + pw * 0.32;
                double hook = compact ? 4 : 8;
                var symX = new WpfPolyline
                {
                    Stroke = barBrush, StrokeThickness = compact ? 1.1 : 1.7,
                    Points = new PointCollection
                    {
                        new Point(left + envPad, yBar - hook), new Point(left + envPad, yBar),
                        new Point(left + pw - envPad, yBar), new Point(left + pw - envPad, yBar - hook)
                    }
                };
                var symY = new WpfPolyline
                {
                    Stroke = barBrush, StrokeThickness = compact ? 1.1 : 1.7,
                    Points = new PointCollection
                    {
                        new Point(xBar + hook, top + envPad), new Point(xBar, top + envPad),
                        new Point(xBar, top + ph - envPad), new Point(xBar + hook, top + ph - envPad)
                    }
                };
                canvas.Children.Add(symX);
                canvas.Children.Add(symY);
                if (!compact)
                    AddCanvasText(canvas, left + envPad + 3, top + envPad + 2, topLayer ? "2D-Top" : "2D-Bot", 8.5, barBrush, true);
            }
            else
            {
                List<List<XYZ>> barLines = GetCachedBarLines(host);
                double midZ = (box.Min.Z + box.Max.Z) * 0.5;
                foreach (List<XYZ> line in barLines)
                {
                    bool upper = line.Average(p => p.Z) >= midZ;
                    if (upper != topLayer) continue;
                    List<XYZ> proj = line.Select(local.Inverse.OfPoint).ToList();
                    for (int i = 1; i < proj.Count; i++)
                    {
                        DrawThinLine(canvas, cx + (proj[i - 1].X - cxLocal) * scalePx, cy - (proj[i - 1].Y - cyLocal) * scalePx,
                            cx + (proj[i].X - cxLocal) * scalePx, cy - (proj[i].Y - cyLocal) * scalePx, barBrush, compact ? 0.7 : 1.0);
                    }
                }
            }

            // Center column symbol
            double colW = Math.Max(8, UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters) * scalePx);
            AddRect(canvas, cx - colW / 2, cy - colW / 2, colW, colW, pal.ColumnFill, pal.ConcreteStroke, 1.2);

            // Section cut lines A-A and B-B (using FootingPileSectionAlignment!)
            if (_detailA.IsChecked == true)
            {
                double cutY = Math.Max(top + 6, Math.Min(top + ph - 6, cy - offsetXFt * scalePx));
                double lx1 = left - (compact ? 12 : 24), lx2 = left + pw + (compact ? 12 : 24);
                DrawLine(canvas, lx1, cutY, lx2, cutY, pal.CutBlue, true);
                double dirA = _reverseX.IsChecked == true ? 1 : -1;
                DrawThinLine(canvas, lx1 + 6, cutY, lx1 + 6, cutY + dirA * (compact ? 6 : 10), pal.CutBlue, 1.4);
                DrawThinLine(canvas, lx2 - 6, cutY, lx2 - 6, cutY + dirA * (compact ? 6 : 10), pal.CutBlue, 1.4);
                DrawSectionHead(canvas, pal, lx1, cutY, "A", compact);
                DrawSectionHead(canvas, pal, lx2, cutY, "A", compact);
            }
            if (_detailB.IsChecked == true)
            {
                double cutX = Math.Max(left + 6, Math.Min(left + pw - 6, cx + offsetYFt * scalePx));
                double ly1 = top - (compact ? 12 : 24), ly2 = top + ph + (compact ? 12 : 24);
                DrawLine(canvas, cutX, ly1, cutX, ly2, pal.CutBlue, true);
                double dirB = _reverseY.IsChecked == true ? -1 : 1;
                DrawThinLine(canvas, cutX, ly1 + 6, cutX + dirB * (compact ? 6 : 10), ly1 + 6, pal.CutBlue, 1.4);
                DrawThinLine(canvas, cutX, ly2 - 6, cutX + dirB * (compact ? 6 : 10), ly2 - 6, pal.CutBlue, 1.4);
                DrawSectionHead(canvas, pal, cutX, ly1, "B", compact);
                DrawSectionHead(canvas, pal, cutX, ly2, "B", compact);
            }

            // Revit 45-deg tick dimensions
            if (_dimensions.IsChecked == true)
            {
                double dimOff = compact ? 14 : 32;
                DrawRevitDimH(canvas, pal, left, left + pw, top - dimOff, Mm(w), compact);
                DrawRevitDimV(canvas, pal, left - dimOff, top, top + ph, Mm(h), compact);
                if (!compact && _fourSides.IsChecked == true)
                {
                    DrawRevitDimH(canvas, pal, left, left + pw, top + ph + dimOff, Mm(w), false);
                    DrawRevitDimV(canvas, pal, left + pw + dimOff, top, top + ph, Mm(h), false);
                }
            }

            // Read-only project Tag Families / 2D TextNote rendering
            if (_tags.IsChecked == true)
            {
                if (foundShape != FoundationTagPreviewShape.None)
                    DrawFoundationTagGraphic(canvas, pal, cx, cy, mark, foundShape, compact);
                bool showLayerNote = FootingDrawingLayerPolicy.CreateNote(true, _noteTop.IsChecked == true, _noteBot.IsChecked == true, topLayer, isPile);
                if (use2D && showLayerNote && !compact)
                {
                    double nx = left + pw + (_dimensions.IsChecked == true && _fourSides.IsChecked == true ? 54 : 26);
                    AddCanvasText(canvas, nx, top + 4, (topLayer ? "TOP" : "BOT") + " X: Ø-a (TextNote)", 9, barBrush, true);
                    AddCanvasText(canvas, nx, top + 20, (topLayer ? "TOP" : "BOT") + " Y: Ø-a (TextNote)", 9, barBrush, true);
                }
                else if (!use2D && showLayerNote && rebarKind != RebarMultiTagPreviewKind.None)
                {
                    double mraY = top + ph - (compact ? 11 : 20);
                    DrawMultiRebarTagGraphic(canvas, pal, left + 8, left + pw - 8, mraY, barBrush, rebarKind, topLayer, compact);
                }
            }
        }

        private void DrawSectionGraphic(Canvas canvas, FootingPreviewPalette pal, double span, double d, List<XYZ> pileLocals,
            double cxLocal, double cyLocal, double cutOffsetFt, bool isSectionB, bool reversed,
            double cx, double cy, double scalePx, bool isPile, bool compact, RebarMultiTagPreviewKind rebarKind)
        {
            double pw = span * scalePx, pd = d * scalePx;
            double left = cx - pw / 2, top = cy - pd * 0.5;
            double bottomMm = Math.Max(0, ParseDouble(_cropBottomMargin.Text, 500));
            double botExt = isPile ? Math.Min(compact ? 32 : 70, Math.Max(18, UnitUtils.ConvertToInternalUnits(bottomMm, UnitTypeId.Millimeters) * scalePx * 0.85)) : 14;
            double pad = compact ? 6 : 12;

            var cropRect = AddRect(canvas, left - pad, top - (compact ? 18 : 40), pw + 2 * pad, pd + botExt + (compact ? 24 : 50), Brushes.Transparent, pal.CropBlue, 0.85);
            cropRect.StrokeDashArray = new DoubleCollection { 4, 2 };

            // Column neck
            double colW = Math.Max(10, UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters) * scalePx);
            double colH = compact ? 16 : 34;
            AddRect(canvas, cx - colW / 2, top - colH, colW, colH, pal.ColumnFill, pal.ConcreteStroke, 1.3);

            // Piles below cap (filtered by active cut plane A-A or B-B)
            if (isPile)
            {
                double pileW = Math.Max(10, UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters) * scalePx);
                var xs = new List<double>();
                if (pileLocals.Count > 0)
                {
                    foreach (XYZ p in pileLocals)
                    {
                        double alongFt = isSectionB ? (p.Y - cyLocal) : (p.X - cxLocal);
                        double acrossFt = isSectionB ? (p.X - cxLocal) : (p.Y - cyLocal);
                        double distMm = UnitUtils.ConvertFromInternalUnits(Math.Abs(acrossFt - cutOffsetFt), UnitTypeId.Millimeters);
                        if (distMm <= 250.0)
                        {
                            double signedAlong = reversed ? -alongFt : alongFt;
                            double px = cx + signedAlong * scalePx;
                            if (xs.All(existing => Math.Abs(existing - px) > 3.0)) xs.Add(px);
                        }
                    }
                    if (xs.Count == 0)
                    {
                        xs = pileLocals.Select(p => cx + ((reversed ? -1 : 1) * (isSectionB ? (p.Y - cyLocal) : (p.X - cxLocal))) * scalePx)
                            .Distinct().Take(3).ToList();
                    }
                }
                else
                {
                    xs.Add(cx - pw * 0.28);
                    xs.Add(cx + pw * 0.28);
                }
                bool pile2D = _pileSection2D.IsChecked == true;
                foreach (double px in xs)
                {
                    double embed = Math.Max(4, UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters) * scalePx);
                    AddRect(canvas, px - pileW / 2, top + pd - embed, pileW, embed + botExt,
                        pile2D ? pal.Pile2DFill : pal.PileFill, pile2D ? pal.CutBlue : pal.ConcreteStroke, pile2D ? 1.4 : 1.2);
                    DrawLine(canvas, px, top + pd - embed - 5, px, top + pd + botExt + 4, pal.Centerline, true);
                    if (pile2D && !compact)
                        AddCanvasText(canvas, px - 14, top + pd + botExt * 0.45, "D Coc", 8.5, pal.AccentText, true);
                }
            }

            // Lean concrete + footing body
            AddRect(canvas, left - 4, top + pd, pw + 8, Math.Max(4, pd * 0.12), pal.LeanFill, pal.PileStroke, 0.8);
            AddRect(canvas, left, top, pw, pd, pal.ConcreteFill, pal.ConcreteStroke, 1.6);

            // Bottom & Top rebars
            double cover = Math.Max(4, pd * 0.12);
            var botBar = new WpfPolyline
            {
                Stroke = pal.BotRebar,
                StrokeThickness = compact ? 1.2 : 1.8,
                Points = new PointCollection
                {
                    new Point(left + cover, top + cover + 5), new Point(left + cover, top + pd - cover),
                    new Point(left + pw - cover, top + pd - cover), new Point(left + pw - cover, top + cover + 5)
                }
            };
            canvas.Children.Add(botBar);
            if (isPile)
            {
                var topBar = new WpfPolyline
                {
                    Stroke = pal.TopRebar,
                    StrokeThickness = compact ? 1.2 : 1.8,
                    Points = new PointCollection
                    {
                        new Point(left + cover, top + pd - cover - 5), new Point(left + cover, top + cover),
                        new Point(left + pw - cover, top + cover), new Point(left + pw - cover, top + pd - cover - 5)
                    }
                };
                canvas.Children.Add(topBar);
            }

            if (_dimensions.IsChecked == true && !compact)
            {
                DrawRevitDimH(canvas, pal, left, left + pw, top - colH - 16, Mm(span), false);
                DrawRevitDimV(canvas, pal, left - 28, top, top + pd, Mm(d), false);
            }
            if (_tags.IsChecked == true && !compact && rebarKind != RebarMultiTagPreviewKind.None)
            {
                AddCanvasText(canvas, left + pw + 18, top + pd - cover - 6, "BOT (" + FootingDrawingTagPreviewStyle.DescribeRebarKind(rebarKind) + ")", 9.5, pal.BotRebar, true);
                if (isPile) AddCanvasText(canvas, left + pw + 18, top + cover - 4, "TOP (" + FootingDrawingTagPreviewStyle.DescribeRebarKind(rebarKind) + ")", 9.5, pal.TopRebar, true);
            }
        }

        private static void DrawFoundationTagGraphic(Canvas canvas, FootingPreviewPalette pal, double x, double y, string text, FoundationTagPreviewShape shape, bool compact)
        {
            double fs = compact ? 8 : 10;
            if (shape == FoundationTagPreviewShape.Circle)
            {
                double r = compact ? 9 : 13;
                var c = new WpfEllipse { Width = r * 2, Height = r * 2, Fill = pal.TagBg, Stroke = pal.ConcreteStroke, StrokeThickness = 1.1 };
                Canvas.SetLeft(c, x - r); Canvas.SetTop(c, y - r); canvas.Children.Add(c);
                AddCanvasText(canvas, x - r + 4, y - fs * 0.65, text, fs, pal.TextPrimary, true);
            }
            else if (shape == FoundationTagPreviewShape.Leader)
            {
                double lx = x + (compact ? 16 : 26), ly = y - (compact ? 14 : 22);
                var poly = new WpfPolyline { Stroke = pal.ConcreteStroke, StrokeThickness = 0.9, Points = new PointCollection { new Point(x, y), new Point(lx, ly), new Point(lx + 28, ly) } };
                canvas.Children.Add(poly);
                AddCanvasText(canvas, lx + 2, ly - fs - 3, text, fs, pal.TextPrimary, true);
            }
            else if (shape == FoundationTagPreviewShape.Plain)
            {
                AddCanvasText(canvas, x - 12, y - fs * 0.65, text, fs + 1, pal.TextPrimary, true);
            }
            else
            {
                double w = compact ? 26 : 38, h = compact ? 13 : 17;
                AddRect(canvas, x - w / 2, y - h / 2, w, h, pal.TagBg, pal.ConcreteStroke, 1.1);
                AddCanvasText(canvas, x - w / 2 + 5, y - h / 2 + 1, text, fs, pal.TextPrimary, true);
            }
        }

        private static void DrawMultiRebarTagGraphic(Canvas canvas, FootingPreviewPalette pal, double x1, double x2, double y, Brush brush,
            RebarMultiTagPreviewKind kind, bool topLayer, bool compact)
        {
            DrawThinLine(canvas, x1, y, x2, y, brush, 0.9);
            DrawThinLine(canvas, x1 - 3, y + 3, x1 + 3, y - 3, brush, 1.1);
            DrawThinLine(canvas, x2 - 3, y + 3, x2 + 3, y - 3, brush, 1.1);
            string text = kind == RebarMultiTagPreviewKind.Count || kind == RebarMultiTagPreviewKind.Bubble
                ? (topLayer ? "nØ-a (TOP)" : "nØ-a (BOT)") : (topLayer ? "Ø-a (TOP)" : "Ø-a (BOT)");
            double fs = compact ? 7.5 : 9.5;
            if (kind == RebarMultiTagPreviewKind.Bubble)
            {
                double bx = x2 + (compact ? 10 : 14);
                var c = new WpfEllipse { Width = compact ? 10 : 14, Height = compact ? 10 : 14, Fill = pal.TagBg, Stroke = brush, StrokeThickness = 1 };
                Canvas.SetLeft(c, bx - (compact ? 5 : 7)); Canvas.SetTop(c, y - (compact ? 5 : 7)); canvas.Children.Add(c);
                AddCanvasText(canvas, bx - 3, y - (compact ? 5 : 6), topLayer ? "2" : "1", compact ? 7 : 8.5, brush, true);
                AddCanvasText(canvas, bx + (compact ? 7 : 10), y - fs * 0.6, text, fs, brush, true);
            }
            else if (kind == RebarMultiTagPreviewKind.Underline)
            {
                double tx = x2 + (compact ? 6 : 12), ty = y - (compact ? 8 : 12);
                var poly = new WpfPolyline { Stroke = brush, StrokeThickness = 0.9, Points = new PointCollection { new Point(x2, y), new Point(tx, ty), new Point(tx + 44, ty) } };
                canvas.Children.Add(poly);
                AddCanvasText(canvas, tx + 2, ty - fs - 2, text, fs, brush, true);
            }
            else
            {
                AddCanvasText(canvas, (x1 + x2) * 0.5 - 22, y - fs - 3, text, fs, brush, true);
            }
        }

        private static void DrawSectionHead(Canvas canvas, FootingPreviewPalette pal, double x, double y, string letter, bool compact)
        {
            double r = compact ? 5.5 : 8;
            var circle = new WpfEllipse { Width = r * 2, Height = r * 2, Fill = pal.TagBg, Stroke = pal.CutBlue, StrokeThickness = 1.2 };
            Canvas.SetLeft(circle, x - r); Canvas.SetTop(circle, y - r); canvas.Children.Add(circle);
            AddCanvasText(canvas, x - (compact ? 2.5 : 3.5), y - (compact ? 5.5 : 7), letter, compact ? 7.5 : 10, pal.AccentText, true);
        }

        private static void DrawRevitDimH(Canvas canvas, FootingPreviewPalette pal, double x1, double x2, double y, string label, bool compact)
        {
            double tick = compact ? 2.5 : 4;
            DrawThinLine(canvas, x1 - 4, y, x2 + 4, y, pal.DimStroke, 0.8);
            DrawThinLine(canvas, x1 - tick, y + tick, x1 + tick, y - tick, pal.DimStroke, 1.3);
            DrawThinLine(canvas, x2 - tick, y + tick, x2 + tick, y - tick, pal.DimStroke, 1.3);
            AddCanvasText(canvas, (x1 + x2) * 0.5 - 14, y - (compact ? 11 : 14), label, compact ? 8 : 10.5, pal.DimText, true);
        }

        private static void DrawRevitDimV(Canvas canvas, FootingPreviewPalette pal, double x, double y1, double y2, string label, bool compact)
        {
            double tick = compact ? 2.5 : 4;
            DrawThinLine(canvas, x, y1 - 4, x, y2 + 4, pal.DimStroke, 0.8);
            DrawThinLine(canvas, x - tick, y1 + tick, x + tick, y1 - tick, pal.DimStroke, 1.3);
            DrawThinLine(canvas, x - tick, y2 + tick, x + tick, y2 - tick, pal.DimStroke, 1.3);
            AddCanvasText(canvas, x - (compact ? 24 : 32), (y1 + y2) * 0.5 - 6, label, compact ? 8 : 10.5, pal.DimText, true);
        }

        private static void DrawViewportTitleRef(Canvas canvas, FootingPreviewPalette pal, double x, double y, int num, string title, string scale)
        {
            var c = new WpfEllipse { Width = 14, Height = 14, Fill = pal.TagBg, Stroke = pal.ConcreteStroke, StrokeThickness = 1 };
            Canvas.SetLeft(c, x - 7); Canvas.SetTop(c, y - 7); canvas.Children.Add(c);
            AddCanvasText(canvas, x - 3, y - 6, num.ToString(), 8.5, pal.TextPrimary, true);
            DrawThinLine(canvas, x + 9, y, x + 145, y, pal.ConcreteStroke, 0.9);
            AddCanvasText(canvas, x + 12, y - 11, title, 8, pal.TextPrimary, true);
            AddCanvasText(canvas, x + 12, y + 1, "Tỷ lệ 1 : " + scale, 7.5, pal.TextMuted);
        }

        private static WpfRect AddRect(Canvas canvas, double x, double y, double w, double h, Brush fill, Brush stroke, double thickness)
        {
            var rect = new WpfRect { Width = Math.Max(0, w), Height = Math.Max(0, h), Fill = fill, Stroke = stroke, StrokeThickness = thickness };
            Canvas.SetLeft(rect, x); Canvas.SetTop(rect, y); canvas.Children.Add(rect);
            return rect;
        }

        private static void DrawThinLine(Canvas canvas, double x1, double y1, double x2, double y2, Brush brush, double thickness)
        {
            canvas.Children.Add(new WpfLine { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = thickness });
        }

        private static void AddCanvasText(Canvas canvas, double x, double y, string text, double size, Brush brush, bool bold = false)
        {
            var tb = new TextBlock { Text = text, FontSize = size, Foreground = brush, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            Canvas.SetLeft(tb, x); Canvas.SetTop(tb, y); canvas.Children.Add(tb);
        }

        private List<XYZ> GetCachedVertices(FamilyInstance host)
        {
            if (!_previewVertices.TryGetValue(host.Id.Value, out List<XYZ> vertices))
            {
                vertices = FootingDrawingGeometry.WorldVertices(host);
                _previewVertices[host.Id.Value] = vertices;
            }
            return vertices;
        }

        private List<List<XYZ>> GetCachedBarLines(FamilyInstance host)
        {
            if (!_previewBars.TryGetValue(host.Id.Value, out List<List<XYZ>> barLines))
            {
                barLines = new List<List<XYZ>>();
                foreach (Rebar rebar in new FilteredElementCollector(_doc).OfClass(typeof(Rebar)).Cast<Rebar>().Where(r => r.GetHostId() == host.Id))
                {
                    for (int index = 0; index < rebar.NumberOfBarPositions && barLines.Count < 400; index++)
                    {
                        if (!rebar.DoesBarExistAtPosition(index)) continue;
                        try
                        {
                            foreach (Curve curve in rebar.GetTransformedCenterlineCurves(false, false, false, MultiplanarOption.IncludeAllMultiplanarCurves, index))
                                barLines.Add(curve.Tessellate().ToList());
                        }
                        catch { /* Unavailable geometry is omitted from preview, not invented. */ }
                    }
                }
                _previewBars[host.Id.Value] = barLines;
            }
            return barLines;
        }

        private List<XYZ> GetCachedPileLocals(FamilyInstance host, Transform local)
        {
            if (!_previewPiles.TryGetValue(host.Id.Value, out List<XYZ> locals))
            {
                locals = new List<XYZ>();
                try
                {
                    var warnings = new List<string>();
                    foreach (FamilyInstance pile in FootingPileResolver.Resolve(_doc, host, _pileFamilyFilter.Text, warnings))
                        if (pile.Location is LocationPoint lp) locals.Add(local.Inverse.OfPoint(lp.Point));
                }
                catch { /* Read-only preview; skip if pile filter is incomplete. */ }
                _previewPiles[host.Id.Value] = locals;
            }
            return locals;
        }

        private static string Mm(double feet) => UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters).ToString("0.##");
    }
}
