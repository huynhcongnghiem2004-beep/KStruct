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
        private readonly CheckBox _templateOnce = new CheckBox { Content = "Áp template một lần, chỉnh view riêng", IsChecked = true };
        private readonly CheckBox _beamBreaks = new CheckBox { Content = "Đặt Breakline tại dầm cắt biên crop", IsChecked = true };
        private readonly CheckBox _reverseBreak = new CheckBox { Content = "Đảo phía che của Breakline" };
        private readonly ComboBox _breakLine = new ComboBox();
        private readonly TextBox _breakPadding = new TextBox { Text = "1" };
        private readonly CheckBox _fourSides = new CheckBox { Content = "Dim hai lớp × bốn cạnh", IsChecked = true };
        private readonly CheckBox _reverseX = new CheckBox { Content = "Đảo chiều A–A" };
        private readonly CheckBox _reverseY = new CheckBox { Content = "Đảo chiều B–B" };
        private readonly TextBox _sectionDepth = new TextBox { Text = "1200" };
        private readonly CheckBox _autoSectionX = new CheckBox
            { Content = "Tự căn A–A qua hàng tim cọc", IsChecked = true };
        private readonly CheckBox _autoSectionY = new CheckBox
            { Content = "Tự căn B–B qua hàng tim cọc", IsChecked = true };
        private readonly TextBox _sectionXOffset = new TextBox { Text = "0" };
        private readonly TextBox _sectionYOffset = new TextBox { Text = "0" };
        private readonly TextBox _dimOffset = new TextBox { Text = "8" };
        private readonly TextBox _dimGap = new TextBox { Text = "6" };
        private readonly TextBox _reserveRight = new TextBox { Text = "70" };
        private readonly TextBox _reserveBottom = new TextBox { Text = "35" };
        private readonly TextBox _sheetMargin = new TextBox { Text = "10" };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        private readonly TextBlock _hostSummary = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        private readonly TextBlock _layerSummary = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, FontWeight = FontWeights.SemiBold };
        private readonly TextBlock _tagDetectNote = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
        private readonly TextBlock _previewSubtitle = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5 };
        private readonly TextBlock _revitScaleBadge = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        private readonly TextBlock _revitCutBadge = new TextBlock { FontSize = 11.5 };
        private UIElement _sourcePlanWrap;
        private UIElement _newSheetFields;
        private UIElement _existingSheetField;
        private UIElement _breakFields;
        private UIElement _plan2DFields;
        private UIElement _pile2DFields;
        private UIElement _advancedPanel;
        private Button _toggleAdvancedBtn;
        private bool _advancedVisible;
        private Button _modeSheetBtn;
        private Button _modePlanBtn;
        private Button _modeSectionBtn;
        private string _previewMode = "sheet"; // "sheet" | "plan" | "section"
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
                Background = Brushes.White,
                BorderBrush = Brush("#D5E3EF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7, 10, 7)
            };
            var footer = new DockPanel();
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            actions.Children.Add(new Button { Content = "Hủy", IsCancel = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) });
            var create = new Button
            {
                Content = "Tạo hồ sơ",
                IsDefault = true,
                Background = Brush("#006CD8"),
                Foreground = Brushes.White,
                BorderBrush = Brush("#005BB5"),
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(22, 6, 22, 6),
                Margin = new Thickness(0)
            };
            create.Click += (s, e) => Accept();
            actions.Children.Add(create);
            DockPanel.SetDock(actions, Dock.Right);
            footer.Children.Add(actions);
            _status.VerticalAlignment = VerticalAlignment.Center;
            _status.Foreground = Brush("#475569");
            _status.Margin = new Thickness(0, 0, 12, 0);
            footer.Children.Add(_status);
            footerBorder.Child = footer;
            Grid.SetRow(footerBorder, 2);
            root.Children.Add(footerBorder);

            // Relax legacy minimum widths so controls fit cleanly
            foreach (ComboBox box in new[] { _profiles, _planType, _detailType, _titleBlock, _planTemplate, _sectionTemplate,
                _rebarTag, _planTopDetail, _planBotDetail, _pileSectionFamily, _foundationTag, _dimension, _existingSheet, _sourcePlan, _breakLine })
                box.MinWidth = 0;
            foreach (TextBox box in new[] { _sheetPrefix, _sheetName, _viewName, _profileName, _planScale, _sectionScale, _cropMargin, _cropBottomMargin })
                box.MinWidth = 0;

            foreach (TextBox box in new[] { _breakPadding, _sectionDepth, _sectionXOffset, _sectionYOffset, _dimOffset, _dimGap,
                _reserveRight, _reserveBottom, _sheetMargin, _sheetPrefix, _sheetName })
                box.TextChanged += (s, e) => RefreshPreviews();
            _pileFamilyFilter.TextChanged += (s, e) => { _previewPiles.Clear(); RefreshPreviews(); };
            foreach (CheckBox box in new[] { _fourSides, _reverseX, _reverseY, _autoSectionX, _autoSectionY, _beamBreaks, _reverseBreak })
            {
                box.Checked += (s, e) => RefreshPreviews();
                box.Unchecked += (s, e) => RefreshPreviews();
            }

            _previewHost = footings.FirstOrDefault();
            UpdateHostLabels();
            return root;
        }

        private UIElement BuildTopPresetBar()
        {
            var bar = new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush("#D5E3EF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7, 10, 7)
            };
            var dock = new DockPanel();
            var titleStack = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            titleStack.Children.Add(new TextBlock
            {
                Text = "KStruct  |  Tạo hồ sơ móng cọc & móng đơn",
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brush("#135B96")
            });
            _hostSummary.Foreground = Brush("#64748B");
            _hostSummary.FontSize = 11.5;
            titleStack.Children.Add(_hostSummary);
            DockPanel.SetDock(titleStack, Dock.Left);
            dock.Children.Add(titleStack);

            var topActions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            topActions.Children.Add(new TextBlock { Text = "Mẫu:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0), FontSize = 12, Foreground = Brush("#475569") });
            _profiles.Width = 150;
            _profiles.Margin = new Thickness(0, 0, 6, 0);
            _profiles.SelectionChanged += (s, e) =>
            {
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
            if (_toggleAdvancedBtn != null)
            {
                _toggleAdvancedBtn.Content = _advancedVisible ? "⚙ Thu gọn ▴" : "⚙ Nâng cao ▾";
                _toggleAdvancedBtn.Background = _advancedVisible ? Brush("#E0F2FE") : Brushes.White;
                _toggleAdvancedBtn.Foreground = _advancedVisible ? Brush("#0369A1") : Brush("#1E293B");
            }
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

            // Top view mode switcher: Sheet A3 | Mặt bằng | Mặt cắt A-A
            var headerDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var modeBar = new StackPanel { Orientation = Orientation.Horizontal };
            _modeSheetBtn = MakeModeButton("Sheet A3", "sheet");
            _modePlanBtn = MakeModeButton("Mặt bằng", "plan");
            _modeSectionBtn = MakeModeButton("Mặt cắt A–A", "section");
            modeBar.Children.Add(_modeSheetBtn);
            modeBar.Children.Add(_modePlanBtn);
            modeBar.Children.Add(_modeSectionBtn);
            DockPanel.SetDock(modeBar, Dock.Right);
            headerDock.Children.Add(modeBar);
            _previewSubtitle.Foreground = Brush("#53677D");
            _previewSubtitle.VerticalAlignment = VerticalAlignment.Center;
            headerDock.Children.Add(_previewSubtitle);
            DockPanel.SetDock(headerDock, Dock.Top);
            body.Children.Add(headerDock);

            // Bottom mini Revit View Control Bar
            var controlBar = new Border
            {
                Background = Brush("#F1F5F9"),
                BorderBrush = Brush("#CBD5E1"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 6, 0, 0)
            };
            var barDock = new DockPanel();
            _revitCutBadge.Foreground = Brush("#0369A1");
            DockPanel.SetDock(_revitCutBadge, Dock.Right);
            barDock.Children.Add(_revitCutBadge);
            var leftInfo = new StackPanel { Orientation = Orientation.Horizontal };
            _revitScaleBadge.Margin = new Thickness(0, 0, 12, 0);
            leftInfo.Children.Add(_revitScaleBadge);
            leftInfo.Children.Add(new TextBlock { Text = "Detail: Fine  •  Structural", FontSize = 11.5, Foreground = Brush("#475569") });
            barDock.Children.Add(leftInfo);
            controlBar.Child = barDock;
            DockPanel.SetDock(controlBar, Dock.Bottom);
            body.Children.Add(controlBar);

            // Drafting Workspace (Revit white paper inside neutral frame)
            _revitCanvas = new Canvas { Width = 640, Height = 455, Background = Brushes.White };
            var paper = new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush("#94A3B8"),
                BorderThickness = new Thickness(1),
                Child = new Viewbox { Child = _revitCanvas, Stretch = Stretch.Uniform }
            };
            var workspace = new Border
            {
                Background = Brush("#E2E8F0"),
                BorderBrush = Brush("#CBD5E1"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8),
                Child = paper
            };
            body.Children.Add(workspace);

            UpdateModeButtonStyles();
            return CreateCard("XEM TRƯỚC GIẢ LẬP REVIT", "Nhận diện Family Tag & hình học thực từ project", body);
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
            _layerSummary.Foreground = Brush("#135B96");
            _layerSummary.FontSize = 11.5;
            DockPanel.SetDock(_layerSummary, Dock.Right);
            viewsHeader.Children.Add(_layerSummary);
            viewsHeader.Children.Add(GroupTitle("Bản vẽ cần tạo"));
            viewsBox.Children.Add(viewsHeader);
            var cutChecks = new WrapPanel();
            _callouts.Margin = new Thickness(0, 2, 14, 2);
            _detailA.Content = "Mặt cắt A–A"; _detailA.Margin = new Thickness(0, 2, 14, 2);
            _detailB.Content = "Mặt cắt B–B"; _detailB.Margin = new Thickness(0, 2, 0, 2);
            cutChecks.Children.Add(_callouts);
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
            rootStack.Children.Add(SectionBox(sheetBox));

            // 5. Annotations (2 checkboxes + auto-detected tag note)
            var annoBox = new StackPanel();
            var annoRow = new WrapPanel();
            _dimensions.Margin = new Thickness(0, 2, 18, 2);
            _tags.Margin = new Thickness(0, 2, 0, 2);
            annoRow.Children.Add(_dimensions);
            annoRow.Children.Add(_tags);
            annoBox.Children.Add(annoRow);
            _tagDetectNote.Foreground = Brush("#0369A1");
            _tagDetectNote.Margin = new Thickness(0, 4, 0, 0);
            annoBox.Children.Add(_tagDetectNote);
            rootStack.Children.Add(SectionBox(annoBox));

            // 6. Collapsible Advanced Tabs (all technical / 2D / preset management controls)
            var advTabs = new TabControl { Margin = new Thickness(0, 6, 0, 0) };

            // Advanced Tab 1: View, Template & Tuyến cắt
            var advView = new StackPanel();
            var kindRow = TwoColumnGrid();
            AddLabeledColumn(kindRow, 0, "Loại móng", _footingKind);
            var srcPanel = new StackPanel();
            Field(srcPanel, "View nguồn (Callout)", _sourcePlan);
            _sourcePlanWrap = srcPanel;
            Grid.SetColumn(srcPanel, 1);
            kindRow.Children.Add(srcPanel);
            advView.Children.Add(SectionBox(kindRow));

            var cropGrid = TwoColumnGrid();
            AddLabeledColumn(cropGrid, 0, "Crop mép (mm)", _cropMargin);
            AddLabeledColumn(cropGrid, 1, "Đáy cọc (mm)", _cropBottomMargin);
            advView.Children.Add(SectionBox(cropGrid));

            var tplBox = new StackPanel();
            tplBox.Children.Add(GroupTitle("View & Template"));
            var tplGrid1 = TwoColumnGrid();
            AddLabeledColumn(tplGrid1, 0, "View Type mặt bằng", _planType);
            AddLabeledColumn(tplGrid1, 1, "Detail Type (A–A / B–B)", _detailType);
            tplBox.Children.Add(tplGrid1);
            var tplGrid2 = TwoColumnGrid();
            AddLabeledColumn(tplGrid2, 0, "Template mặt bằng", _planTemplate);
            AddLabeledColumn(tplGrid2, 1, "Template mặt cắt", _sectionTemplate);
            tplBox.Children.Add(tplGrid2);
            tplBox.Children.Add(_templateOnce);
            advView.Children.Add(SectionBox(tplBox));

            var cutDetailBox = new StackPanel();
            cutDetailBox.Children.Add(GroupTitle("Tuyến cắt A–A / B–B"));
            Field(cutDetailBox, "Chiều sâu nhìn mặt cắt (mm)", _sectionDepth);
            var cutCols = TwoColumnGrid();
            var colA = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            colA.Children.Add(_autoSectionX);
            Field(colA, "A–A: lệch theo Y (mm)", _sectionXOffset);
            colA.Children.Add(_reverseX);
            var colB = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            colB.Children.Add(_autoSectionY);
            Field(colB, "B–B: lệch theo X (mm)", _sectionYOffset);
            colB.Children.Add(_reverseY);
            Grid.SetColumn(colA, 0); Grid.SetColumn(colB, 1);
            cutCols.Children.Add(colA); cutCols.Children.Add(colB);
            cutDetailBox.Children.Add(cutCols);
            advView.Children.Add(SectionBox(cutDetailBox));
            AddTab(advTabs, "View & Cắt", advView);

            // Advanced Tab 2: Dim, Tag, Breakline & Lề Sheet
            var advAnno = new StackPanel();
            var dtBox = new StackPanel();
            dtBox.Children.Add(GroupTitle("Loại Dim & Tag"));
            Field(dtBox, "Dimension Type", _dimension);
            dtBox.Children.Add(_fourSides);
            Field(dtBox, "Multi-Rebar Annotation Type", _rebarTag);
            Field(dtBox, "Tag móng / cọc", _foundationTag);
            advAnno.Children.Add(SectionBox(dtBox));

            var dimBreakBox = new StackPanel();
            dimBreakBox.Children.Add(GroupTitle("Khoảng cách Dim, Ghi chú & Breakline"));
            var dimGapGrid = TwoColumnGrid();
            AddLabeledColumn(dimGapGrid, 0, "Lớp dim 1 (mm giấy)", _dimOffset);
            AddLabeledColumn(dimGapGrid, 1, "Cách hai lớp (mm giấy)", _dimGap);
            dimBreakBox.Children.Add(dimGapGrid);
            var noteRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
            _noteBot.Margin = new Thickness(0, 2, 14, 2);
            noteRow.Children.Add(_noteBot); noteRow.Children.Add(_noteTop);
            dimBreakBox.Children.Add(noteRow);
            dimBreakBox.Children.Add(_beamBreaks);
            var brkPanel = new StackPanel { Margin = new Thickness(12, 2, 0, 0) };
            var brkGrid = TwoColumnGrid();
            AddLabeledColumn(brkGrid, 0, "Family / Type Breakline", _breakLine);
            AddLabeledColumn(brkGrid, 1, "Dư hai đầu (mm giấy)", _breakPadding);
            brkPanel.Children.Add(brkGrid);
            brkPanel.Children.Add(_reverseBreak);
            _breakFields = brkPanel;
            dimBreakBox.Children.Add(brkPanel);
            advAnno.Children.Add(SectionBox(dimBreakBox));

            var sheetDetailBox = new StackPanel();
            sheetDetailBox.Children.Add(GroupTitle("Đặt tên View & Lề Sheet"));
            Field(sheetDetailBox, "Mẫu tên View ({Role}, {Mark}, {Id})", _viewName);
            var marginGrid = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            for (int c = 0; c < 3; c++) marginGrid.ColumnDefinitions.Add(new ColumnDefinition());
            AddCompactField(marginGrid, 0, "Lề sheet (mm)", _sheetMargin, "Lề khổ giấy (mm giấy)");
            AddCompactField(marginGrid, 1, "Chừa phải (mm)", _reserveRight, "Vùng dành cho khung tên bên phải");
            AddCompactField(marginGrid, 2, "Chừa dưới (mm)", _reserveBottom, "Vùng dành cho ghi chú phía dưới");
            sheetDetailBox.Children.Add(marginGrid);
            advAnno.Children.Add(SectionBox(sheetDetailBox));
            AddTab(advTabs, "Dim, Tag & Lề", advAnno);

            // Advanced Tab 3: Ký hiệu 2D & Quản lý Mẫu (Preset)
            var detail2D = new StackPanel();
            var presetBox = new StackPanel();
            presetBox.Children.Add(GroupTitle("Quản lý mẫu cấu hình (Preset)"));
            Field(presetBox, "Tên mẫu mới", _profileName);
            var presetBtns = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
            AddCompactButton(presetBtns, "Lưu mẫu", SaveProfile);
            AddCompactButton(presetBtns, "Xóa mẫu", DeleteProfile);
            AddCompactButton(presetBtns, "Nhập XML", ImportProfiles);
            AddCompactButton(presetBtns, "Xuất XML", ExportProfiles);
            presetBox.Children.Add(presetBtns);
            presetBox.Children.Add(_remember);
            detail2D.Children.Add(SectionBox(presetBox));

            var plan2DBox = new StackPanel();
            plan2DBox.Children.Add(_usePlanDetail);
            var plan2DPanel = new StackPanel { Margin = new Thickness(8, 4, 0, 0) };
            var plan2DTypes = TwoColumnGrid();
            AddLabeledColumn(plan2DTypes, 0, "Detail Item thép TOP", _planTopDetail);
            AddLabeledColumn(plan2DTypes, 1, "Detail Item thép BOT", _planBotDetail);
            plan2DPanel.Children.Add(plan2DTypes);
            plan2DPanel.Children.Add(_alignRebarCover);
            plan2DPanel.Children.Add(_readHostCover);
            Field(plan2DPanel, "Lớp bảo vệ dự phòng C (mm)", _planCoverMm);
            var exprGrid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            for (int c = 0; c < 4; c++) exprGrid.ColumnDefinitions.Add(new ColumnDefinition());
            exprGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            exprGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < FootingPlanDetailComponentSizing.Names.Length; i++)
            {
                var cell = new StackPanel { Margin = new Thickness(i % 4 == 0 ? 0 : 4, 2, 0, 2) };
                cell.Children.Add(new TextBlock { Text = FootingPlanDetailComponentSizing.Names[i], FontSize = 11, Foreground = Brush("#475569") });
                _planExpressions[i].MinWidth = 0;
                cell.Children.Add(_planExpressions[i]);
                Grid.SetRow(cell, i / 4); Grid.SetColumn(cell, i % 4);
                exprGrid.Children.Add(cell);
            }
            plan2DPanel.Children.Add(exprGrid);
            var auditActions = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            AddButton(auditActions, "Kiểm tra công thức Family", AuditPlanDetailFamily);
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
            AddLabeledColumn(pileMetaGrid, 0, "Tham số đường kính cọc", _pileDiameterParameter);
            AddLabeledColumn(pileMetaGrid, 1, "Từ khóa Family cọc", _pileFamilyFilter);
            pile2DPanel.Children.Add(pileMetaGrid);
            var pileAudit = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            AddButton(pileAudit, "Kiểm tra Family Cọc 2D", AuditPileFamily);
            pile2DPanel.Children.Add(pileAudit);
            pile2DPanel.Children.Add(_pileOriginConfirmed);
            _pile2DFields = pile2DPanel;
            pile2DBox.Children.Add(pile2DPanel);
            detail2D.Children.Add(SectionBox(pile2DBox));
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
            if (_sourcePlanWrap != null) _sourcePlanWrap.Opacity = callout ? 1.0 : 0.5;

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
            _rebarTag.IsEnabled = tags && _usePlanDetail.IsChecked != true;
            _foundationTag.IsEnabled = tags;

            bool brk = _beamBreaks.IsChecked == true;
            if (_breakFields != null) _breakFields.Visibility = brk ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            bool plan2D = _usePlanDetail.IsChecked == true;
            _planTopDetail.IsEnabled = _planBotDetail.IsEnabled = plan2D;
            if (_plan2DFields != null) _plan2DFields.Visibility = plan2D ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            bool pile2D = _pileSection2D.IsChecked == true && _pileSection2D.IsEnabled;
            _pileSectionFamily.IsEnabled = pile2D;
            if (_pile2DFields != null) _pile2DFields.Visibility = _pileSection2D.IsChecked == true ? WpfVisibility.Visible : WpfVisibility.Collapsed;

            // Update read-only project Tag Family detection summary
            Element foundTag = Selected(_foundationTag);
            MultiReferenceAnnotationType mraType = Selected(_rebarTag) as MultiReferenceAnnotationType;
            Element mraChildTag = mraType == null ? null : _doc.GetElement(mraType.TagTypeId);
            FoundationTagPreviewShape foundShape = FootingDrawingTagPreviewStyle.DetectFoundationTag(FamilyName(foundTag), TypeName(foundTag));
            RebarMultiTagPreviewKind rebarKind = FootingDrawingTagPreviewStyle.DetectRebarMultiTag(mraType?.Name, FamilyName(mraChildTag), TypeName(mraChildTag));
            _tagDetectNote.Text = tags
                ? "Nhận diện từ project: Tag móng (" + FootingDrawingTagPreviewStyle.DescribeFoundationShape(foundShape) +
                  ") • MRA (" + FootingDrawingTagPreviewStyle.DescribeRebarKind(rebarKind) + ")"
                : "Đang tắt gắn Tag";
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
            var btn = new Button { Content = text, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(3, 0, 0, 0), FontSize = 11.5 };
            btn.Click += (s, e) => { _previewMode = mode; UpdateModeButtonStyles(); RefreshPreviews(); };
            return btn;
        }

        private void UpdateModeButtonStyles()
        {
            foreach (var pair in new[] { Tuple.Create(_modeSheetBtn, "sheet"), Tuple.Create(_modePlanBtn, "plan"), Tuple.Create(_modeSectionBtn, "section") })
            {
                if (pair.Item1 == null) continue;
                bool active = _previewMode == pair.Item2;
                pair.Item1.Background = active ? Brush("#006CD8") : Brushes.White;
                pair.Item1.Foreground = active ? Brushes.White : Brush("#174A75");
                pair.Item1.BorderBrush = active ? Brush("#005BB5") : Brush("#B7D0E5");
            }
        }

        private static Grid TwoColumnGrid()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition());
            return g;
        }

        private static Border SectionBox(UIElement content) => new Border
        {
            Background = Brush("#F8FAFC"),
            BorderBrush = Brush("#DCE6F0"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 6, 8, 8),
            Margin = new Thickness(0, 4, 0, 4),
            Child = content
        };

        private static TextBlock GroupTitle(string text) => new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("#135B96"),
            Margin = new Thickness(0, 0, 0, 3)
        };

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
            panel.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Brush("#475569"), Margin = new Thickness(0, 2, 0, 2) });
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

        private static TextBlock Note(string text) => new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("#53677D"),
            Margin = new Thickness(0, 4, 0, 4),
            FontSize = 11.5
        };

        private static void AddColumn(Grid grid, UIElement element, int column)
        {
            Grid.SetColumn(element, column);
            if (element is FrameworkElement f) f.Margin = new Thickness(0, 0, column == 2 ? 0 : 8, 0);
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
            foreach (TextBox box in new[] { _breakPadding, _sectionDepth, _sectionXOffset, _sectionYOffset, _dimOffset, _dimGap, _reserveRight, _reserveBottom, _sheetMargin })
            {
                if ((!AnyDetailSelected && box == _sectionDepth) ||
                    (box == _sectionXOffset && (_detailA.IsChecked != true || _autoSectionX.IsChecked == true)) ||
                    (box == _sectionYOffset && (_detailB.IsChecked != true || _autoSectionY.IsChecked == true))) continue;
                double value = ParseDouble(box.Text, double.NaN);
                if (double.IsNaN(value) || double.IsInfinity(value) ||
                    (box != _sectionXOffset && box != _sectionYOffset && value < 0))
                { MessageBox.Show(this, "Offset phải hữu hạn; khoảng cách dim và lề sheet không được âm.", "Thông số chưa hợp lệ"); box.Focus(); return false; }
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
        private void DrawRevitPreview(Canvas canvas)
        {
            canvas.Children.Clear();
            string kindMode = SelectedFootingKindMode();
            bool isPile = _previewHost != null && FootingDrawingLayerPolicy.IsPileCap(kindMode, IsPileCap(_previewHost));
            string pScale = string.IsNullOrWhiteSpace(_planScale.Text) ? "20" : _planScale.Text.Trim();
            string sScale = string.IsNullOrWhiteSpace(_sectionScale.Text) ? "20" : _sectionScale.Text.Trim();
            _revitScaleBadge.Text = _previewMode == "section" ? "1 : " + sScale : "1 : " + pScale;
            _revitCutBadge.Text = (_autoSectionX.IsChecked == true || _autoSectionY.IsChecked == true)
                ? "Tự căn qua hàng tim cọc" : "Offset tuyến cắt thủ công";

            if (_previewHost == null)
            {
                _hostSummary.Text = "Chưa chọn móng nào.";
                AddCanvasText(canvas, 20, 28, "Hãy tích chọn móng ở cột bên trái để xem bản vẽ giả lập Revit.", 13, Brush("#475569"));
                return;
            }

            BoundingBoxXYZ box = _previewHost.get_BoundingBox(null);
            if (box == null)
            {
                AddCanvasText(canvas, 20, 28, "Không đọc được hình học móng.", 13, Brush("#B91C1C"));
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
            _hostSummary.Text = mark + "\n" + _previewHost.Name + "\n" + Mm(w) + " × " + Mm(h) + " × " + Mm(d) + " mm\nĐang chọn: " + CheckedFootings.Count + " móng";

            List<XYZ> pileLocals = isPile ? GetCachedPileLocals(_previewHost, local) : new List<XYZ>();
            Element foundTag = Selected(_foundationTag);
            MultiReferenceAnnotationType mraType = Selected(_rebarTag) as MultiReferenceAnnotationType;
            Element mraChild = mraType == null ? null : _doc.GetElement(mraType.TagTypeId);
            FoundationTagPreviewShape foundShape = FootingDrawingTagPreviewStyle.DetectFoundationTag(FamilyName(foundTag), TypeName(foundTag));
            RebarMultiTagPreviewKind rebarKind = FootingDrawingTagPreviewStyle.DetectRebarMultiTag(mraType?.Name, FamilyName(mraChild), TypeName(mraChild));

            if (_previewMode == "plan")
            {
                _previewSubtitle.Text = "Mặt bằng " + mark + " (giả lập ViewPlan Revit 1:" + pScale + ")";
                double scalePx = 225.0 / Math.Max(w, h);
                AddCanvasText(canvas, 14, 10, "MẶT BẰNG THÉP LỚP DƯỚI - " + mark + "  (1:" + pScale + ")", 11.5, Brush("#475569"), true);
                DrawPlanGraphic(canvas, _previewHost, box, local, w, h, cxLocal, cyLocal, pileLocals, 295, 228, scalePx,
                    isPile, false, false, mark, foundShape, rebarKind);
                AddCanvasText(canvas, 14, 434, "Crop +" + _cropMargin.Text + " mm • " +
                    (_dimensions.IsChecked == true ? (_fourSides.IsChecked == true ? "Dim 2 lớp × 4 cạnh" : "Dim tổng thể") : "Tắt Dim") +
                    " • Tag nhận diện từ project", 11, Brush("#0369A1"));
            }
            else if (_previewMode == "section")
            {
                _previewSubtitle.Text = "Mặt cắt A–A " + mark + " (giả lập Detail View Revit 1:" + sScale + ")";
                double scalePx = 250.0 / Math.Max(w, d * 2.2);
                AddCanvasText(canvas, 14, 10, "MẶT CẮT A-A - " + mark + "  (1:" + sScale + ", đáy +" + _cropBottomMargin.Text + " mm)", 11.5, Brush("#475569"), true);
                DrawSectionGraphic(canvas, w, d, pileLocals, cxLocal, 290, 210, scalePx, isPile, false, rebarKind);
                AddCanvasText(canvas, 14, 434, "Giữ vùng đáy +" + _cropBottomMargin.Text + " mm khi Update • " +
                    (_pileSection2D.IsChecked == true && isPile ? "Đặt Cọc 2D đúng tim thực" : "Không dùng Cọc 2D"), 11, Brush("#0369A1"));
            }
            else
            {
                string sheetNum = (string.IsNullOrWhiteSpace(_sheetPrefix.Text) ? (isPile ? "KSMC-" : "KSMD-") : _sheetPrefix.Text.Trim()) + _previewHost.Id.Value;
                string sheetTitle = (string.IsNullOrWhiteSpace(_sheetName.Text) ? (isPile ? "Đài cọc - {Mark}" : "Móng đơn - {Mark}") : _sheetName.Text.Trim()).Replace("{Mark}", mark);
                _previewSubtitle.Text = "Sheet " + sheetNum + " — " + sheetTitle + " (giả lập A3 Revit)";

                // Sheet outer + inner border + right Title Block strip
                AddRect(canvas, 10, 10, 620, 435, Brushes.White, Brush("#0F172A"), 1.6);
                AddRect(canvas, 16, 16, 608, 423, Brushes.Transparent, Brush("#334155"), 0.7);
                AddRect(canvas, 530, 16, 94, 423, Brush("#F8FAFC"), Brush("#0F172A"), 1.1);
                DrawLine(canvas, 530, 310, 624, 310, Brush("#0F172A"), false);
                DrawLine(canvas, 530, 370, 624, 370, Brush("#0F172A"), false);
                DrawLine(canvas, 530, 408, 624, 408, Brush("#0F172A"), false);
                AddCanvasText(canvas, 545, 32, "KSTRUCT", 11.5, Brush("#0369A1"), true);
                AddCanvasText(canvas, 548, 48, "REVIT 2024", 8.5, Brush("#64748B"));
                AddCanvasText(canvas, 544, 318, "TÊN BẢN VẼ", 8, Brush("#64748B"));
                AddCanvasText(canvas, 536, 334, sheetTitle.Length > 15 ? sheetTitle.Substring(0, 15) : sheetTitle, 8.5, Brush("#0F172A"), true);
                AddCanvasText(canvas, 554, 376, "TỶ LỆ", 8, Brush("#64748B"));
                AddCanvasText(canvas, 542, 390, "1:" + pScale + " / 1:" + sScale, 8.5, Brush("#0F172A"), true);
                AddCanvasText(canvas, 540, 416, sheetNum, 9.5, Brush("#0F172A"), true);

                var views = new List<Tuple<string, string, string>> { Tuple.Create("MB THÉP DƯỚI - " + mark, pScale, "planBot") };
                if (isPile) views.Add(Tuple.Create("MB THÉP TRÊN - " + mark, pScale, "planTop"));
                if (_detailA.IsChecked == true) views.Add(Tuple.Create("MẶT CẮT A-A - " + mark, sScale, "secA"));
                if (_detailB.IsChecked == true) views.Add(Tuple.Create("MẶT CẮT B-B - " + mark, sScale, "secB"));

                var slots = new[] { new Point(145, 112), new Point(395, 112), new Point(145, 318), new Point(395, 318) };
                double sPlan = 95.0 / Math.Max(w, h);
                double sSec = 105.0 / Math.Max(w, d * 2.2);
                for (int i = 0; i < views.Count && i < slots.Length; i++)
                {
                    Point slot = slots[i];
                    if (views[i].Item3 == "planBot")
                        DrawPlanGraphic(canvas, _previewHost, box, local, w, h, cxLocal, cyLocal, pileLocals, slot.X, slot.Y - 6, sPlan,
                            isPile, false, true, mark, foundShape, rebarKind);
                    else if (views[i].Item3 == "planTop")
                        DrawPlanGraphic(canvas, _previewHost, box, local, w, h, cxLocal, cyLocal, pileLocals, slot.X, slot.Y - 6, sPlan,
                            isPile, true, true, mark, foundShape, rebarKind);
                    else
                        DrawSectionGraphic(canvas, w, d, pileLocals, cxLocal, slot.X, slot.Y - 12, sSec, isPile, true, rebarKind);

                    DrawViewportTitleRef(canvas, slot.X - 76, slot.Y + 72, i + 1, views[i].Item1, views[i].Item2);
                }
            }

            _status.Text = "Đã chọn " + CheckedFootings.Count + " móng • " + (isPile ? "Đài cọc (BOT + TOP)" : "Móng đơn (BOT)") +
                " • Tỷ lệ 1:" + pScale + " / 1:" + sScale + " • Hủy không đổi mô hình.";
        }

        private void DrawPlanGraphic(Canvas canvas, FamilyInstance host, BoundingBoxXYZ box, Transform local,
            double w, double h, double cxLocal, double cyLocal, List<XYZ> pileLocals,
            double cx, double cy, double scalePx, bool isPile, bool topLayer, bool compact,
            string mark, FoundationTagPreviewShape foundShape, RebarMultiTagPreviewKind rebarKind)
        {
            double pw = w * scalePx, ph = h * scalePx;
            double left = cx - pw / 2, top = cy - ph / 2;
            double cropPad = compact ? 6 : 12;

            // Revit Crop Box (blue dashed)
            var cropRect = AddRect(canvas, left - cropPad, top - cropPad, pw + 2 * cropPad, ph + 2 * cropPad, Brushes.Transparent, Brush("#2563EB"), 0.85);
            cropRect.StrokeDashArray = new DoubleCollection { 4, 2 };

            // Beam Breakline indicator when enabled
            if (_beamBreaks.IsChecked == true)
            {
                double bw = Math.Max(12, UnitUtils.ConvertToInternalUnits(300, UnitTypeId.Millimeters) * scalePx);
                double ext = compact ? 8 : 18;
                AddRect(canvas, left - cropPad - ext, cy - bw / 2, cropPad + ext, bw, Brush("#F1F5F9"), Brush("#475569"), 0.9);
                double bx = left - cropPad;
                var zigzag = new WpfPolyline
                {
                    Stroke = Brush("#0F172A"),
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
            AddRect(canvas, left, top, pw, ph, Brush("#F8FAFC"), Brush("#0F172A"), 1.6);

            // Real piles from model (read-only)
            if (isPile && pileLocals.Count > 0)
            {
                double pr = Math.Max(4, UnitUtils.ConvertToInternalUnits(200, UnitTypeId.Millimeters) * scalePx);
                foreach (XYZ p in pileLocals)
                {
                    double x = cx + (p.X - cxLocal) * scalePx;
                    double y = cy - (p.Y - cyLocal) * scalePx;
                    var circle = new WpfEllipse { Width = pr * 2, Height = pr * 2, Stroke = Brush("#475569"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 2 } };
                    Canvas.SetLeft(circle, x - pr); Canvas.SetTop(circle, y - pr);
                    canvas.Children.Add(circle);
                    DrawLine(canvas, x - pr - 3, y, x + pr + 3, y, Brush("#64748B"), true);
                    DrawLine(canvas, x, y - pr - 3, x, y + pr + 3, Brush("#64748B"), true);
                }
            }

            // Real rebars from model
            Brush barBrush = topLayer ? Brush("#1D4ED8") : Brush("#B91C1C");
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

            // Center column symbol
            double colW = Math.Max(10, UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters) * scalePx);
            AddRect(canvas, cx - colW / 2, cy - colW / 2, colW, colW, Brush("#E2E8F0"), Brush("#0F172A"), 1.2);

            // Section cut lines A-A and B-B (respects AutoAlignSectionX/YToPiles!)
            double offsetXFt = _autoSectionX.IsChecked == true
                ? (pileLocals.Count > 0 ? pileLocals[0].Y - cyLocal : 0)
                : UnitUtils.ConvertToInternalUnits(ParseDouble(_sectionXOffset.Text, 0), UnitTypeId.Millimeters);
            double offsetYFt = _autoSectionY.IsChecked == true
                ? (pileLocals.Count > 0 ? pileLocals[0].X - cxLocal : 0)
                : UnitUtils.ConvertToInternalUnits(ParseDouble(_sectionYOffset.Text, 0), UnitTypeId.Millimeters);

            if (_detailA.IsChecked == true)
            {
                double cutY = Math.Max(top + 6, Math.Min(top + ph - 6, cy - offsetXFt * scalePx));
                double lx1 = left - (compact ? 14 : 24), lx2 = left + pw + (compact ? 14 : 24);
                DrawLine(canvas, lx1, cutY, lx2, cutY, Brush("#0284C7"), true);
                DrawSectionHead(canvas, lx1, cutY, "A", compact);
                DrawSectionHead(canvas, lx2, cutY, "A", compact);
            }
            if (_detailB.IsChecked == true)
            {
                double cutX = Math.Max(left + 6, Math.Min(left + pw - 6, cx + offsetYFt * scalePx));
                double ly1 = top - (compact ? 14 : 24), ly2 = top + ph + (compact ? 14 : 24);
                DrawLine(canvas, cutX, ly1, cutX, ly2, Brush("#0284C7"), true);
                DrawSectionHead(canvas, cutX, ly1, "B", compact);
                DrawSectionHead(canvas, cutX, ly2, "B", compact);
            }

            // Revit 45-deg tick dimensions
            if (_dimensions.IsChecked == true)
            {
                double dimOff = compact ? 15 : 32;
                DrawRevitDimH(canvas, left, left + pw, top - dimOff, Mm(w), compact);
                DrawRevitDimV(canvas, left - dimOff, top, top + ph, Mm(h), compact);
                if (!compact && _fourSides.IsChecked == true)
                {
                    DrawRevitDimH(canvas, left, left + pw, top + ph + dimOff, Mm(w), false);
                    DrawRevitDimV(canvas, left + pw + dimOff, top, top + ph, Mm(h), false);
                }
            }

            // Read-only project Tag Families rendering
            if (_tags.IsChecked == true)
            {
                if (foundShape != FoundationTagPreviewShape.None)
                    DrawFoundationTagGraphic(canvas, cx, cy, mark, foundShape, compact);
                if (rebarKind != RebarMultiTagPreviewKind.None)
                {
                    double mraY = top + ph - (compact ? 12 : 20);
                    DrawMultiRebarTagGraphic(canvas, left + 8, left + pw - 8, mraY, barBrush, rebarKind, topLayer, compact);
                }
            }
        }

        private void DrawSectionGraphic(Canvas canvas, double w, double d, List<XYZ> pileLocals, double cxLocal,
            double cx, double cy, double scalePx, bool isPile, bool compact, RebarMultiTagPreviewKind rebarKind)
        {
            double pw = w * scalePx, pd = d * scalePx;
            double left = cx - pw / 2, top = cy - pd * 0.5;
            double bottomMm = Math.Max(0, ParseDouble(_cropBottomMargin.Text, 500));
            double botExt = isPile ? Math.Min(compact ? 34 : 70, Math.Max(18, UnitUtils.ConvertToInternalUnits(bottomMm, UnitTypeId.Millimeters) * scalePx * 0.85)) : 14;
            double pad = compact ? 6 : 12;

            var cropRect = AddRect(canvas, left - pad, top - (compact ? 20 : 40), pw + 2 * pad, pd + botExt + (compact ? 26 : 50), Brushes.Transparent, Brush("#2563EB"), 0.85);
            cropRect.StrokeDashArray = new DoubleCollection { 4, 2 };

            // Column neck
            double colW = Math.Max(12, UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters) * scalePx);
            double colH = compact ? 18 : 34;
            AddRect(canvas, cx - colW / 2, top - colH, colW, colH, Brush("#F1F5F9"), Brush("#0F172A"), 1.3);

            // Piles below cap
            if (isPile)
            {
                double pileW = Math.Max(10, UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters) * scalePx);
                var xs = pileLocals.Count > 0
                    ? pileLocals.Select(p => cx + (p.X - cxLocal) * scalePx).Distinct().Take(3).ToList()
                    : new List<double> { cx - pw * 0.28, cx + pw * 0.28 };
                bool pile2D = _pileSection2D.IsChecked == true;
                foreach (double px in xs)
                {
                    double embed = Math.Max(4, UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters) * scalePx);
                    AddRect(canvas, px - pileW / 2, top + pd - embed, pileW, embed + botExt,
                        pile2D ? Brush("#E0F2FE") : Brush("#F8FAFC"), Brush("#0F172A"), 1.2);
                    DrawLine(canvas, px, top + pd - embed - 5, px, top + pd + botExt + 4, Brush("#64748B"), true);
                }
            }

            // Lean concrete + footing body
            AddRect(canvas, left - 4, top + pd, pw + 8, Math.Max(4, pd * 0.12), Brush("#CBD5E1"), Brush("#64748B"), 0.8);
            AddRect(canvas, left, top, pw, pd, Brush("#F8FAFC"), Brush("#0F172A"), 1.6);

            // Bottom & Top rebars
            double cover = Math.Max(4, pd * 0.12);
            var botBar = new WpfPolyline
            {
                Stroke = Brush("#B91C1C"),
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
                    Stroke = Brush("#1D4ED8"),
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
                DrawRevitDimH(canvas, left, left + pw, top - colH - 16, Mm(w), false);
                DrawRevitDimV(canvas, left - 28, top, top + pd, Mm(d), false);
            }
            if (_tags.IsChecked == true && !compact && rebarKind != RebarMultiTagPreviewKind.None)
            {
                AddCanvasText(canvas, left + pw + 18, top + pd - cover - 6, "BOT (" + FootingDrawingTagPreviewStyle.DescribeRebarKind(rebarKind) + ")", 9.5, Brush("#B91C1C"), true);
                if (isPile) AddCanvasText(canvas, left + pw + 18, top + cover - 4, "TOP (" + FootingDrawingTagPreviewStyle.DescribeRebarKind(rebarKind) + ")", 9.5, Brush("#1D4ED8"), true);
            }
        }

        private static void DrawFoundationTagGraphic(Canvas canvas, double x, double y, string text, FoundationTagPreviewShape shape, bool compact)
        {
            double fs = compact ? 8 : 10;
            if (shape == FoundationTagPreviewShape.Circle)
            {
                double r = compact ? 9 : 13;
                var c = new WpfEllipse { Width = r * 2, Height = r * 2, Fill = Brushes.White, Stroke = Brush("#0F172A"), StrokeThickness = 1.1 };
                Canvas.SetLeft(c, x - r); Canvas.SetTop(c, y - r); canvas.Children.Add(c);
                AddCanvasText(canvas, x - r + 4, y - fs * 0.65, text, fs, Brush("#0F172A"), true);
            }
            else if (shape == FoundationTagPreviewShape.Leader)
            {
                double lx = x + (compact ? 16 : 26), ly = y - (compact ? 14 : 22);
                var poly = new WpfPolyline { Stroke = Brush("#0F172A"), StrokeThickness = 0.9, Points = new PointCollection { new Point(x, y), new Point(lx, ly), new Point(lx + 28, ly) } };
                canvas.Children.Add(poly);
                AddCanvasText(canvas, lx + 2, ly - fs - 3, text, fs, Brush("#0F172A"), true);
            }
            else if (shape == FoundationTagPreviewShape.Plain)
            {
                AddCanvasText(canvas, x - 12, y - fs * 0.65, text, fs + 1, Brush("#0F172A"), true);
            }
            else
            {
                double w = compact ? 26 : 38, h = compact ? 13 : 17;
                AddRect(canvas, x - w / 2, y - h / 2, w, h, Brushes.White, Brush("#0F172A"), 1.1);
                AddCanvasText(canvas, x - w / 2 + 5, y - h / 2 + 1, text, fs, Brush("#0F172A"), true);
            }
        }

        private static void DrawMultiRebarTagGraphic(Canvas canvas, double x1, double x2, double y, Brush brush,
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
                var c = new WpfEllipse { Width = compact ? 10 : 14, Height = compact ? 10 : 14, Fill = Brushes.White, Stroke = brush, StrokeThickness = 1 };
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

        private static void DrawSectionHead(Canvas canvas, double x, double y, string letter, bool compact)
        {
            double r = compact ? 5.5 : 8;
            var circle = new WpfEllipse { Width = r * 2, Height = r * 2, Fill = Brushes.White, Stroke = Brush("#0284C7"), StrokeThickness = 1.2 };
            Canvas.SetLeft(circle, x - r); Canvas.SetTop(circle, y - r); canvas.Children.Add(circle);
            AddCanvasText(canvas, x - (compact ? 2.5 : 3.5), y - (compact ? 5.5 : 7), letter, compact ? 7.5 : 10, Brush("#0369A1"), true);
        }

        private static void DrawRevitDimH(Canvas canvas, double x1, double x2, double y, string label, bool compact)
        {
            double tick = compact ? 2.5 : 4;
            DrawThinLine(canvas, x1 - 4, y, x2 + 4, y, Brush("#1E293B"), 0.8);
            DrawThinLine(canvas, x1 - tick, y + tick, x1 + tick, y - tick, Brush("#1E293B"), 1.3);
            DrawThinLine(canvas, x2 - tick, y + tick, x2 + tick, y - tick, Brush("#1E293B"), 1.3);
            AddCanvasText(canvas, (x1 + x2) * 0.5 - 14, y - (compact ? 11 : 14), label, compact ? 8 : 10.5, Brush("#0F172A"), true);
        }

        private static void DrawRevitDimV(Canvas canvas, double x, double y1, double y2, string label, bool compact)
        {
            double tick = compact ? 2.5 : 4;
            DrawThinLine(canvas, x, y1 - 4, x, y2 + 4, Brush("#1E293B"), 0.8);
            DrawThinLine(canvas, x - tick, y1 + tick, x + tick, y1 - tick, Brush("#1E293B"), 1.3);
            DrawThinLine(canvas, x - tick, y2 + tick, x + tick, y2 - tick, Brush("#1E293B"), 1.3);
            AddCanvasText(canvas, x - (compact ? 24 : 32), (y1 + y2) * 0.5 - 6, label, compact ? 8 : 10.5, Brush("#0F172A"), true);
        }

        private static void DrawViewportTitleRef(Canvas canvas, double x, double y, int num, string title, string scale)
        {
            var c = new WpfEllipse { Width = 14, Height = 14, Fill = Brushes.White, Stroke = Brush("#0F172A"), StrokeThickness = 1 };
            Canvas.SetLeft(c, x - 7); Canvas.SetTop(c, y - 7); canvas.Children.Add(c);
            AddCanvasText(canvas, x - 3, y - 6, num.ToString(), 8.5, Brush("#0F172A"), true);
            DrawThinLine(canvas, x + 9, y, x + 150, y, Brush("#0F172A"), 0.9);
            AddCanvasText(canvas, x + 12, y - 11, title, 8, Brush("#0F172A"), true);
            AddCanvasText(canvas, x + 12, y + 1, "Tỷ lệ 1 : " + scale, 7.5, Brush("#475569"));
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
