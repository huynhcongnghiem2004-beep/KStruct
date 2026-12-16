using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using WpfControl = System.Windows.Controls.Control;
using MediaColor = System.Windows.Media.Color;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal sealed class FootingDrawingConfiguration
    {
        internal FootingDrawingProfile Profile { get; set; }
        internal ViewFamilyType PlanType { get; set; }
        internal ViewFamilyType DetailType { get; set; }
        internal FamilySymbol TitleBlock { get; set; }
        internal View PlanTemplate { get; set; }
        internal View SectionTemplate { get; set; }
        internal RebarBendingDetailType PlanBendingDetailType { get; set; }
        internal MultiReferenceAnnotationType RebarMultiTagType { get; set; }
        internal ElementType RebarTagType { get; set; }
        internal ElementType FoundationTagType { get; set; }
        internal DimensionType DimensionType { get; set; }
        internal ViewSheet ExistingSheet { get; set; }
        internal ViewPlan SourcePlan { get; set; }
        internal IList<FamilyInstance> SelectedFootings { get; set; }
    }

    internal sealed partial class FootingDrawingSettingsWindow : Window
    {
        private sealed class Item
        {
            internal string Text { get; set; }
            internal Element Element { get; set; }
            public override string ToString() => Text;
        }

        private readonly Document _doc;
        private readonly ViewPlan _parent;
        private bool _initializingWindow = true;
        private string _pendingMissingMessage;
        private bool _missingHooked;
        private readonly ComboBox _profiles = new ComboBox { MinWidth = 260 };
        private readonly ComboBox _planType = new ComboBox { MinWidth = 260 };
        private readonly ComboBox _detailType = new ComboBox { MinWidth = 260 };
        private readonly ComboBox _titleBlock = new ComboBox { MinWidth = 260 };
        private readonly ComboBox _planTemplate = new ComboBox { MinWidth = 150 };
        private readonly ComboBox _sectionTemplate = new ComboBox { MinWidth = 260 };
        private readonly CheckBox _usePlanBendingDetail = new CheckBox
            { Content = "Mặt bằng sử dụng Bending Detail Revit 2024 (ẩn Rebar 3D, gắn Rebar Tag sát bên)", IsChecked = true };
        private readonly ComboBox _bendingDetailType = new ComboBox { MinWidth = 260 };
        private readonly CheckBox _bendingDetailShowDims = new CheckBox
            { Content = "Hiện kích thước từng đoạn uốn (khi dùng Type tự tạo)", IsChecked = false };
        private readonly CheckBox _usePlanDetail = new CheckBox { Content = "Mặt bằng sử dụng Detail Component Family 2D (ẩn Rebar thật)", IsChecked = false };
        private readonly ComboBox _planTopDetail = new ComboBox { MinWidth = 260 };
        private readonly ComboBox _planBotDetail = new ComboBox { MinWidth = 260 };
        private readonly CheckBox _pileSection2D = new CheckBox
            { Content = "Đặt Detail Component Cọc 2D tại vị trí cọc thật trên Detail-X / Detail-Y" };
        private readonly ComboBox _pileSectionFamily = new ComboBox { MinWidth = 260 };
        private readonly TextBox _pileDiameterParameter = new TextBox { Text = "" };
        private readonly TextBox _pileFamilyFilter = new TextBox { Text = "cọc,coc,pile" };
        private readonly CheckBox _pileOriginConfirmed = new CheckBox
            { Content = "Đã kiểm tra tim nét vẽ tại gốc Family 2D trong Family Editor", IsChecked = false };
        private readonly CheckBox _planSizeConfirmed = new CheckBox { Content = "Tôi đã kiểm tra ánh xạ với Family Types (bắt buộc)", IsChecked = false };
        private readonly TextBox _planCoverMm = new TextBox { Text = "50" };
        private readonly CheckBox _alignRebarCover = new CheckBox
            { Content = "Căn thép 2D theo lớp bảo vệ móng và tim thanh (L/W = B/H trừ 2 × (C + Ø/2))", IsChecked = true };
        private readonly CheckBox _readHostCover = new CheckBox
            { Content = "Ưu tiên Rebar Cover - Other Faces của móng thật", IsChecked = true };
        private readonly TextBox[] _planExpressions = new [] {
            new TextBox { Text = "B" }, new TextBox { Text = "H" },
            new TextBox { Text = "KEEP" }, new TextBox { Text = "KEEP" },
            new TextBox { Text = "KEEP" }, new TextBox { Text = "KEEP" },
            new TextBox { Text = "KEEP" }, new TextBox { Text = "KEEP" }
        };
        private readonly ComboBox _rebarTag = new ComboBox { MinWidth = 260 };
        private readonly ComboBox _foundationTag = new ComboBox { MinWidth = 260 };
        private readonly ComboBox _dimension = new ComboBox { MinWidth = 150 };
        private Canvas _revitCanvas;
        private readonly ComboBox _existingSheet = new ComboBox { MinWidth = 260 };
        private readonly CheckBox _topLayer = new CheckBox { Content = "Tạo chế độ xem chi tiết trên cùng", IsChecked = true, Margin = new Thickness(4) };
        private readonly CheckBox _bottomLayer = new CheckBox { Content = "Tạo chế độ xem chi tiết dưới cùng", IsChecked = true, Margin = new Thickness(4) };
        private readonly CheckBox _callouts = new CheckBox { Content = "Tạo callout mặt bằng", IsChecked = true };
        private readonly CheckBox _planRing = new CheckBox { Content = "Mặt bằng thép Vòng", IsChecked = true };
        private readonly CheckBox _detailA = new CheckBox { Content = "Detail A–A", IsChecked = true };
        private readonly CheckBox _detailB = new CheckBox { Content = "Detail B–B", IsChecked = true };
        private bool AnyDetailSelected => _detailA.IsChecked == true || _detailB.IsChecked == true;
        private readonly CheckBox _dimensions = new CheckBox { Content = "Tạo kích thước host", IsChecked = true };
        private readonly CheckBox _tags = new CheckBox { Content = "Gắn tag móng và Rebar", IsChecked = true };
        private readonly ComboBox _footingKind = new ComboBox { MinWidth = 260 };
        private readonly CheckBox _noteBot = new CheckBox { Content = "Ghi chú nhóm thép BOT", IsChecked = true };
        private readonly CheckBox _noteTop = new CheckBox { Content = "Ghi chú nhóm thép TOP (móng cọc)", IsChecked = true };
        private readonly CheckBox _newSheet = new CheckBox { Content = "Tạo sheet mới cho từng móng", IsChecked = true };
        private readonly TextBox _planScale = new TextBox { Text = "25", MinWidth = 90 };
        private readonly TextBox _sectionScale = new TextBox { Text = "25", MinWidth = 90 };
        private readonly TextBox _cropMargin = new TextBox { Text = "6", MinWidth = 90 };
        private readonly TextBox _cropBottomMargin = new TextBox { Text = "500", MinWidth = 90 };
        private readonly TextBox _sheetPrefix = new TextBox { Text = "KSMD-", MinWidth = 240 };
        private readonly TextBox _sheetName = new TextBox { Text = "Móng đơn - {Mark}", MinWidth = 240 };
        private readonly TextBox _viewName = new TextBox { Text = FootingDrawingViewNameFormatter.DefaultPattern, MinWidth = 240 };
        private readonly TextBox _profileName = new TextBox { MinWidth = 180 };

        private readonly ComboBox _themeSelector = new ComboBox { Width = 78, MinWidth = 0, ToolTip = "Chuyển giao diện Sáng / Tối" };
        private bool _isDarkTheme;
        private bool _initializingTheme;

        internal FootingDrawingConfiguration Configuration { get; private set; }

        private static bool IsPileCap(FamilyInstance fi) =>
            FootingDrawingBuilder.IsPileCapForPolicy(fi);

        internal FootingDrawingSettingsWindow(Document doc, IntPtr owner, ViewPlan parent, IList<FamilyInstance> footings = null)
        {
            _doc = doc;
            _parent = parent;
            _callouts.IsChecked = parent != null;
            _callouts.IsEnabled = parent != null;
            Title = "KStruct - Tạo hồ sơ móng cọc & móng đơn";
            Width = Math.Min(1080, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(680, SystemParameters.WorkArea.Height - 40);
            MinWidth = 860;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResize;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;
            SetResourceReference(BackgroundProperty, "ThemeWindow");
            SetResourceReference(ForegroundProperty, "ThemeText");
            _isDarkTheme = FootingDrawingTheme.LoadIsDark();
            ApplyTheme();
            if (owner != IntPtr.Zero) new WindowInteropHelper(this).Owner = owner;

            PopulatePlanTypes();
            Populate(_detailType, new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .Where(x => x.ViewFamily == ViewFamily.Detail).Select(x => new Item { Text = x.Name, Element = x }), null);
            Populate(_titleBlock, new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                .Select(x => new Item { Text = x.FamilyName + " : " + x.Name, Element = x }), null);
            PopulatePlanTemplates();
            Populate(_sectionTemplate, Templates(doc)
                .Where(x => FootingDrawingVisibility.IsDetailTemplateType(x.ViewType))
                .Select(x => new Item { Text = x.Name + " | " + x.ViewType, Element = x }), null, true);
            var detailItems = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>().OrderBy(x => x.FamilyName).ThenBy(x => x.Name).ToList();
            var viewBasedDetailItems = detailItems
                .Where(x => x.Family != null && x.Family.FamilyPlacementType == FamilyPlacementType.ViewBased)
                .ToList();
            Populate(_planTopDetail, viewBasedDetailItems.Select(x => new Item { Text = x.FamilyName + " : " + x.Name, Element = x }), null, true);
            Populate(_planBotDetail, viewBasedDetailItems.Select(x => new Item { Text = x.FamilyName + " : " + x.Name, Element = x }), null, true);
            Populate(_pileSectionFamily, viewBasedDetailItems
                .Select(x => new Item { Text = x.FamilyName + " : " + x.Name, Element = x }), null, true);
            _pileSectionFamily.SelectedItem = _pileSectionFamily.Items.Cast<Item>()
                .FirstOrDefault(x => x.Element is FamilySymbol fs &&
                    fs.FamilyName.Equals("BS_FM_Detail Cọc 2D", StringComparison.OrdinalIgnoreCase))
                ?? (_pileSectionFamily.Items.Count > 0 ? _pileSectionFamily.Items[0] : null);
            var preferred = viewBasedDetailItems.Where(x => x.FamilyName == "BS_FM_Detail Rebar 2D Top & Bot").ToList();
            _planTopDetail.SelectedItem = _planTopDetail.Items.Cast<Item>().FirstOrDefault(x => x.Element?.Id == preferred.FirstOrDefault(y => y.Name == "2D-Top")?.Id)
                ?? (_planTopDetail.Items.Count > 0 ? _planTopDetail.Items[0] : null);
            _planBotDetail.SelectedItem = _planBotDetail.Items.Cast<Item>().FirstOrDefault(x => x.Element?.Id == preferred.FirstOrDefault(y => y.Name == "2D-Bot")?.Id)
                ?? (_planBotDetail.Items.Count > 0 ? _planBotDetail.Items[0] : null);
            var availableBendingTypes = FootingPlanBendingDetailBuilder.AvailableTypes(doc);
            Populate(_bendingDetailType, availableBendingTypes
                .Select(x => new Item { Text = x.Name, Element = x }), null, true);
            if (_bendingDetailType.Items.Count > 0 && _bendingDetailType.Items[0] is Item firstBd && firstBd.Element == null)
                firstBd.Text = "(Tự tạo chuẩn KStruct)";
            if (availableBendingTypes.Count > 0 && _bendingDetailType.Items.Count > 1)
                _bendingDetailType.SelectedIndex = 1;
            _usePlanBendingDetail.Checked += (s, e) =>
            {
                if (_usePlanDetail.IsChecked == true) _usePlanDetail.IsChecked = false;
                RefreshPreviews();
            };
            _usePlanBendingDetail.Unchecked += (s, e) => RefreshPreviews();
            _bendingDetailType.SelectionChanged += (s, e) => RefreshPreviews();
            _usePlanDetail.Checked += (s, e) =>
            {
                if (_usePlanBendingDetail.IsChecked == true) _usePlanBendingDetail.IsChecked = false;
                RefreshPreviews();
            };
            _usePlanDetail.Unchecked += (s, e) => RefreshPreviews();
            _planTopDetail.IsEnabled = _planBotDetail.IsEnabled = false;
            // Only explicit user action or a saved opt-in profile may enable this feature.
            _pileSection2D.IsChecked = false;
            _pileSection2D.Checked += (s, e) => RefreshPreviews();
            _pileSection2D.Unchecked += (s, e) => RefreshPreviews();
            _pileSectionFamily.IsEnabled = _pileSection2D.IsChecked == true;
            var rebarTagItems = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_RebarTags)
                .WhereElementIsElementType().Cast<ElementType>()
                .OrderBy(x => x.FamilyName).ThenBy(x => x.Name)
                .Select(x => new Item { Text = x.FamilyName + " : " + x.Name, Element = x })
                .Concat(FootingDrawingRebarMultiTags.Types(doc)
                    .Select(x => new Item { Text = "[MultiTag] " + x.Name, Element = x }));
            Populate(_rebarTag, rebarTagItems, "A3_P_RT_DK&KC_MID", true);
            if (Selected(_rebarTag) == null) Populate(_rebarTag, rebarTagItems, "RT_MID", true);
            if (Selected(_rebarTag) == null && _rebarTag.Items.Count > 1) _rebarTag.SelectedIndex = 1;
            Populate(_foundationTag, new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_StructuralFoundationTags).WhereElementIsElementType().Cast<ElementType>()
                .Select(x => new Item { Text = x.FamilyName + " : " + x.Name, Element = x }), null, true);
            Populate(_dimension, new FilteredElementCollector(doc).OfClass(typeof(DimensionType)).Cast<DimensionType>().Where(x => x.StyleType == DimensionStyleType.Linear)
                .Select(x => new Item { Text = x.Name, Element = x }), "IR_ 2.0", true);
            Populate(_existingSheet, new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .Where(x => !x.IsPlaceholder).Select(x => new Item { Text = x.SheetNumber + " | " + x.Name, Element = x }), null, true);




            _footingKind.Items.Add(new KeyValuePair<string, string>("Auto", "Tự động (theo Family/Type)"));
            _footingKind.Items.Add(new KeyValuePair<string, string>("Isolated", "Móng đơn"));
            _footingKind.Items.Add(new KeyValuePair<string, string>("PileCap", "Đài cọc"));
            _footingKind.DisplayMemberPath = "Value";
            _footingKind.SelectedIndex = 0;
            _footingKind.SelectionChanged += (s, e) => { UpdateHostLabels(); RefreshPreviews(); };
            _existingSheet.SelectionChanged += (s, e) => { if (_existingSheet.SelectedItem is Item i && i.Element is ViewSheet) _newSheet.IsChecked = false; };
            _newSheet.Checked += (s, e) => RefreshPreviews();
            _newSheet.Unchecked += (s, e) => RefreshPreviews();
            _callouts.Checked += (s, e) => { PopulatePlanTypes(); PopulatePlanTemplates(); };
            _callouts.Unchecked += (s, e) => { PopulatePlanTypes(); PopulatePlanTemplates(); };
            foreach (CheckBox check in new[] { _topLayer, _bottomLayer, _planRing, _callouts, _detailA, _detailB, _dimensions, _tags })
            { check.Checked += (s, e) => RefreshPreviews(); check.Unchecked += (s, e) => RefreshPreviews(); }
            foreach (ComboBox combo in new[] { _planType, _detailType, _planTemplate, _sectionTemplate, _dimension, _rebarTag, _foundationTag })
                combo.SelectionChanged += (s, e) => RefreshPreviews();
            _planScale.TextChanged += (s, e) => RefreshPreviews();
            _sectionScale.TextChanged += (s, e) => RefreshPreviews();
            _cropMargin.TextChanged += (s, e) => RefreshPreviews();
            _cropBottomMargin.TextChanged += (s, e) => RefreshPreviews();

            Content = BuildMockupLayout(footings ?? new List<FamilyInstance>());
            RefreshProfiles();
            if (_planType.Items.Count > 0) _planType.SelectedIndex = 0;
            if (_detailType.Items.Count > 0) _detailType.SelectedIndex = 0;
            if (_titleBlock.Items.Count > 0) _titleBlock.SelectedIndex = 0;
            if (_dimension.Items.Count > 1) _dimension.SelectedIndex = 1;
            _dimensions.IsChecked = Selected(_dimension) != null;
            _tags.IsChecked = Selected(_rebarTag) != null || Selected(_foundationTag) != null;
            _existingSheet.IsEnabled = false;
            RestoreSession();
            _initializingWindow = false;
            RefreshPreviews();
        }

        private void PopulatePlanTypes()
        {
            string currentName = TypeName(Selected(_planType));
            _planType.Items.Clear();
            bool callout = _callouts.IsChecked == true;
            IEnumerable<ViewFamilyType> types = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .Where(x => callout
                    ? x.ViewFamily == ViewFamily.Detail
                    : (x.ViewFamily == ViewFamily.StructuralPlan || x.ViewFamily == ViewFamily.FloorPlan))
                .OrderBy(x => x.Name);
            Populate(_planType, types.Select(x => new Item { Text = x.Name + " | " + x.ViewFamily, Element = x }),
                callout ? null : "StructuralPlan");
            if (!string.IsNullOrWhiteSpace(currentName))
            {
                Item match = _planType.Items.Cast<Item>().FirstOrDefault(x => x.Element != null && x.Element.Name == currentName);
                if (match != null) _planType.SelectedItem = match;
            }
        }

        private void PopulatePlanTemplates()
        {
            string currentName = TypeName(Selected(_planTemplate));
            _planTemplate.Items.Clear();
            bool callout = _callouts.IsChecked == true;
            IEnumerable<View> templates = Templates(_doc)
                .Where(x => callout
                    ? FootingDrawingVisibility.IsDetailTemplateType(x.ViewType)
                    : FootingDrawingVisibility.IsPlanTemplateType(x.ViewType));
            Populate(_planTemplate, templates.Select(x => new Item { Text = x.Name + " | " + x.ViewType, Element = x }), null, true);
            if (!string.IsNullOrWhiteSpace(currentName))
            {
                Item match = _planTemplate.Items.Cast<Item>().FirstOrDefault(x => x.Element != null && x.Element.Name == currentName);
                if (match != null) _planTemplate.SelectedItem = match;
            }
        }

        private string SelectedFootingKindMode() =>
            _footingKind.SelectedItem is KeyValuePair<string, string> pair ? pair.Key : "Auto";

        private void SelectFootingKindMode(string mode)
        {
            string normalized = new[] { "Auto", "Isolated", "PileCap" }.Contains(mode) ? mode : "Auto";
            for (int i = 0; i < _footingKind.Items.Count; i++)
            {
                if (_footingKind.Items[i] is KeyValuePair<string, string> pair && pair.Key == normalized)
                {
                    _footingKind.SelectedIndex = i;
                    return;
                }
            }
            _footingKind.SelectedIndex = 0;
        }

        private void RefreshPreviews()
        {
            _autoSectionX.IsEnabled = _reverseX.IsEnabled = _detailA.IsChecked == true;
            _autoSectionY.IsEnabled = _reverseY.IsEnabled = _detailB.IsChecked == true;
            _sectionXOffset.IsEnabled = _detailA.IsChecked == true && _autoSectionX.IsChecked != true;
            _sectionYOffset.IsEnabled = _detailB.IsChecked == true && _autoSectionY.IsChecked != true;
            _detailType.IsEnabled = _sectionTemplate.IsEnabled = _sectionScale.IsEnabled = _sectionDepth.IsEnabled = AnyDetailSelected;
            string kindMode = SelectedFootingKindMode();
            bool detectedPile = _previewHost != null && IsPileCap(_previewHost);
            bool pile = FootingDrawingLayerPolicy.IsPileCap(kindMode, detectedPile);
            _bottomLayer.IsChecked = true;
            _topLayer.IsChecked = pile;
            _bottomLayer.IsEnabled = _topLayer.IsEnabled = false;
            _noteTop.IsEnabled = pile && _tags.IsChecked == true;
            _noteBot.IsEnabled = _tags.IsChecked == true;
            // Mixed selection may contain pile caps even when the preview host is isolated.
            _pileSection2D.IsEnabled = AnyDetailSelected && CheckedFootings.Any(host =>
                FootingDrawingLayerPolicy.IsPileCap(kindMode, IsPileCap(host)));
            SyncDependentPanels(pile);
            if (_revitCanvas == null) return;
            try { DrawRevitPreview(_revitCanvas); }
            catch (Exception ex) { _status.Text = "Không xem trước được móng: " + ex.Message; }
        }

        private static void DrawLine(Canvas canvas, double x1, double y1, double x2, double y2, Brush brush, bool dashed)
        {
            var line = new System.Windows.Shapes.Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = 1.4 };
            if (dashed) line.StrokeDashArray = new DoubleCollection { 3, 2 };
            canvas.Children.Add(line);
        }

        private void ApplyTheme()
        {
            FootingDrawingTheme.ApplyPalette(Resources, _isDarkTheme);
            FootingDrawingTheme.RegisterStyles(Resources);
        }

        private void ApplyThemeMode(bool dark, bool persist)
        {
            _isDarkTheme = dark;
            FootingDrawingTheme.ApplyPalette(Resources, dark);
            if (persist) FootingDrawingTheme.SaveIsDark(dark);
            UpdateModeButtonStyles();
            UpdateAdvancedToggleStyle();
            UpdatePreviewFrameTheme();
            if (_revitCanvas != null) RefreshPreviews();
        }

        private static SolidColorBrush Brush(string color) => FootingDrawingTheme.Brush(color);

        private static Border CreateCard(string title, string description, UIElement content)
        {
            var panel = new System.Windows.Controls.Grid();
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var heading = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.Bold };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            panel.Children.Add(heading);
            var note = new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 10) };
            note.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            System.Windows.Controls.Grid.SetRow(note, 1); panel.Children.Add(note);
            System.Windows.Controls.Grid.SetRow(content, 2); panel.Children.Add(content);
            var border = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(12), Child = panel };
            border.SetResourceReference(Border.BackgroundProperty, "ThemeCard");
            border.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            return border;
        }

        private static IEnumerable<View> Templates(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(x => x.IsTemplate).OrderBy(x => x.Name);
        private static void AddRow(System.Windows.Controls.Panel panel, string label, System.Windows.Controls.Control control)
        {
            var grid = new System.Windows.Controls.Grid { Margin = new Thickness(0, 3, 0, 5) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
            System.Windows.Controls.Grid.SetColumn(text, 0); System.Windows.Controls.Grid.SetColumn(control, 1); grid.Children.Add(text); grid.Children.Add(control); panel.Children.Add(grid);
        }
        private static void Populate(ComboBox box, IEnumerable<Item> items, string prefer, bool optional = false)
        {
            if (optional) box.Items.Add(new Item { Text = "(Không dùng)", Element = null });
            foreach (Item item in items) box.Items.Add(item);
            if (prefer != null)
            {
                Item match = box.Items.Cast<Item>().FirstOrDefault(x => x.Text.IndexOf(prefer, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match != null) box.SelectedItem = match;
            }
            if (box.SelectedIndex < 0 && box.Items.Count > 0) box.SelectedIndex = 0;
        }
        private static Element Selected(ComboBox box) => (box.SelectedItem as Item)?.Element;
        private static string TypeName(Element element) => element == null ? null : element.Name;
        private static string FamilyName(Element element) => element is FamilySymbol s ? s.FamilyName : element is ElementType t ? t.FamilyName : null;
        private static string SheetUniqueId(ComboBox box) => (Selected(box) as ViewSheet)?.UniqueId;

        private void RefreshProfiles(string selectName = null)
        {
            List<FootingDrawingProfile> items = FootingDrawingProfileStore.Load();
            _profiles.ItemsSource = items;
            _profiles.DisplayMemberPath = "Name";
            if (!string.IsNullOrWhiteSpace(selectName)) _profiles.SelectedItem = items.FirstOrDefault(x => x.Name == selectName);
            if (_profiles.SelectedIndex < 0 && items.Count > 0) _profiles.SelectedIndex = 0;
        }

        private void ShowThemedAuditDialog(string title, string report)
        {
            var output = new TextBox
            {
                Text = report,
                IsReadOnly = true,
                AcceptsReturn = true,
                AcceptsTab = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(10),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            var dialog = new Window
            {
                Title = title,
                Owner = this,
                Width = Math.Min(980, SystemParameters.WorkArea.Width - 60),
                Height = Math.Min(760, SystemParameters.WorkArea.Height - 60),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = output
            };
            FootingDrawingTheme.ApplyPalette(dialog.Resources, _isDarkTheme);
            FootingDrawingTheme.RegisterStyles(dialog.Resources);
            dialog.SetResourceReference(BackgroundProperty, "ThemeWindow");
            dialog.SetResourceReference(ForegroundProperty, "ThemeText");
            dialog.ShowDialog();
        }

        private void AuditPlanDetailFamily()
        {
            FamilySymbol symbol = Selected(_planTopDetail) as FamilySymbol ??
                                  Selected(_planBotDetail) as FamilySymbol;
            if (symbol == null)
            {
                MessageBox.Show(this, "Chọn một Detail Item TOP hoặc BOT trong project trước khi kiểm tra.",
                    "Thiếu Family"); return;
            }
            try
            {
                string report = FootingPlanFamilyAudit.Inspect(_doc, symbol);
                ShowThemedAuditDialog("KStruct - Kiểm tra công thức Family mặt bằng 2D (chỉ đọc)", report);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Không kiểm tra được Family: " + ex.Message +
                    "\nHãy mở Family trong Revit 2024 để kiểm tra trực tiếp.",
                    "Kiểm tra Family", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void AuditPileFamily()
        {
            FamilySymbol symbol = Selected(_pileSectionFamily) as FamilySymbol;
            if (symbol == null)
            { MessageBox.Show(this, "Chưa chọn Family Cọc 2D.", "Kiểm tra Family"); return; }
            try
            {
                string report = FootingPlanFamilyAudit.InspectPile(_doc, symbol);
                ShowThemedAuditDialog("KStruct - Kiểm tra Family Cọc 2D (chỉ đọc)", report);
            }
            catch (Exception ex)
            { MessageBox.Show(this, "Không thể đọc Family Cọc 2D: " + ex.Message,
                "Kiểm tra Family", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private FootingDrawingProfile ReadProfile(string name = null) => new FootingDrawingProfile
        {
            Name = name ?? string.Empty,
            PlanTypeName = TypeName(Selected(_planType)), DetailTypeName = TypeName(Selected(_detailType)),
            TitleBlockFamily = FamilyName(Selected(_titleBlock)), TitleBlockType = TypeName(Selected(_titleBlock)),
            PlanTemplateName = TypeName(Selected(_planTemplate)), SectionTemplateName = TypeName(Selected(_sectionTemplate)),
            UsePlanBendingDetails = _usePlanBendingDetail.IsChecked == true,
            BendingDetailTypeUniqueId = Selected(_bendingDetailType)?.UniqueId,
            BendingDetailTypeName = TypeName(Selected(_bendingDetailType)),
            BendingDetailShowSegmentLengths = _bendingDetailShowDims.IsChecked == true,
            UsePlanDetailComponents = _usePlanDetail.IsChecked == true && _usePlanBendingDetail.IsChecked != true,
            PlanDetailSizingConfirmed = _planSizeConfirmed.IsChecked == true,
            PlanDetailCoverMm = ParseDouble(_planCoverMm.Text, -1),
            PlanDetailAlignToCover = _alignRebarCover.IsChecked == true,
            PlanDetailReadHostCover = _readHostCover.IsChecked == true,
            PlanDetailLExpression = _planExpressions[0].Text, PlanDetailWExpression = _planExpressions[1].Text,
            PlanDetailL1Expression = _planExpressions[2].Text, PlanDetailL2Expression = _planExpressions[3].Text,
            PlanDetailX1Expression = _planExpressions[4].Text, PlanDetailX2Expression = _planExpressions[5].Text,
            PlanDetailY1Expression = _planExpressions[6].Text, PlanDetailY2Expression = _planExpressions[7].Text,
            PlanTopDetailTypeUniqueId = Selected(_planTopDetail)?.UniqueId,
            PlanBotDetailTypeUniqueId = Selected(_planBotDetail)?.UniqueId,
            CreatePileSectionSymbols = _pileSection2D.IsChecked == true,
            PileSymbolOriginConfirmed = _pileOriginConfirmed.IsChecked == true,
            PileDiameterParameterName = _pileDiameterParameter.Text?.Trim() ?? "",
            PileFamilyFilter = _pileFamilyFilter.Text?.Trim() ?? "",
            PileSectionDetailTypeUniqueId = Selected(_pileSectionFamily)?.UniqueId,
            PileSymbolOffsetXmm = 0, PileSymbolOffsetYmm = 0,
            RebarMultiTagTypeName = Selected(_rebarTag) is MultiReferenceAnnotationType mra ? mra.Name : null,
            RebarMultiTagTypeUniqueId = Selected(_rebarTag) is MultiReferenceAnnotationType mraId ? mraId.UniqueId : null,
            RebarTagFamily = Selected(_rebarTag) is ElementType rt && !(rt is MultiReferenceAnnotationType) ? FamilyName(rt) : null,
            RebarTagType = Selected(_rebarTag) is ElementType rt2 && !(rt2 is MultiReferenceAnnotationType) ? TypeName(rt2) : null,
            FoundationTagFamily = FamilyName(Selected(_foundationTag)), FoundationTagType = TypeName(Selected(_foundationTag)),
            DimensionTypeName = TypeName(Selected(_dimension)), OutputLayers = _topLayer.IsChecked == true ? (_bottomLayer.IsChecked == true ? "Both" : "Top") : (_bottomLayer.IsChecked == true ? "Bot" : "None"),
            SheetPrefix = _sheetPrefix.Text.Trim(), SheetNamePattern = _sheetName.Text.Trim(), ViewNamePattern = _viewName.Text.Trim(),
            PlanScale = ParseInt(_planScale.Text, 25), SectionScale = ParseInt(_sectionScale.Text, 25), CropMarginMm = ParseDouble(_cropMargin.Text, 6),
            CropBottomMarginMm = ParseDouble(_cropBottomMargin.Text, 500),
            ApplyViewTemplatesOnce = _templateOnce.IsChecked == true,
            CreateBeamBreakLines = _beamBreaks.IsChecked == true, BreakLineFamily = FamilyName(Selected(_breakLine)), BreakLineType = TypeName(Selected(_breakLine)),
            BreakLinePaddingPaperMm = ParseDouble(_breakPadding.Text, 1), ReverseBreakLineMask = _reverseBreak.IsChecked == true,
            UseDetailedLayout = true, DimensionFourSides = _fourSides.IsChecked == true,
            DimensionOffsetPaperMm = ParseDouble(_dimOffset.Text, 8), DimensionGapPaperMm = ParseDouble(_dimGap.Text, 6.5),
            SectionDepthMm = ParseDouble(_sectionDepth.Text, 100),
            AutoAlignSectionXToPiles = _autoSectionX.IsChecked == true,
            AutoAlignSectionYToPiles = _autoSectionY.IsChecked == true,
            SectionXOffsetMm = ParseDouble(_sectionXOffset.Text, 0), SectionYOffsetMm = ParseDouble(_sectionYOffset.Text, 0),
            ReverseSectionX = _reverseX.IsChecked == true, ReverseSectionY = _reverseY.IsChecked == true,
            SheetRightReserveMm = ParseDouble(_reserveRight.Text, 70), SheetBottomReserveMm = ParseDouble(_reserveBottom.Text, 35),
            SheetMarginMm = ParseDouble(_sheetMargin.Text, 10), SourceViewUniqueId = Selected(_sourcePlan)?.UniqueId,
            CreateRebarSchedule = _rebarSchedule.IsChecked == true,
            ScheduleWidthMm = ParseDouble(_scheduleWidth.Text, FootingRebarSchedulePolicy.DefaultScheduleWidthMm),
            CreateCallouts = _callouts.IsChecked == true, CreatePlanRing = _planRing.IsChecked == true, CreateSections = AnyDetailSelected, CreateDetailA = _detailA.IsChecked == true, CreateDetailB = _detailB.IsChecked == true,
            CreateDimensions = _dimensions.IsChecked == true, CreateTags = _tags.IsChecked == true,
            FootingKindMode = SelectedFootingKindMode(),
            AnnotateBot = _noteBot.IsChecked == true, AnnotateTop = _noteTop.IsChecked == true,
            PlaceOnNewSheet = _newSheet.IsChecked == true, ExistingSheetUniqueId = SheetUniqueId(_existingSheet)
        };
        private void ApplyProfile(FootingDrawingProfile p)
        {
            _templateOnce.IsChecked = p.ApplyViewTemplatesOnce;
            SelectFootingKindMode(p.FootingKindMode);
            _noteBot.IsChecked = p.AnnotateBot;
            _noteTop.IsChecked = p.AnnotateTop;
            _usePlanBendingDetail.IsChecked = p.UsePlanBendingDetails;
            _bendingDetailShowDims.IsChecked = p.BendingDetailShowSegmentLengths;
            _bendingDetailType.SelectedItem =
                _bendingDetailType.Items.Cast<Item>().FirstOrDefault(x => !string.IsNullOrWhiteSpace(p.BendingDetailTypeUniqueId) && x.Element?.UniqueId == p.BendingDetailTypeUniqueId)
                ?? _bendingDetailType.Items.Cast<Item>().FirstOrDefault(x => x.Element != null && !string.IsNullOrWhiteSpace(p.BendingDetailTypeName) && string.Equals(x.Element.Name, p.BendingDetailTypeName, StringComparison.OrdinalIgnoreCase))
                ?? (_bendingDetailType.Items.Count > 1 ? _bendingDetailType.Items[1] : (_bendingDetailType.Items.Count > 0 ? _bendingDetailType.Items[0] : null));
            _usePlanDetail.IsChecked = p.UsePlanDetailComponents && !p.UsePlanBendingDetails;
            _planSizeConfirmed.IsChecked = p.PlanDetailSizingConfirmed;
            _planCoverMm.Text = p.PlanDetailCoverMm.ToString(System.Globalization.CultureInfo.CurrentCulture);
            _alignRebarCover.IsChecked = p.PlanDetailAlignToCover;
            _readHostCover.IsChecked = p.PlanDetailReadHostCover;
            string[] expressions = FootingPlanDetailComponentSizing.Expressions(p);
            for (int i = 0; i < _planExpressions.Length; i++)
                _planExpressions[i].Text = expressions[i] ?? "KEEP";
            _planTopDetail.SelectedItem = _planTopDetail.Items.Cast<Item>().FirstOrDefault(x => x.Element?.UniqueId == p.PlanTopDetailTypeUniqueId)
                ?? (_planTopDetail.Items.Count > 0 ? _planTopDetail.Items[0] : null);
            _planBotDetail.SelectedItem = _planBotDetail.Items.Cast<Item>().FirstOrDefault(x => x.Element?.UniqueId == p.PlanBotDetailTypeUniqueId)
                ?? (_planBotDetail.Items.Count > 0 ? _planBotDetail.Items[0] : null);
            _pileSection2D.IsChecked = p.CreatePileSectionSymbols;
            _pileOriginConfirmed.IsChecked = p.PileSymbolOriginConfirmed;
            _pileDiameterParameter.Text = p.PileDiameterParameterName ?? "";
            _pileFamilyFilter.Text = p.PileFamilyFilter ?? "cọc,coc,pile";
            _pileSectionFamily.SelectedItem = _pileSectionFamily.Items.Cast<Item>()
                .FirstOrDefault(x => x.Element?.UniqueId == p.PileSectionDetailTypeUniqueId)
                ?? (_pileSectionFamily.Items.Count > 0 ? _pileSectionFamily.Items[0] : null);
            _beamBreaks.IsChecked = p.CreateBeamBreakLines; _reverseBreak.IsChecked = p.ReverseBreakLineMask;
            _breakPadding.Text = p.BreakLinePaddingPaperMm.ToString("0.##"); SelectByPair(_breakLine, p.BreakLineFamily, p.BreakLineType);
            _fourSides.IsChecked = p.DimensionFourSides;
            _dimOffset.Text = p.DimensionOffsetPaperMm.ToString("0.##"); _dimGap.Text = p.DimensionGapPaperMm.ToString("0.##");
            _sectionDepth.Text = FootingDrawingBuilder.SectionFarClipMm.ToString("0.##");
            _autoSectionX.IsChecked = p.AutoAlignSectionXToPiles;
            _autoSectionY.IsChecked = p.AutoAlignSectionYToPiles;
            _sectionXOffset.Text = p.SectionXOffsetMm.ToString("0.##"); _sectionYOffset.Text = p.SectionYOffsetMm.ToString("0.##");
            _reverseX.IsChecked = p.ReverseSectionX; _reverseY.IsChecked = p.ReverseSectionY;
            _reserveRight.Text = p.SheetRightReserveMm.ToString("0.##"); _reserveBottom.Text = p.SheetBottomReserveMm.ToString("0.##");
            _sheetMargin.Text = p.SheetMarginMm.ToString("0.##");
            _rebarSchedule.IsChecked = p.CreateRebarSchedule;
            _scheduleWidth.Text = FootingRebarSchedulePolicy.ClampScheduleWidthMm(p.ScheduleWidthMm).ToString("0.##");
            if (!string.IsNullOrWhiteSpace(p.SourceViewUniqueId))
            {
                var recovered = _sourcePlan.Items.Cast<Item>()
                    .FirstOrDefault(x => x.Element?.UniqueId == p.SourceViewUniqueId);
                // Preserve the current valid source plan when an old saved UniqueId was removed.
                if (recovered != null) _sourcePlan.SelectedItem = recovered;
            }
            if (Selected(_sourcePlan) == null)
            {
                var current = _sourcePlan.Items.Cast<Item>()
                    .FirstOrDefault(x => x.Element?.Id.Value == _parent?.Id.Value);
                if (current != null) _sourcePlan.SelectedItem = current;
            }
            _callouts.IsChecked = p.CreateCallouts;
            PopulatePlanTypes();
            PopulatePlanTemplates();
            SelectBy(_planType, p.PlanTypeName); SelectBy(_detailType, p.DetailTypeName);
            if (string.IsNullOrWhiteSpace(p.DetailTypeName) && !string.IsNullOrWhiteSpace(p.SectionTypeName)) _detailType.SelectedIndex = -1;
            SelectByPair(_titleBlock, p.TitleBlockFamily, p.TitleBlockType);
            SelectBy(_planTemplate, p.PlanTemplateName); SelectBy(_sectionTemplate, p.SectionTemplateName);
            if (!string.IsNullOrWhiteSpace(p.RebarMultiTagTypeUniqueId) || !string.IsNullOrWhiteSpace(p.RebarMultiTagTypeName))
            {
                _rebarTag.SelectedItem = _rebarTag.Items.Cast<Item>().FirstOrDefault(x =>
                    x.Element is MultiReferenceAnnotationType m &&
                    (m.UniqueId == p.RebarMultiTagTypeUniqueId || m.Name == p.RebarMultiTagTypeName));
            }
            else if (!string.IsNullOrWhiteSpace(p.RebarTagType))
            {
                SelectByPair(_rebarTag, p.RebarTagFamily, p.RebarTagType);
            }
            else if (_rebarTag.Items.Count > 0)
            {
                Item preferredTag = _rebarTag.Items.Cast<Item>().FirstOrDefault(x =>
                    x.Element != null && !(x.Element is MultiReferenceAnnotationType) &&
                    x.Text.IndexOf("RT_MID", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? _rebarTag.Items.Cast<Item>().FirstOrDefault(x => x.Element != null && !(x.Element is MultiReferenceAnnotationType));
                if (preferredTag != null) _rebarTag.SelectedItem = preferredTag;
                else _rebarTag.SelectedIndex = 0;
            } SelectByPair(_foundationTag, p.FoundationTagFamily, p.FoundationTagType);
            SelectBy(_dimension, p.DimensionTypeName);
            _topLayer.IsChecked = p.OutputLayers == "Top" || p.OutputLayers == "Both";
            _bottomLayer.IsChecked = p.OutputLayers == "Bot" || p.OutputLayers == "Both";
            _sheetPrefix.Text = p.SheetPrefix ?? "KSMD-"; _sheetName.Text = p.SheetNamePattern ?? "Móng đơn - {Mark}"; _viewName.Text = FootingDrawingViewNameFormatter.PatternForEditing(p.ViewNamePattern);
            _planScale.Text = p.PlanScale.ToString(); _sectionScale.Text = p.SectionScale.ToString(); _cropMargin.Text = p.CropMarginMm.ToString("0.##");
            _cropBottomMargin.Text = (p.CropBottomMarginMm > 0 ? p.CropBottomMarginMm : 500).ToString("0.##");
            _callouts.IsChecked = p.CreateCallouts; _planRing.IsChecked = p.CreatePlanRing; _detailA.IsChecked = p.WantsDetailA; _detailB.IsChecked = p.WantsDetailB; _dimensions.IsChecked = p.CreateDimensions; _tags.IsChecked = p.CreateTags;
            _newSheet.IsChecked = p.PlaceOnNewSheet; _existingSheet.IsEnabled = !p.PlaceOnNewSheet;
            var sheet = new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().FirstOrDefault(x => x.UniqueId == p.ExistingSheetUniqueId);
            _existingSheet.SelectedIndex = 0;
            if (sheet != null) _existingSheet.SelectedItem = _existingSheet.Items.Cast<Item>().FirstOrDefault(x => x.Element?.Id == sheet.Id);
            _newSheet.IsChecked = p.PlaceOnNewSheet;
            _existingSheet.IsEnabled = !p.PlaceOnNewSheet;
            var missing = new List<string>();
            if (!string.IsNullOrWhiteSpace(p.PlanTypeName) && Selected(_planType) == null)
                missing.Add(p.CreateCallouts ? "View Type mặt bằng (Detail)" : "View Type mặt bằng");
            if (!string.IsNullOrWhiteSpace(p.DetailTypeName ?? p.SectionTypeName) && Selected(_detailType) == null) missing.Add("Detail Type");
            if (!string.IsNullOrWhiteSpace(p.PlanTemplateName) && Selected(_planTemplate) == null)
                missing.Add(p.CreateCallouts ? "Template mặt bằng (cần loại Detail / Section / Elevation)" : "Template mặt bằng");
            if (!string.IsNullOrWhiteSpace(p.SectionTemplateName) && Selected(_sectionTemplate) == null) missing.Add("Template mặt cắt");
            if (!string.IsNullOrWhiteSpace(p.RebarMultiTagTypeName ?? p.RebarTagType) && Selected(_rebarTag) == null) missing.Add("Tag thép (Rebar Tag / MultiTag)");
            if (!string.IsNullOrWhiteSpace(p.FoundationTagType) && Selected(_foundationTag) == null) missing.Add("Tag móng");
            if (!string.IsNullOrWhiteSpace(p.BreakLineType) && Selected(_breakLine) == null) missing.Add("Family Breakline");
            if (!string.IsNullOrWhiteSpace(p.DimensionTypeName) && Selected(_dimension) == null) missing.Add("Dimension Type");
            if (p.PlaceOnNewSheet && Selected(_titleBlock) == null) missing.Add("Title Block");
            if (p.CreateCallouts && Selected(_sourcePlan) == null) missing.Add("View nguồn");
            if (!p.PlaceOnNewSheet && Selected(_existingSheet) == null) missing.Add("Sheet đích");
            if (p.UsePlanDetailComponents && !string.IsNullOrWhiteSpace(p.PlanTopDetailTypeUniqueId) && Selected(_planTopDetail) == null) missing.Add("Detail Item 2D mặt bằng TOP");
            if (p.UsePlanDetailComponents && !string.IsNullOrWhiteSpace(p.PlanBotDetailTypeUniqueId) && Selected(_planBotDetail) == null) missing.Add("Detail Item 2D mặt bằng BOT");
            if (p.CreatePileSectionSymbols && !string.IsNullOrWhiteSpace(p.PileSectionDetailTypeUniqueId) && Selected(_pileSectionFamily) == null) missing.Add("Detail Item 2D Cọc mặt cắt");
            if (missing.Count > 0)
            {
                string msg = "Một số lựa chọn đã lưu không có trong project hiện tại; hãy chọn lại: " + string.Join(", ", missing);
                if (IsLoaded && IsVisible)
                    MessageBox.Show(this, msg, "KStruct — Khôi phục lựa chọn");
                else
                {
                    _pendingMissingMessage = msg;
                    if (!_missingHooked)
                    {
                        _missingHooked = true;
                        Loaded += (s, e) =>
                        {
                            if (!string.IsNullOrEmpty(_pendingMissingMessage) && IsVisible)
                            {
                                string pending = _pendingMissingMessage;
                                _pendingMissingMessage = null;
                                MessageBox.Show(this, pending, "KStruct — Khôi phục lựa chọn");
                            }
                        };
                    }
                }
            }
            RefreshPreviews();
        }
        private static void SelectBy(ComboBox box, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) { if (box.Items.Count > 0 && box.Items[0] is Item first && first.Element == null) box.SelectedIndex = 0; return; }
            box.SelectedItem = box.Items.Cast<Item>().FirstOrDefault(x => x.Element != null && x.Element.Name == name);
        }
        private static void SelectByPair(ComboBox box, string family, string type)
        {
            if (string.IsNullOrWhiteSpace(type)) { if (box.Items.Count > 0 && box.Items[0] is Item first && first.Element == null) box.SelectedIndex = 0; return; }
            box.SelectedItem = box.Items.Cast<Item>().FirstOrDefault(x => x.Element != null && x.Element.Name == type && (family == null || FamilyName(x.Element) == family));
        }
        private void SaveProfile()
        {
            string name = _profileName.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            List<FootingDrawingProfile> items = FootingDrawingProfileStore.Load();
            items.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            items.Add(ReadProfile(name)); FootingDrawingProfileStore.Save(items); RefreshProfiles(name);
        }
        private void ImportProfiles()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "KStruct footing profiles (*.xml)|*.xml|All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                List<FootingDrawingProfile> saved = FootingDrawingProfileStore.Load();
                foreach (FootingDrawingProfile imported in FootingDrawingProfileStore.Import(dialog.FileName))
                {
                    saved.RemoveAll(x => string.Equals(x.Name, imported.Name, StringComparison.OrdinalIgnoreCase));
                    saved.Add(imported);
                }
                FootingDrawingProfileStore.Save(saved); RefreshProfiles();
            }
            catch (Exception ex) { MessageBox.Show(this, "Không nhập được preset: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error); }
        }
        private void ExportProfiles()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "KStruct footing profiles (*.xml)|*.xml", FileName = "FootingDrawingProfiles.xml" };
            if (dialog.ShowDialog(this) != true) return;
            try { FootingDrawingProfileStore.Export(dialog.FileName, FootingDrawingProfileStore.Load()); }
            catch (Exception ex) { MessageBox.Show(this, "Không xuất được preset: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error); }
        }
        private void DeleteProfile()
        {
            FootingDrawingProfile selected = _profiles.SelectedItem as FootingDrawingProfile;
            if (selected == null) return;
            var items = FootingDrawingProfileStore.Load(); items.RemoveAll(x => x.Name == selected.Name); FootingDrawingProfileStore.Save(items); RefreshProfiles();
        }
        private void Accept()
        {
            if (CheckedFootings.Count == 0)
            { MessageBox.Show(this, "Hãy tích chọn ít nhất một móng.", "Thiếu móng"); return; }
            if (_topLayer.IsChecked != true && _bottomLayer.IsChecked != true && !AnyDetailSelected)
            { MessageBox.Show(this, "Hãy chọn ít nhất một mặt bằng hoặc mặt cắt.", "Thiếu view"); return; }
            if (AnyDetailSelected && (_callouts.IsChecked != true || (_topLayer.IsChecked != true && _bottomLayer.IsChecked != true)))
            { MessageBox.Show(this, "Mặt cắt cần callout móng. Hãy bật Callout và chọn thép trên hoặc dưới.", "Thiếu callout"); return; }
            if (_tags.IsChecked == true && (_usePlanBendingDetail.IsChecked == true || _usePlanDetail.IsChecked != true || AnyDetailSelected) && Selected(_rebarTag) == null)
            { MessageBox.Show(this, "Hãy chọn kiểu Tag thép (Structural Rebar Tag hoặc Multi-Rebar Annotation Type), hoặc tắt tạo tag.", "Thiếu Tag thép"); return; }
            if (_tags.IsChecked == true && _usePlanBendingDetail.IsChecked == true && Selected(_rebarTag) is MultiReferenceAnnotationType)
            { MessageBox.Show(this, "Khi mặt bằng dùng Bending Detail, hãy chọn Structural Rebar Tag (ví dụ @BSA3-RT_MID) thay vì [MultiTag] để gắn tag sát bên Bending Detail trên cả mặt bằng và mặt cắt.", "Chọn Structural Rebar Tag"); return; }
            if (_usePlanDetail.IsChecked == true && _planSizeConfirmed.IsChecked != true)
            { MessageBox.Show(this, "Hãy đối chiếu L/W/L1/L2/X/Y với Family Types rồi xác nhận ánh xạ kích thước.", "Chưa xác nhận kích thước"); return; }
            bool anyPileCap = CheckedFootings.Any(f =>
                FootingDrawingLayerPolicy.IsPileCap(SelectedFootingKindMode(), IsPileCap(f)));
            if (_usePlanDetail.IsChecked == true &&
                ((anyPileCap && !(Selected(_planTopDetail) is FamilySymbol)) ||
                 !(Selected(_planBotDetail) is FamilySymbol)))
            { MessageBox.Show(this, "Mọi móng cần Family BOT; nếu có móng cọc phải chọn thêm Family TOP.", "Thiếu Detail Item"); return; }
            if (_usePlanDetail.IsChecked == true)
            {
                double cover = ParseDouble(_planCoverMm.Text, -1);
                if (cover < 0 || double.IsNaN(cover) || double.IsInfinity(cover))
                { MessageBox.Show(this, "Lớp bảo vệ phải là số mm không âm.", "Sai lớp bảo vệ"); return; }
                if (_alignRebarCover.IsChecked == true && _readHostCover.IsChecked != true && cover <= 0)
                { MessageBox.Show(this, "Khi căn thép 2D theo lớp bảo vệ thủ công, lớp bảo vệ phải lớn hơn 0 mm.", "Sai lớp bảo vệ"); return; }
                try {
                    foreach (string expression in _planExpressions.Select(t => t.Text))
                        if (!string.IsNullOrWhiteSpace(expression) && !expression.Trim().Equals("KEEP", StringComparison.OrdinalIgnoreCase))
                            FootingPlanDetailComponentSizing.Evaluate(expression, 2000, 1800, cover);
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Công thức không hợp lệ"); return; }
            }
            if (_pileSection2D.IsChecked == true &&
                CheckedFootings.Any(f => FootingDrawingLayerPolicy.IsPileCap(
                    SelectedFootingKindMode(), IsPileCap(f))))
            {
                var pileSymbol = Selected(_pileSectionFamily) as FamilySymbol;
                if (pileSymbol == null || pileSymbol.Family.FamilyPlacementType != FamilyPlacementType.ViewBased)
                { MessageBox.Show(this, "Hãy chọn Family BS_FM_Detail Cọc 2D dạng ViewBased (đặt bằng điểm).", "Thiếu Family Cọc 2D"); return; }
                if (!AnyDetailSelected)
                { MessageBox.Show(this, "Phải bật Detail A–A hoặc B–B để đặt ký hiệu Cọc 2D.", "Thiếu View Detail"); return; }
                if (_pileOriginConfirmed.IsChecked != true)
                { MessageBox.Show(this, "Phải mở Family Editor và xác nhận nét tim BS_FM_Detail Cọc 2D nằm tại gốc đặt Family. Không thể suy ra từ tên tham số.", "Chưa xác nhận tim Family"); return; }
                if (string.IsNullOrWhiteSpace(_pileFamilyFilter.Text) ||
                    !_pileFamilyFilter.Text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Any(token => !string.IsNullOrWhiteSpace(token)))
                { MessageBox.Show(this, "Nhập từ khóa Family cọc để KStruct nhận diện cọc thật.", "Thiếu bộ lọc cọc"); return; }
            }
            ViewPlan source = Selected(_sourcePlan) as ViewPlan;
            if (_callouts.IsChecked == true && source == null)
            { MessageBox.Show(this, "Hãy chọn mặt bằng nguồn hoặc tắt callout để tạo plan độc lập.", "Thiếu view nguồn"); return; }
            ViewFamilyType detail = Selected(_detailType) as ViewFamilyType;
            if (!(Selected(_planType) is ViewFamilyType plan) || (AnyDetailSelected && detail == null) || (_newSheet.IsChecked == true && !(Selected(_titleBlock) is FamilySymbol)))
            { MessageBox.Show(this, "Cần chọn View Type mặt bằng, Detail Type và Title Block khi tạo sheet mới.", "Thiếu cấu hình", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (AnyDetailSelected && detail.ViewFamily != ViewFamily.Detail)
            { MessageBox.Show(this, "Cần chọn Detail Type, không dùng Section Type.", "Sai loại view"); return; }
            if (_callouts.IsChecked == true && plan.ViewFamily != ViewFamily.Detail)
            { MessageBox.Show(this, "Callout mặt bằng phải dùng View Family Type thuộc Detail.", "View Type không tương thích", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (_callouts.IsChecked != true && plan.ViewFamily != ViewFamily.StructuralPlan && plan.ViewFamily != ViewFamily.FloorPlan)
            { MessageBox.Show(this, "Mặt bằng độc lập phải dùng View Family Type thuộc StructuralPlan hoặc FloorPlan.", "View Type không tương thích", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            View selectedPlanTemplate = Selected(_planTemplate) as View;
            if (selectedPlanTemplate != null)
            {
                bool compatible = _callouts.IsChecked == true
                    ? FootingDrawingVisibility.IsDetailTemplateType(selectedPlanTemplate.ViewType)
                    : FootingDrawingVisibility.IsPlanTemplateType(selectedPlanTemplate.ViewType);
                if (!compatible)
                {
                    MessageBox.Show(this, _callouts.IsChecked == true
                        ? "Callout mặt bằng tạo ra Detail View nên Template mặt bằng phải thuộc nhóm Detail / Section / Elevation."
                        : "Mặt bằng độc lập cần Template mặt bằng thuộc nhóm FloorPlan / EngineeringPlan.",
                        "View Template không tương thích", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            int planScale = ParseInt(_planScale.Text, -1), sectionScale = ParseInt(_sectionScale.Text, -1);
            double margin = ParseDouble(_cropMargin.Text, -1);
            double cropBottom = ParseDouble(_cropBottomMargin.Text, -1);
            if (planScale <= 0 || (AnyDetailSelected && sectionScale <= 0) || double.IsNaN(margin) || double.IsInfinity(margin) || margin < 0 ||
                double.IsNaN(cropBottom) || double.IsInfinity(cropBottom) || cropBottom < 0)
            { MessageBox.Show(this, "Tỷ lệ phải là số nguyên dương; lề crop và mở rộng đáy không được âm.", "Thông số chưa hợp lệ", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (_newSheet.IsChecked != true && !(Selected(_existingSheet) is ViewSheet))
            { MessageBox.Show(this, "Hãy chọn sheet hiện có hoặc bật tạo sheet mới.", "Thiếu sheet", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!ValidateExtraFields()) return;
            if (_newSheet.IsChecked != true && CheckedFootings.Count > 1)
            { MessageBox.Show(this, "Sheet có sẵn chỉ hỗ trợ một móng mỗi lần.", "Chọn một móng"); return; }
            var selectedIds = new HashSet<string>(CheckedFootings.Select(f => f.UniqueId));
            bool alreadyHasDrawings = new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>()
                .Any(v => FootingDrawingStorage.TryRead(v, out string host, out string role, out double crop) && selectedIds.Contains(host));
            if (alreadyHasDrawings && MessageBox.Show(this,
                "Một số móng đã có hồ sơ. Tiếp tục sẽ tạo bộ view mới và giữ nguyên hồ sơ cũ. Để cập nhật, dùng lệnh Cập nhật hồ sơ.",
                "Tạo thêm hồ sơ?", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            FootingDrawingProfile profile = ReadProfile();
            Configuration = new FootingDrawingConfiguration
            {
                Profile = profile, PlanType = plan, DetailType = detail, TitleBlock = Selected(_titleBlock) as FamilySymbol,
                PlanTemplate = Selected(_planTemplate) as View, SectionTemplate = Selected(_sectionTemplate) as View,
                PlanBendingDetailType = Selected(_bendingDetailType) as RebarBendingDetailType,
                RebarMultiTagType = Selected(_rebarTag) as MultiReferenceAnnotationType,
                RebarTagType = Selected(_rebarTag) is MultiReferenceAnnotationType ? null : Selected(_rebarTag) as ElementType, FoundationTagType = Selected(_foundationTag) as ElementType,
                DimensionType = Selected(_dimension) as DimensionType, ExistingSheet = Selected(_existingSheet) as ViewSheet,
                SourcePlan = source, SelectedFootings = CheckedFootings
            };
            SaveSession();
            DialogResult = true;
        }
        private static int ParseInt(string text, int fallback) => int.TryParse(text?.Trim(), out int value) ? value : fallback;
        private static double ParseDouble(string text, double fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string normalized = text.Trim().Replace(',', '.');
            return double.TryParse(normalized,
                System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out double value) && !double.IsNaN(value) && !double.IsInfinity(value)
                ? value
                : fallback;
        }
    }
}









