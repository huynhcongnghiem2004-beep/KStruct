using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Xml.Serialization;
using Autodesk.Revit.DB;
using Microsoft.Win32;
using SDK_HD.KStruct.RevitPreview;
using Grid = System.Windows.Controls.Grid;
using Path = System.IO.Path;
using Template = SDK_HD.KStruct.NativeDocumentation.BeamDocumentationTemplate;
using TemplateList = SDK_HD.KStruct.NativeDocumentation.BeamDocumentationTemplateList;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal sealed class BeamDocumentationCatalog
    {
        public IList<ViewFamilyType> SectionTypes { get; set; } = new List<ViewFamilyType>();
        public IList<FamilySymbol> TitleBlocks { get; set; } = new List<FamilySymbol>();
        public IList<ViewSheet> ExistingSheets { get; set; } = new List<ViewSheet>();
        public IList<SpotDimensionType> SpotElevationTypes { get; set; } = new List<SpotDimensionType>();
        public IList<DimensionType> DimensionTypes { get; set; } = new List<DimensionType>();
        public IList<ViewSection> ViewTemplates { get; set; } = new List<ViewSection>();
        public IList<ElementType> ViewportTypes { get; set; } = new List<ElementType>();
        public IList<FamilySymbol> BreakLineFamilies { get; set; } = new List<FamilySymbol>();
        public IList<FamilySymbol> RebarTagSymbols { get; set; } = new List<FamilySymbol>();
        public IList<MultiReferenceAnnotationType> MultiRebarTagTypes { get; set; } = new List<MultiReferenceAnnotationType>();
        public BeamPreviewModelSnapshot SelectedBeamPreview { get; set; }
    }

    internal sealed class BeamDocumentationOptions
    {
        // Drawing tab
        public ViewFamilyType SectionType { get; set; }
        public FamilySymbol TitleBlock { get; set; }
        public bool CreateLongitudinal { get; set; } = true;
        public bool CreateCross { get; set; } = true;
        public bool AddDimensions { get; set; } = true;
        public bool AddRebarTags { get; set; } = true;
        public FamilySymbol RebarTagSymbol { get; set; }
        public bool AddRebarSchedule { get; set; } = true;
        public bool CreateCrossForMany { get; set; }
        public bool PickSupportsForDim { get; set; }
        public bool Create3D { get; set; }
        public ElementId ExistingSheetId { get; set; }
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public SpotDimensionType SpotElevationStyle { get; set; }
        public double ElevationOffsetMm { get; set; }

        // Detail tab
        public double DetailDimSpacingPaperMm { get; set; } = 6;
        public double DetailBottomDimOffsetMm { get; set; } = 550;
        public double DetailTopDimOffsetMm { get; set; } = 500;
        public double DetailTagOffsetBelowMm { get; set; } = 200;
        public double DetailTagOffsetAboveMm { get; set; }
        public DimensionType DetailDimensionStyle { get; set; }
        public FamilySymbol DetailBreakLineFamily { get; set; }
        public ViewFamilyType DetailSectionType { get; set; }
        public int DetailScale { get; set; } = 25;
        public ViewSection DetailViewTemplate { get; set; }
        public ElementType DetailViewportType { get; set; }
        public FamilySymbol DetailMainBarTagLeft { get; set; }
        public FamilySymbol DetailMainBarTagRight { get; set; }
        public FamilySymbol DetailStirrupTagLeft { get; set; }
        public bool DetailTagReinforcement { get; set; } = true;
        public bool DetailRebarBreakSymbols { get; set; }
        public string DetailViewName { get; set; }

        // Section tab
        public BeamSectionLayoutMode SectionLayoutMode { get; set; } = BeamSectionLayoutMode.Legacy;
        public bool AutoDeepBeam { get; set; } = true;
        public double DeepBeamThresholdMm { get; set; } = 1200;
        public bool AutoSeparateTags { get; set; } = true;
        public double SectionTagRowGapPaperMm { get; set; } = 2;
        public double SectionDimSpacingPaperMm { get; set; } = 6;
        public double SectionTagOffsetMm { get; set; } = 120;
        public double TagRowAOffsetMm { get; set; }
        public double TagRowBOffsetMm { get; set; }
        public double TagRowCOffsetMm { get; set; }
        public double TagRowDOffsetMm { get; set; }
        public double BreakLineOffsetMm { get; set; } = 50;
        public double SectionSideDimOffsetMm { get; set; } = 200;
        public double SectionBottomDimOffsetMm { get; set; } = 200;
        public DimensionType SectionDimensionStyle { get; set; }
        public ViewFamilyType SectionViewType { get; set; }
        public int SectionScale { get; set; } = 25;
        public ViewSection SectionViewTemplate { get; set; }
        public ElementType SectionViewportType { get; set; }
        public FamilySymbol SectionSingleBarTagLeft { get; set; }
        public MultiReferenceAnnotationType SectionGroupedBarTagLeft { get; set; }
        public FamilySymbol SectionStirrupTagLeft { get; set; }
        public MultiReferenceAnnotationType SectionGroupedBarTagRight { get; set; }
        public FamilySymbol SectionSingleBarTagRight { get; set; }
        public FamilySymbol SectionStirrupTagRight { get; set; }
        public bool SectionDrawBreakLines { get; set; }
        public bool SectionTagReinforcement { get; set; } = true;
        public bool SectionSpotElevations { get; set; }
        public bool SectionSlabThicknessDims { get; set; } = true;
        public string SectionViewName { get; set; }
    }

    // Public top-level DTOs so XmlSerializer can serialize them without failing on an internal declaring class.
    [XmlRoot("Template")]
    public sealed class BeamDocumentationTemplate
    {
        public string Name { get; set; }
        // Drawing
        public string SheetNumber { get; set; } = "KC-D01";
        public string SheetName { get; set; } = "Chi tiết dầm";
        public string TitleBlockName { get; set; }
        public string SectionTypeName { get; set; }
        public string SpotElevationStyleName { get; set; }
        public bool CreateLongitudinal { get; set; } = true;
        public bool CreateCross { get; set; } = true;
        public bool AddDimensions { get; set; } = true;
        public bool AddRebarTags { get; set; } = true;
        public bool AddRebarSchedule { get; set; } = true;
        public bool CreateCrossForMany { get; set; }
        public bool PickSupportsForDim { get; set; }
        public bool Create3D { get; set; }
        public double ElevationOffsetMm { get; set; }

        // Detail
        public double DetailDimSpacingPaperMm { get; set; } = 6;
        public double DetailBottomDimOffsetMm { get; set; } = 550;
        public double DetailTopDimOffsetMm { get; set; } = 500;
        public double DetailTagOffsetBelowMm { get; set; } = 200;
        public double DetailTagOffsetAboveMm { get; set; }
        public string DetailDimensionStyleName { get; set; }
        public string DetailBreakLineFamilyName { get; set; }
        public string DetailSectionTypeName { get; set; }
        public int DetailScale { get; set; } = 25;
        public string DetailViewTemplateName { get; set; }
        public string DetailViewportTypeName { get; set; }
        public string DetailMainBarTagLeftName { get; set; }
        public string DetailMainBarTagRightName { get; set; }
        public string DetailStirrupTagLeftName { get; set; }
        public bool DetailTagReinforcement { get; set; } = true;
        public bool DetailRebarBreakSymbols { get; set; }
        public string DetailViewName { get; set; } = "CHI TIẾT DẦM {Mark}";

        // Section
        public int SectionLayoutMode { get; set; }
        public bool AutoDeepBeam { get; set; } = true;
        public double DeepBeamThresholdMm { get; set; } = 1200;
        public bool AutoSeparateTags { get; set; } = true;
        public double SectionTagRowGapPaperMm { get; set; } = 2;
        public double SectionDimSpacingPaperMm { get; set; } = 6;
        public double SectionTagOffsetMm { get; set; } = 120;
        public double TagRowAOffsetMm { get; set; }
        public double TagRowBOffsetMm { get; set; }
        public double TagRowCOffsetMm { get; set; }
        public double TagRowDOffsetMm { get; set; }
        public double BreakLineOffsetMm { get; set; } = 50;
        public double SectionSideDimOffsetMm { get; set; } = 200;
        public double SectionBottomDimOffsetMm { get; set; } = 200;
        public string SectionDimensionStyleName { get; set; }
        public string SectionViewTypeName { get; set; }
        public int SectionScale { get; set; } = 25;
        public string SectionViewTemplateName { get; set; }
        public string SectionViewportTypeName { get; set; }
        public string SectionSingleBarTagLeftName { get; set; }
        public string SectionGroupedBarTagLeftName { get; set; }
        public string SectionStirrupTagLeftName { get; set; }
        public string SectionGroupedBarTagRightName { get; set; }
        public string SectionSingleBarTagRightName { get; set; }
        public string SectionStirrupTagRightName { get; set; }
        public bool SectionDrawBreakLines { get; set; }
        public bool SectionTagReinforcement { get; set; } = true;
        public bool SectionSpotElevations { get; set; }
        public bool SectionSlabThicknessDims { get; set; } = true;
        public string SectionViewName { get; set; } = "MC {Index}-{Index}";
    }

    [XmlRoot("BeamDocumentationTemplates")]
    public sealed class BeamDocumentationTemplateList
    {
        [XmlElement("Template")]
        public List<BeamDocumentationTemplate> Items { get; set; } = new List<BeamDocumentationTemplate>();
    }

    internal static class BeamDocumentationOptionsWindow
    {
        private sealed class TypeChoice
        {
            public Element Value { get; private set; }
            public string Label { get; private set; }
            public TypeChoice(Element value, string label) { Value = value; Label = label; }
        }

        private static bool TryParseNumber(string text, out double value, bool allowBlankAsZero = false)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return allowBlankAsZero;
            string normalized = text.Trim().Replace(',', '.');
            return double.TryParse(normalized,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string Fmt(double value) => value == 0 ? "" : value.ToString("0.##", CultureInfo.InvariantCulture);
        private static string FmtAlways(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        internal static BeamDocumentationOptions Show(IntPtr owner, IList<ViewFamilyType> sectionTypes, IList<FamilySymbol> titleBlocks, IList<ViewSheet> existingSheets, IList<FamilySymbol> rebarTagSymbols = null)
        {
            return Show(owner, new BeamDocumentationCatalog
            {
                SectionTypes = sectionTypes ?? new List<ViewFamilyType>(),
                TitleBlocks = titleBlocks ?? new List<FamilySymbol>(),
                ExistingSheets = existingSheets ?? new List<ViewSheet>(),
                RebarTagSymbols = rebarTagSymbols ?? new List<FamilySymbol>()
            });
        }

        internal static BeamDocumentationOptions Show(IntPtr owner, BeamDocumentationCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (catalog.SectionTypes == null || catalog.SectionTypes.Count == 0)
                throw new InvalidOperationException("Project chưa có Section View Family Type.");
            if (catalog.TitleBlocks == null || catalog.TitleBlocks.Count == 0)
                throw new InvalidOperationException("Project chưa nạp Title Block Family Type.");

            bool isDark = FootingDrawingTheme.LoadIsDark();
            var window = new Window
            {
                Title = "Bản vẽ dầm",
                Width = 1480,
                Height = 860,
                MinWidth = 1120,
                MinHeight = 680,
                ResizeMode = ResizeMode.CanResizeWithGrip,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false
            };
            FootingDrawingTheme.ApplyPalette(window.Resources, isDark);
            FootingDrawingTheme.RegisterStyles(window.Resources);
            window.SetResourceReference(Window.BackgroundProperty, "ThemeWindow");
            window.SetResourceReference(Window.ForegroundProperty, "ThemeText");

            // Build ComboBox choice lists
            var sectionViewChoices = MakeChoices(catalog.SectionTypes, x => x.Name);
            var titleBlockChoices = MakeChoices(catalog.TitleBlocks, x => x.FamilyName + ": " + x.Name);
            var spotChoices = MakeChoices(catalog.SpotElevationTypes, x => x.Name);
            var dimChoices = MakeChoices(catalog.DimensionTypes, x => x.Name);
            var templateChoices = MakeChoices(catalog.ViewTemplates, x => x.Name);
            var viewportChoices = MakeChoices(catalog.ViewportTypes, x => x.Name);
            var breakLineChoices = MakeChoices(catalog.BreakLineFamilies, x => x.FamilyName + ": " + x.Name);
            var rebarTagChoices = MakeChoices(catalog.RebarTagSymbols, x => x.FamilyName + ": " + x.Name);
            var mraChoices = MakeChoices(catalog.MultiRebarTagTypes, x => x.Name);

            // ---------------- DRAWING TAB CONTROLS ----------------
            var cross = new CheckBox { Content = "Mặt cắt ngang dầm", IsChecked = true, Margin = new Thickness(3, 5, 3, 5) };
            var longitudinal = new CheckBox { Content = "Mặt cắt dọc dầm", IsChecked = true, Margin = new Thickness(3, 5, 3, 5) };
            var titleBlock = MakeCombo(titleBlockChoices);
            var sheetNumber = MakeTextBox("KC-D01");
            var sheetName = MakeTextBox("Chi tiết dầm");
            var spotStyle = MakeCombo(spotChoices);
            var elevOffset = MakeTextBox("");
            var dimensions = new CheckBox { Content = "Ghi kích thước", IsChecked = true, Margin = new Thickness(3, 5, 3, 5) };
            var multipleCross = new CheckBox { Content = "Mặt cắt ngang cho nhiều dầm", Margin = new Thickness(3, 5, 3, 5) };
            var pickSupports = new CheckBox { Content = "Pick gối tựa muốn dim", Margin = new Thickness(3, 5, 3, 5), ToolTip = "Chọn thêm dầm làm gối cần ghi kích thước (bước chọn xuất hiện sau khi chọn dầm chính)." };
            var create3D = new CheckBox { Content = "Tạo view 3D", IsChecked = false, Margin = new Thickness(3, 5, 3, 5), ToolTip = "Tạo view 3D cô lập theo hộp bao (Section Box) quanh dầm và đưa lên bản vẽ." };
            var rebarSchedule = new CheckBox { Content = "Tạo bảng thống kê thép dầm", IsChecked = true, Margin = new Thickness(3, 5, 3, 5), ToolTip = "Tự sinh ViewSchedule thống kê cốt thép (lọc theo Host Mark nếu dầm có Mark) và đặt lên bản vẽ." };

            ElementId existingSheetId = null;
            var existingSheetButton = MakeButton("Chọn bản vẽ hiện có", double.NaN);
            existingSheetButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            existingSheetButton.Margin = new Thickness(3, 8, 3, 4);
            existingSheetButton.Click += (s, e) =>
            {
                var all = (catalog.ExistingSheets ?? new List<ViewSheet>())
                    .Select(x => new TypeChoice(x, x.SheetNumber + "  ·  " + x.Name)).ToList();
                if (all.Count == 0)
                {
                    MessageBox.Show(window, "Project chưa có bản vẽ để chọn.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var picker = new Window
                {
                    Title = "Chọn bản vẽ hiện có",
                    Owner = window,
                    Width = 460,
                    Height = 540,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };
                FootingDrawingTheme.ApplyPalette(picker.Resources, isDark);
                FootingDrawingTheme.RegisterStyles(picker.Resources);
                picker.SetResourceReference(Window.BackgroundProperty, "ThemeWindow");
                picker.SetResourceReference(Window.ForegroundProperty, "ThemeText");
                var search = MakeTextBox("");
                var list = new ListBox { ItemsSource = all, DisplayMemberPath = "Label", SelectedIndex = 0, Margin = new Thickness(10, 4, 10, 6) };
                search.TextChanged += (ss, ee) =>
                {
                    string q = search.Text?.Trim() ?? "";
                    var filtered = string.IsNullOrEmpty(q) ? all : all.Where(x => x.Label.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    list.ItemsSource = filtered;
                    if (filtered.Count > 0) list.SelectedIndex = 0;
                };
                var done = MakeButton("Dùng bản vẽ này", 160);
                var clear = MakeButton("Tạo bản vẽ mới", 140);
                ApplyAccentStyle(done);
                var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8) };
                btnRow.Children.Add(clear); btnRow.Children.Add(done);
                var content = new DockPanel { Margin = new Thickness(6) };
                var topBox = new StackPanel { Margin = new Thickness(10, 8, 10, 2) };
                topBox.Children.Add(Label("Tìm theo số hoặc tên bản vẽ"));
                topBox.Children.Add(search);
                DockPanel.SetDock(topBox, Dock.Top);
                DockPanel.SetDock(btnRow, Dock.Bottom);
                content.Children.Add(topBox);
                content.Children.Add(btnRow);
                content.Children.Add(list);
                picker.Content = content;
                done.Click += (sender, args) =>
                {
                    if (list.SelectedItem is TypeChoice chosen)
                    {
                        existingSheetId = chosen.Value.Id;
                        var vs = chosen.Value as ViewSheet;
                        if (vs != null) { sheetNumber.Text = vs.SheetNumber; sheetName.Text = vs.Name; }
                        titleBlock.IsEnabled = false;
                        existingSheetButton.Content = "Đang chọn: " + chosen.Label;
                        picker.DialogResult = true;
                    }
                };
                clear.Click += (sender, args) =>
                {
                    existingSheetId = null;
                    titleBlock.IsEnabled = true;
                    existingSheetButton.Content = "Chọn bản vẽ hiện có";
                    picker.DialogResult = false;
                };
                picker.ShowDialog();
            };

            // ---------------- DETAIL TAB CONTROLS ----------------
            var detailDimSpacing = MakeTextBox("6");
            var detailBottomDimOffset = MakeTextBox("550");
            var detailTopDimOffset = MakeTextBox("500");
            var detailTagBelow = MakeTextBox("200");
            var detailTagAbove = MakeTextBox("");
            var detailDimStyle = MakeCombo(dimChoices);
            var detailBreakLine = MakeCombo(breakLineChoices);
            var detailViewType = MakeCombo(sectionViewChoices);
            var detailScale = MakeTextBox("25");
            var detailViewTemplate = MakeCombo(templateChoices);
            var detailViewportType = MakeCombo(viewportChoices);
            var detailMainTagLeft = MakeCombo(rebarTagChoices);
            var detailMainTagRight = MakeCombo(rebarTagChoices);
            var detailStirrupTagLeft = MakeCombo(rebarTagChoices);
            SelectPreferredLabel(detailMainTagLeft, "A3_T_RT_SL&DK_BOT", "RT_SL&DK", "(SL)", "Single");
            SelectPreferredLabel(detailMainTagRight, "A3_P_RT_SL&DK_BOT", "RT_SL&DK", "(SL)", "Single");
            SelectPreferredLabel(detailStirrupTagLeft, "A3_T_RT_DK&KC_MID", "RT_DK&KC_MID", "(KC)", "Stirrup", "Đai", "Dai");
            var detailTagRebar = new CheckBox { Content = "Tag cốt thép", IsChecked = true, Margin = new Thickness(3, 6, 3, 4) };
            var detailRebarBreak = new CheckBox { Content = "Ký hiệu ngắt thép", IsChecked = false, Margin = new Thickness(3, 4, 3, 4) };
            var detailViewName = MakeTextBox("CHI TIẾT DẦM {Mark}");

            // ---------------- SECTION TAB CONTROLS ----------------
            var secAutoDeep = new CheckBox { Content = "Tự xử lý dầm cao (thép thân, dim cao độ sàn)", IsChecked = true, Margin = new Thickness(3, 5, 3, 4) };
            var secDeepThreshold = MakeTextBox("1200");
            var secAutoSeparate = new CheckBox { Content = "Tự tách tag và tránh dim đè lên tag", IsChecked = true, Margin = new Thickness(3, 6, 3, 4) };
            var secTagRowGap = MakeTextBox("2");
            var secDimSpacing = MakeTextBox("6");
            var secTagOffset = MakeTextBox("120");
            var secRowA = MakeTextBox("");
            var secRowB = MakeTextBox("");
            var secRowC = MakeTextBox("");
            var secRowD = MakeTextBox("");
            var secBreakOffset = MakeTextBox("50");
            var secSideDimOffset = MakeTextBox("200");
            var secBottomDimOffset = MakeTextBox("200");
            var secDimStyle = MakeCombo(dimChoices);
            var secViewType = MakeCombo(sectionViewChoices);
            var secScale = MakeTextBox("25");
            var secViewTemplate = MakeCombo(templateChoices);
            var secViewportType = MakeCombo(viewportChoices);
            var secSingleTagLeft = MakeCombo(rebarTagChoices);
            var secGroupTagLeft = MakeCombo(mraChoices);
            var secStirrupTagLeft = MakeCombo(rebarTagChoices);
            var secGroupTagRight = MakeCombo(mraChoices);
            var secSingleTagRight = MakeCombo(rebarTagChoices);
            var secStirrupTagRight = MakeCombo(rebarTagChoices);
            SelectPreferredLabel(secSingleTagLeft, "A3_T_RT_SL&DK_BOT", "RT_SL&DK", "(SL)", "Single");
            SelectPreferredLabel(secSingleTagRight, "A3_P_RT_SL&DK_BOT", "RT_SL&DK", "(SL)", "Single");
            SelectPreferredLabel(secGroupTagLeft, "BS-A3_SL & DK (MCN)-T", "BS-A3_SL & DK (MCN)-P", "MRA_SL&DK");
            SelectPreferredLabel(secGroupTagRight, "BS-A3_SL & DK (MCN)-P", "MRA_SL&DK");
            SelectPreferredLabel(secStirrupTagLeft, "A3_T_RT_DK&KC_BOT", "RT_DK&KC_BOT", "(KC)", "Stirrup", "Đai", "Dai");
            SelectPreferredLabel(secStirrupTagRight, "A3_P_RT_DK&KC_BOT", "RT_DK&KC_BOT", "(KC)", "Stirrup", "Đai", "Dai");
            SelectPreferredLabel(detailDimStyle, "@BS-Dim A3", "Dim 2.0", "Dim");
            SelectPreferredLabel(secDimStyle, "@BS-Dim A3", "BS - Dim thép MCN", "Dim 2.0", "Dim");
            SelectPreferredLabel(detailViewTemplate, "BS-23-MCD-CT-Dầm PX", "MCD-CT-Dầm", "MCD-Detail-Beam", "MCD");
            SelectPreferredLabel(secViewTemplate, "BS-24-MCN-CT-Dầm PX", "MCN-CT-Dầm", "MCN-Detail-Beam", "MCN");
            SelectPreferredLabel(detailViewportType, "BS - Tên view MB, MĐ", "Tên view MB");
            SelectPreferredLabel(secViewportType, "BS - Tên view MC", "Tên view MC");
            SelectPreferredLabel(spotStyle, "BS-2-Cao độ mặt đứng", "Cao độ");
            SelectPreferredLabel(detailBreakLine, "BS_BreakLine", "BreakLine", "Break");
            var secDrawBreak = new CheckBox { Content = "Vẽ đường ngắt", IsChecked = false, Margin = new Thickness(3, 5, 3, 4) };
            var secTagRebar = new CheckBox { Content = "Tag cốt thép", IsChecked = true, Margin = new Thickness(3, 4, 3, 4) };
            var secSpotElev = new CheckBox { Content = "Ghi cao độ", IsChecked = spotChoices.Count > 0, Margin = new Thickness(3, 4, 3, 4) };
            var secSlabDim = new CheckBox { Content = "Dim chiều dày sàn", IsChecked = true, Margin = new Thickness(3, 4, 3, 4) };
            var secViewName = MakeTextBox("MC {Index}-{Index}");

            // Header active preset badge
            var badgeTxt = new TextBlock { Text = "BS-A1-25-BEAM-DX", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
            badgeTxt.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");

            BeamSectionLayoutMode currentLayoutMode = BeamSectionLayoutMode.Right;
            BeamPreviewGeometryCase currentGeometryCase = BeamPreviewGeometryCase.Normal;
            var layoutCards = new List<Tuple<BeamSectionLayoutMode, Border>>();

            var preview = new Canvas { MinHeight = 460, ClipToBounds = true };
            var previewScroll = new ScrollViewer { Content = preview, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

            // Section-only layout mode bar & geometry selector
            var sectionPresetBar = new StackPanel { Visibility = System.Windows.Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) };
            var layoutHeading = new TextBlock { Text = "MẪU TAG & DIM MẶT CẮT NGANG", FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 6) };
            layoutHeading.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            sectionPresetBar.Children.Add(layoutHeading);

            var cardGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            var cardDefs = new[]
            {
                Tuple.Create(BeamSectionLayoutMode.Legacy, "Gốc"),
                Tuple.Create(BeamSectionLayoutMode.Right, "Tag phải"),
                Tuple.Create(BeamSectionLayoutMode.Left, "Tag trái"),
                Tuple.Create(BeamSectionLayoutMode.Split, "Trên trái"),
                Tuple.Create(BeamSectionLayoutMode.Reverse, "Trên phải"),
                Tuple.Create(BeamSectionLayoutMode.Deep, "Dầm cao")
            };
            for (int i = 0; i < cardDefs.Length; i++) cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var geometryCombo = new ComboBox { Height = 28, Margin = new Thickness(2, 0, 2, 0) };
            geometryCombo.Items.Add("LPQ KC25 · Dầm 200 × 400 (Normal)");
            geometryCombo.Items.Add("Wide · Dầm 500 × 400");
            geometryCombo.Items.Add("Deep · Dầm 300 × 1200");
            geometryCombo.Items.Add("Layers · Dầm 300 × 600 (nhiều lớp)");
            geometryCombo.Items.Add("StressWide · Dầm 800 × 500");
            geometryCombo.SelectedIndex = 0;
            sectionPresetBar.Children.Add(cardGrid);
            sectionPresetBar.Children.Add(geometryCombo);

            // Build TabControl
            var tabControl = new TabControl { Margin = new Thickness(0, 10, 8, 0) };
            var drawingTab = new TabItem
            {
                Header = "Drawing",
                Content = MakeDrawingTab(cross, longitudinal, titleBlock, sheetNumber, sheetName, spotStyle, elevOffset, dimensions, multipleCross, pickSupports, create3D, rebarSchedule, existingSheetButton)
            };
            var detailTab = new TabItem
            {
                Header = "Detail",
                Content = MakeDetailTab(detailDimSpacing, detailBottomDimOffset, detailTopDimOffset, detailTagBelow, detailTagAbove, detailDimStyle, detailBreakLine, detailViewType, detailScale, detailViewTemplate, detailViewportType, detailMainTagLeft, detailMainTagRight, detailStirrupTagLeft, detailTagRebar, detailRebarBreak, detailViewName)
            };
            var sectionTab = new TabItem
            {
                Header = "Section",
                Content = MakeSectionTab(secAutoDeep, secDeepThreshold, secAutoSeparate, secTagRowGap, secDimSpacing, secTagOffset, secRowA, secRowB, secRowC, secRowD, secBreakOffset, secSideDimOffset, secBottomDimOffset, secDimStyle, secViewType, secScale, secViewTemplate, secViewportType, secSingleTagLeft, secGroupTagLeft, secStirrupTagLeft, secGroupTagRight, secSingleTagRight, secStirrupTagRight, secDrawBreak, secTagRebar, secSpotElev, secSlabDim, secViewName)
            };

            Func<string, Template> captureTemplate = name => CaptureTemplate(name,
                sheetNumber, sheetName, titleBlock, spotStyle, cross, longitudinal, dimensions, rebarSchedule, multipleCross, pickSupports, create3D, elevOffset,
                detailDimSpacing, detailBottomDimOffset, detailTopDimOffset, detailTagBelow, detailTagAbove, detailDimStyle, detailBreakLine, detailViewType, detailScale, detailViewTemplate, detailViewportType, detailMainTagLeft, detailMainTagRight, detailStirrupTagLeft, detailTagRebar, detailRebarBreak, detailViewName,
                currentLayoutMode, secAutoDeep, secDeepThreshold, secAutoSeparate, secTagRowGap, secDimSpacing, secTagOffset, secRowA, secRowB, secRowC, secRowD, secBreakOffset, secSideDimOffset, secBottomDimOffset, secDimStyle, secViewType, secScale, secViewTemplate, secViewportType, secSingleTagLeft, secGroupTagLeft, secStirrupTagLeft, secGroupTagRight, secSingleTagRight, secStirrupTagRight, secDrawBreak, secTagRebar, secSpotElev, secSlabDim, secViewName);

            Action<Template> applyTemplate = tpl =>
            {
                if (tpl == null) return;
                badgeTxt.Text = string.IsNullOrWhiteSpace(tpl.Name) ? "KStruct" : tpl.Name;
                sheetNumber.Text = tpl.SheetNumber ?? "KC-D01";
                sheetName.Text = tpl.SheetName ?? "Chi tiết dầm";
                SelectByLabel(titleBlock, tpl.TitleBlockName);
                SelectByLabel(spotStyle, tpl.SpotElevationStyleName);
                cross.IsChecked = tpl.CreateCross;
                longitudinal.IsChecked = tpl.CreateLongitudinal;
                dimensions.IsChecked = tpl.AddDimensions;
                rebarSchedule.IsChecked = tpl.AddRebarSchedule;
                multipleCross.IsChecked = tpl.CreateCrossForMany;
                pickSupports.IsChecked = tpl.PickSupportsForDim;
                create3D.IsChecked = tpl.Create3D;
                elevOffset.Text = Fmt(tpl.ElevationOffsetMm);

                detailDimSpacing.Text = FmtAlways(tpl.DetailDimSpacingPaperMm > 0 ? tpl.DetailDimSpacingPaperMm : 6);
                detailBottomDimOffset.Text = FmtAlways(tpl.DetailBottomDimOffsetMm > 0 ? tpl.DetailBottomDimOffsetMm : 550);
                detailTopDimOffset.Text = FmtAlways(tpl.DetailTopDimOffsetMm > 0 ? tpl.DetailTopDimOffsetMm : 500);
                detailTagBelow.Text = FmtAlways(tpl.DetailTagOffsetBelowMm > 0 ? tpl.DetailTagOffsetBelowMm : 200);
                detailTagAbove.Text = Fmt(tpl.DetailTagOffsetAboveMm);
                SelectByLabel(detailDimStyle, tpl.DetailDimensionStyleName);
                SelectByLabel(detailBreakLine, tpl.DetailBreakLineFamilyName);
                SelectByLabel(detailViewType, tpl.DetailSectionTypeName ?? tpl.SectionTypeName);
                detailScale.Text = Math.Max(1, tpl.DetailScale > 0 ? tpl.DetailScale : 25).ToString(CultureInfo.InvariantCulture);
                SelectByLabel(detailViewTemplate, tpl.DetailViewTemplateName);
                SelectByLabel(detailViewportType, tpl.DetailViewportTypeName);
                SelectByLabel(detailMainTagLeft, tpl.DetailMainBarTagLeftName);
                SelectByLabel(detailMainTagRight, tpl.DetailMainBarTagRightName);
                SelectByLabel(detailStirrupTagLeft, tpl.DetailStirrupTagLeftName);
                detailTagRebar.IsChecked = tpl.DetailTagReinforcement;
                detailRebarBreak.IsChecked = tpl.DetailRebarBreakSymbols;
                detailViewName.Text = string.IsNullOrWhiteSpace(tpl.DetailViewName) ? "CHI TIẾT DẦM {Mark}" : tpl.DetailViewName;

                currentLayoutMode = Enum.IsDefined(typeof(BeamSectionLayoutMode), tpl.SectionLayoutMode)
                    ? (BeamSectionLayoutMode)tpl.SectionLayoutMode : BeamSectionLayoutMode.Legacy;
                secAutoDeep.IsChecked = tpl.AutoDeepBeam;
                secDeepThreshold.Text = FmtAlways(tpl.DeepBeamThresholdMm >= 300 ? tpl.DeepBeamThresholdMm : 1200);
                secAutoSeparate.IsChecked = tpl.AutoSeparateTags;
                secTagRowGap.Text = FmtAlways(Math.Max(0, tpl.SectionTagRowGapPaperMm));
                secDimSpacing.Text = FmtAlways(tpl.SectionDimSpacingPaperMm > 0 ? tpl.SectionDimSpacingPaperMm : 6);
                secTagOffset.Text = FmtAlways(tpl.SectionTagOffsetMm > 0 ? tpl.SectionTagOffsetMm : 120);
                secRowA.Text = Fmt(tpl.TagRowAOffsetMm);
                secRowB.Text = Fmt(tpl.TagRowBOffsetMm);
                secRowC.Text = Fmt(tpl.TagRowCOffsetMm);
                secRowD.Text = Fmt(tpl.TagRowDOffsetMm);
                secBreakOffset.Text = FmtAlways(Math.Max(0, tpl.BreakLineOffsetMm));
                secSideDimOffset.Text = FmtAlways(Math.Max(0, tpl.SectionSideDimOffsetMm));
                secBottomDimOffset.Text = FmtAlways(Math.Max(0, tpl.SectionBottomDimOffsetMm));
                SelectByLabel(secDimStyle, tpl.SectionDimensionStyleName);
                SelectByLabel(secViewType, tpl.SectionViewTypeName ?? tpl.SectionTypeName);
                secScale.Text = Math.Max(1, tpl.SectionScale > 0 ? tpl.SectionScale : 25).ToString(CultureInfo.InvariantCulture);
                SelectByLabel(secViewTemplate, tpl.SectionViewTemplateName);
                SelectByLabel(secViewportType, tpl.SectionViewportTypeName);
                SelectByLabel(secSingleTagLeft, tpl.SectionSingleBarTagLeftName);
                SelectByLabel(secGroupTagLeft, tpl.SectionGroupedBarTagLeftName);
                SelectByLabel(secStirrupTagLeft, tpl.SectionStirrupTagLeftName);
                SelectByLabel(secGroupTagRight, tpl.SectionGroupedBarTagRightName);
                SelectByLabel(secSingleTagRight, tpl.SectionSingleBarTagRightName);
                SelectByLabel(secStirrupTagRight, tpl.SectionStirrupTagRightName);
                secDrawBreak.IsChecked = tpl.SectionDrawBreakLines;
                secTagRebar.IsChecked = tpl.SectionTagReinforcement;
                secSpotElev.IsChecked = tpl.SectionSpotElevations;
                secSlabDim.IsChecked = tpl.SectionSlabThicknessDims;
                secViewName.Text = string.IsNullOrWhiteSpace(tpl.SectionViewName) ? "MC {Index}-{Index}" : tpl.SectionViewName;
            };

            // ---------------- PREVIEW BUILDER ----------------
            Document previewDoc = catalog.SectionTypes.FirstOrDefault()?.Document ?? catalog.TitleBlocks.FirstOrDefault()?.Document;
            ProjectTagSnapshot beamProjectTags = RevitProjectTagCatalog.ReadForCategory(previewDoc, BuiltInCategory.OST_StructuralFramingTags);

            Func<BeamDrawingPreviewInput> buildPreviewInput = () =>
            {
                BeamPreviewMode mode = tabControl.SelectedItem == detailTab ? BeamPreviewMode.Detail
                    : (tabControl.SelectedItem == sectionTab ? BeamPreviewMode.Section : BeamPreviewMode.Sheet);
                double ds, db, dtb, dta, dScale, dth, sGap, sDim, sTag, rA, rB, rC, rD, brOff, sSide, sBot, sScale, elOff;
                TryParseNumber(detailDimSpacing.Text, out ds, true);
                TryParseNumber(detailBottomDimOffset.Text, out db, true);
                TryParseNumber(detailTagBelow.Text, out dtb, true);
                TryParseNumber(detailTagAbove.Text, out dta, true);
                TryParseNumber(detailScale.Text, out dScale, true);
                TryParseNumber(secDeepThreshold.Text, out dth, true);
                TryParseNumber(secTagRowGap.Text, out sGap, true);
                TryParseNumber(secDimSpacing.Text, out sDim, true);
                TryParseNumber(secTagOffset.Text, out sTag, true);
                TryParseNumber(secRowA.Text, out rA, true);
                TryParseNumber(secRowB.Text, out rB, true);
                TryParseNumber(secRowC.Text, out rC, true);
                TryParseNumber(secRowD.Text, out rD, true);
                TryParseNumber(secBreakOffset.Text, out brOff, true);
                TryParseNumber(secSideDimOffset.Text, out sSide, true);
                TryParseNumber(secBottomDimOffset.Text, out sBot, true);
                TryParseNumber(secScale.Text, out sScale, true);
                TryParseNumber(elevOffset.Text, out elOff, true);

                return new BeamDrawingPreviewInput
                {
                    SheetNumber = sheetNumber.Text,
                    SheetName = sheetName.Text,
                    TitleBlockLabel = (titleBlock.SelectedItem as TypeChoice)?.Label,
                    CreateLongitudinal = longitudinal.IsChecked == true,
                    CreateCross = cross.IsChecked == true,
                    AddDimensions = dimensions.IsChecked == true,
                    Create3D = create3D.IsChecked == true,
                    ElevationOffsetMm = elOff,
                    ProjectTags = beamProjectTags,
                    Model = catalog.SelectedBeamPreview,
                    IsDark = isDark,
                    PreviewMode = mode,
                    SectionLayoutMode = currentLayoutMode,
                    GeometryCase = currentGeometryCase,
                    DetailScale = dScale >= 1 ? (int)Math.Round(dScale) : 25,
                    DetailDimSpacingPaperMm = ds > 0 ? ds : 6,
                    DetailBottomDimOffsetMm = db > 0 ? db : 550,
                    DetailTagOffsetBelowMm = dtb > 0 ? dtb : 200,
                    DetailTagOffsetAboveMm = dta > 0 ? dta : 0,
                    DetailTagReinforcement = detailTagRebar.IsChecked == true,
                    DetailRebarBreakSymbols = detailRebarBreak.IsChecked == true,
                    SectionScale = sScale >= 1 ? (int)Math.Round(sScale) : 25,
                    AutoDeepBeam = secAutoDeep.IsChecked == true,
                    DeepBeamThresholdMm = dth >= 300 ? dth : 1200,
                    AutoSeparateTags = secAutoSeparate.IsChecked == true,
                    SectionTagRowGapPaperMm = Math.Max(0, sGap),
                    SectionDimSpacingPaperMm = sDim > 0 ? sDim : 6,
                    SectionTagOffsetMm = sTag > 0 ? sTag : 120,
                    TagRowAOffsetMm = Math.Max(0, rA),
                    TagRowBOffsetMm = Math.Max(0, rB),
                    TagRowCOffsetMm = Math.Max(0, rC),
                    TagRowDOffsetMm = Math.Max(0, rD),
                    BreakLineOffsetMm = Math.Max(0, brOff),
                    SectionSideDimOffsetMm = sSide > 0 ? sSide : 200,
                    SectionBottomDimOffsetMm = sBot > 0 ? sBot : 200,
                    SectionDrawBreakLines = secDrawBreak.IsChecked == true,
                    SectionTagReinforcement = secTagRebar.IsChecked == true,
                    SectionSpotElevations = secSpotElev.IsChecked == true,
                    SectionSlabThicknessDims = secSlabDim.IsChecked == true
                };
            };

            Action refreshCardStyles = () =>
            {
                foreach (var entry in layoutCards)
                {
                    bool selected = entry.Item1 == currentLayoutMode;
                    entry.Item2.BorderBrush = selected
                        ? RevitDraftingPrimitives.Brush(isDark ? "#38BDF8" : "#0F766E")
                        : RevitDraftingPrimitives.Brush(isDark ? "#334155" : "#CBD5E1");
                    entry.Item2.BorderThickness = new Thickness(selected ? 1.8 : 1.0);
                    entry.Item2.Background = selected
                        ? RevitDraftingPrimitives.Brush(isDark ? "#0C4A6E" : "#F0FDFA")
                        : RevitDraftingPrimitives.Brush(isDark ? "#1E293B" : "#FFFFFF");
                }
            };

            Action draw = () =>
            {
                sectionPresetBar.Visibility = tabControl.SelectedItem == sectionTab
                    ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
                refreshCardStyles();
                RevitBeamDrawingPreviewRenderer.Render(preview, buildPreviewInput());
            };

            // Build the 6 visual layout selector cards
            for (int i = 0; i < cardDefs.Length; i++)
            {
                var modeVal = cardDefs[i].Item1;
                var labelVal = cardDefs[i].Item2;
                var thumb = new Canvas { Width = 44, Height = 26, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) };
                RevitBeamDrawingPreviewRenderer.RenderLayoutThumbnail(thumb, modeVal, isDark);
                var caption = new TextBlock { Text = labelVal, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 2, 0, 0) };
                caption.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                var cardBody = new StackPanel();
                cardBody.Children.Add(thumb);
                cardBody.Children.Add(caption);
                var card = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(4),
                    Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Child = cardBody
                };
                card.MouseLeftButtonUp += (s, e) => { currentLayoutMode = modeVal; draw(); };
                Grid.SetColumn(card, i);
                cardGrid.Children.Add(card);
                layoutCards.Add(Tuple.Create(modeVal, card));
            }
            geometryCombo.SelectionChanged += (s, e) =>
            {
                if (geometryCombo.SelectedIndex >= 0 && geometryCombo.SelectedIndex <= 4)
                {
                    currentGeometryCase = (BeamPreviewGeometryCase)geometryCombo.SelectedIndex;
                    draw();
                }
            };

            var templatesTab = new TabItem
            {
                Header = "Mẫu đã lưu",
                Content = MakeTemplateTab(window, captureTemplate, tpl => { applyTemplate(tpl); draw(); })
            };
            tabControl.Items.Add(drawingTab);
            tabControl.Items.Add(detailTab);
            tabControl.Items.Add(sectionTab);
            tabControl.Items.Add(templatesTab);

            // Layout body
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(tabControl, 0);
            body.Children.Add(tabControl);

            var previewCard = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14), Margin = new Thickness(8, 10, 10, 0) };
            previewCard.SetResourceReference(Border.BackgroundProperty, "ThemeCard");
            previewCard.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            var previewGrid = new Grid();
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var previewHeader = new DockPanel { Margin = new Thickness(2, 2, 2, 10) };
            var enlargeBtn = MakeButton("Phóng to bản vẽ", 132);
            enlargeBtn.Height = 26;
            enlargeBtn.Click += (s, e) => ShowEnlargedPreview(window, buildPreviewInput(), isDark);
            DockPanel.SetDock(enlargeBtn, Dock.Right);
            previewHeader.Children.Add(enlargeBtn);
            var previewHeading = new TextBlock { Text = "XEM TRƯỚC BỐ TRÍ", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            previewHeading.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            previewHeader.Children.Add(previewHeading);
            previewGrid.Children.Add(previewHeader);

            Grid.SetRow(sectionPresetBar, 1); previewGrid.Children.Add(sectionPresetBar);
            Grid.SetRow(previewScroll, 2); previewGrid.Children.Add(previewScroll);
            var footnote = new TextBlock { Text = "Sơ đồ minh họa; không theo tỷ lệ. Family tag và hình học thực tế được lấy từ model.", Margin = new Thickness(2, 10, 2, 2) };
            footnote.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            Grid.SetRow(footnote, 3); previewGrid.Children.Add(footnote);
            previewCard.Child = previewGrid;
            Grid.SetColumn(previewCard, 1);
            body.Children.Add(previewCard);

            // Header & Footer
            var root = new DockPanel { Margin = new Thickness(8) };
            var headerDock = new DockPanel { Margin = new Thickness(10, 5, 10, 7) };
            var themeSelector = new ComboBox { Width = 138, Height = 28, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 4, 0, 0) };
            themeSelector.Items.Add("Giao diện Sáng");
            themeSelector.Items.Add("Giao diện Tối");
            themeSelector.SelectedIndex = isDark ? 1 : 0;
            DockPanel.SetDock(themeSelector, Dock.Right);
            headerDock.Children.Add(themeSelector);

            var header = new StackPanel();
            var titleTxt = new TextBlock { Text = "Bản vẽ dầm", FontSize = 22, FontWeight = FontWeights.SemiBold };
            titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            var subTxt = new TextBlock { Text = "Cấu hình bản vẽ • Xem trước trực quan", Margin = new Thickness(0, 3, 0, 0) };
            subTxt.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            header.Children.Add(titleTxt);
            header.Children.Add(subTxt);
            header.Children.Add(badgeTxt);
            headerDock.Children.Add(header);
            DockPanel.SetDock(headerDock, Dock.Top);
            root.Children.Add(headerDock);

            var footer = new DockPanel { Margin = new Thickness(8, 10, 8, 3), LastChildFill = false };
            var brand = new TextBlock { Text = "KSTRUCT · Beam documentation", VerticalAlignment = VerticalAlignment.Center };
            brand.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            DockPanel.SetDock(brand, Dock.Left);
            footer.Children.Add(brand);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = MakeButton("Đóng", 76);
            var apply = MakeButton("Áp dụng", 98);
            ApplyAccentStyle(apply);
            buttons.Children.Add(cancel);
            buttons.Children.Add(apply);
            DockPanel.SetDock(buttons, Dock.Right);
            footer.Children.Add(buttons);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);
            root.Children.Add(body);

            window.Content = root;
            new WindowInteropHelper(window).Owner = owner;

            // Wire live preview updates
            themeSelector.SelectionChanged += (s, e) =>
            {
                isDark = themeSelector.SelectedIndex == 1;
                FootingDrawingTheme.ApplyPalette(window.Resources, isDark);
                FootingDrawingTheme.SaveIsDark(isDark);
                foreach (var entry in layoutCards)
                {
                    if (entry.Item2.Child is StackPanel sp && sp.Children.Count > 0 && sp.Children[0] is Canvas c)
                        RevitBeamDrawingPreviewRenderer.RenderLayoutThumbnail(c, entry.Item1, isDark);
                }
                draw();
            };
            var lastUsed = ReadLastUsed();
            if (lastUsed != null) applyTemplate(lastUsed);
            EnsureValidDefaultTagSelection(detailMainTagLeft, -1, false, "A3_T_RT_SL&DK_BOT", "RT_SL&DK", "(SL)");
            EnsureValidDefaultTagSelection(detailMainTagRight, 1, false, "A3_P_RT_SL&DK_BOT", "RT_SL&DK", "(SL)");
            EnsureValidDefaultTagSelection(detailStirrupTagLeft, -1, true, "A3_T_RT_DK&KC_MID", "RT_DK&KC_MID", "DK&KC", "(KC)", "Stirrup", "Đai", "Dai");
            EnsureValidDefaultTagSelection(secSingleTagLeft, -1, false, "A3_T_RT_SL&DK_BOT", "RT_SL&DK", "(SL)");
            EnsureValidDefaultTagSelection(secSingleTagRight, 1, false, "A3_P_RT_SL&DK_BOT", "RT_SL&DK", "(SL)");
            EnsureValidDefaultTagSelection(secStirrupTagLeft, -1, true, "A3_T_RT_DK&KC_BOT", "RT_DK&KC_BOT", "DK&KC", "(KC)", "Stirrup", "Đai", "Dai");
            EnsureValidDefaultTagSelection(secStirrupTagRight, 1, true, "A3_P_RT_DK&KC_BOT", "RT_DK&KC_BOT", "DK&KC", "(KC)", "Stirrup", "Đai", "Dai");
            window.Loaded += (s, e) => draw();
            window.SizeChanged += (s, e) => draw();
            tabControl.SelectionChanged += (s, e) => draw();
            titleBlock.SelectionChanged += (s, e) => draw();
            sheetNumber.TextChanged += (s, e) => draw();
            sheetName.TextChanged += (s, e) => draw();
            foreach (var cb in new[] { cross, longitudinal, dimensions, create3D, detailTagRebar, detailRebarBreak, secAutoDeep, secAutoSeparate, secDrawBreak, secTagRebar, secSpotElev, secSlabDim })
            {
                cb.Checked += (s, e) => draw();
                cb.Unchecked += (s, e) => draw();
            }
            foreach (var tb in new[] { detailDimSpacing, detailBottomDimOffset, detailTopDimOffset, detailTagBelow, detailTagAbove, detailScale, secDeepThreshold, secTagRowGap, secDimSpacing, secTagOffset, secRowA, secRowB, secRowC, secRowD, secBreakOffset, secSideDimOffset, secBottomDimOffset, secScale })
            {
                tb.TextChanged += (s, e) => draw();
            }

            cancel.Click += (s, e) => window.DialogResult = false;
            BeamDocumentationOptions result = null;
            apply.Click += (s, e) =>
            {
                if (cross.IsChecked != true && longitudinal.IsChecked != true && create3D.IsChecked != true)
                {
                    MessageBox.Show(window, "Chọn ít nhất một loại mặt cắt hoặc view 3D.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!TryParseNumber(elevOffset.Text, out double elMm, true))
                {
                    MessageBox.Show(window, "Cao độ cách dầm (mm) phải là số.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!TryParseNumber(detailScale.Text, out double dSc) || dSc < 1 || dSc > 24000 ||
                    !TryParseNumber(secScale.Text, out double sSc) || sSc < 1 || sSc > 24000)
                {
                    MessageBox.Show(window, "Tỷ lệ Detail và Section phải nằm trong khoảng 1 đến 24000.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!TryParseNumber(secDeepThreshold.Text, out double deepMm) || deepMm < 300)
                {
                    MessageBox.Show(window, "Ngưỡng chiều cao dầm cao phải là số >= 300 mm.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!TryParseNumber(secTagRowGap.Text, out double tagGap) || tagGap < 0 ||
                    !TryParseNumber(detailDimSpacing.Text, out double dDimSp) || dDimSp < 0 ||
                    !TryParseNumber(secDimSpacing.Text, out double sDimSp) || sDimSp < 0)
                {
                    MessageBox.Show(window, "Khoảng cách dim và khe hàng tag phải là số không âm.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!TryParseNumber(detailBottomDimOffset.Text, out double dBotDim, true) ||
                    !TryParseNumber(detailTopDimOffset.Text, out double dTopDim, true) ||
                    !TryParseNumber(detailTagBelow.Text, out double dTagBelow, true) ||
                    !TryParseNumber(detailTagAbove.Text, out double dTagAbove, true) ||
                    !TryParseNumber(secTagOffset.Text, out double sTagOff, true) ||
                    !TryParseNumber(secRowA.Text, out double rowA, true) ||
                    !TryParseNumber(secRowB.Text, out double rowB, true) ||
                    !TryParseNumber(secRowC.Text, out double rowC, true) ||
                    !TryParseNumber(secRowD.Text, out double rowD, true) ||
                    !TryParseNumber(secBreakOffset.Text, out double brOff, true) ||
                    !TryParseNumber(secSideDimOffset.Text, out double sSideOff, true) ||
                    !TryParseNumber(secBottomDimOffset.Text, out double sBotOff, true))
                {
                    MessageBox.Show(window, "Vui lòng kiểm tra lại các giá trị số ở tab Detail và Section.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string sNum = sheetNumber.Text?.Trim();
                string sNam = sheetName.Text?.Trim();
                var chosenTb = (titleBlock.SelectedItem as TypeChoice)?.Value as FamilySymbol;
                var chosenDetailType = (detailViewType.SelectedItem as TypeChoice)?.Value as ViewFamilyType ?? catalog.SectionTypes.FirstOrDefault();
                var chosenSecType = (secViewType.SelectedItem as TypeChoice)?.Value as ViewFamilyType ?? catalog.SectionTypes.FirstOrDefault();
                if (chosenTb == null || chosenDetailType == null || chosenSecType == null ||
                    string.IsNullOrWhiteSpace(sNum) || string.IsNullOrWhiteSpace(sNam))
                {
                    MessageBox.Show(window, "Chọn khung tên, loại view Detail/Section và nhập đầy đủ số/tên bản vẽ.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var dTagL = (detailMainTagLeft.SelectedItem as TypeChoice)?.Value as FamilySymbol;
                var sTagL = (secSingleTagLeft.SelectedItem as TypeChoice)?.Value as FamilySymbol;
                result = new BeamDocumentationOptions
                {
                    SectionType = chosenSecType,
                    TitleBlock = chosenTb,
                    CreateCross = cross.IsChecked == true,
                    CreateLongitudinal = longitudinal.IsChecked == true,
                    AddDimensions = dimensions.IsChecked == true,
                    AddRebarTags = detailTagRebar.IsChecked == true || secTagRebar.IsChecked == true,
                    RebarTagSymbol = dTagL ?? sTagL ?? catalog.RebarTagSymbols.FirstOrDefault(),
                    AddRebarSchedule = rebarSchedule.IsChecked == true,
                    CreateCrossForMany = multipleCross.IsChecked == true,
                    PickSupportsForDim = pickSupports.IsChecked == true,
                    Create3D = create3D.IsChecked == true,
                    ExistingSheetId = existingSheetId,
                    SheetNumber = sNum,
                    SheetName = sNam,
                    SpotElevationStyle = (spotStyle.SelectedItem as TypeChoice)?.Value as SpotDimensionType,
                    ElevationOffsetMm = elMm,

                    DetailDimSpacingPaperMm = dDimSp,
                    DetailBottomDimOffsetMm = dBotDim,
                    DetailTopDimOffsetMm = dTopDim > 0 ? dTopDim : 500,
                    DetailTagOffsetBelowMm = dTagBelow,
                    DetailTagOffsetAboveMm = dTagAbove,
                    DetailDimensionStyle = (detailDimStyle.SelectedItem as TypeChoice)?.Value as DimensionType,
                    DetailBreakLineFamily = (detailBreakLine.SelectedItem as TypeChoice)?.Value as FamilySymbol,
                    DetailSectionType = chosenDetailType,
                    DetailScale = (int)Math.Round(dSc),
                    DetailViewTemplate = (detailViewTemplate.SelectedItem as TypeChoice)?.Value as ViewSection,
                    DetailViewportType = (detailViewportType.SelectedItem as TypeChoice)?.Value as ElementType,
                    DetailMainBarTagLeft = dTagL,
                    DetailMainBarTagRight = (detailMainTagRight.SelectedItem as TypeChoice)?.Value as FamilySymbol,
                    DetailStirrupTagLeft = (detailStirrupTagLeft.SelectedItem as TypeChoice)?.Value as FamilySymbol,
                    DetailTagReinforcement = detailTagRebar.IsChecked == true,
                    DetailRebarBreakSymbols = detailRebarBreak.IsChecked == true,
                    DetailViewName = detailViewName.Text?.Trim(),

                    SectionLayoutMode = currentLayoutMode,
                    AutoDeepBeam = secAutoDeep.IsChecked == true,
                    DeepBeamThresholdMm = deepMm,
                    AutoSeparateTags = secAutoSeparate.IsChecked == true,
                    SectionTagRowGapPaperMm = tagGap,
                    SectionDimSpacingPaperMm = sDimSp,
                    SectionTagOffsetMm = sTagOff,
                    TagRowAOffsetMm = rowA,
                    TagRowBOffsetMm = rowB,
                    TagRowCOffsetMm = rowC,
                    TagRowDOffsetMm = rowD,
                    BreakLineOffsetMm = brOff,
                    SectionSideDimOffsetMm = sSideOff,
                    SectionBottomDimOffsetMm = sBotOff,
                    SectionDimensionStyle = (secDimStyle.SelectedItem as TypeChoice)?.Value as DimensionType,
                    SectionViewType = chosenSecType,
                    SectionScale = (int)Math.Round(sSc),
                    SectionViewTemplate = (secViewTemplate.SelectedItem as TypeChoice)?.Value as ViewSection,
                    SectionViewportType = (secViewportType.SelectedItem as TypeChoice)?.Value as ElementType,
                    SectionSingleBarTagLeft = sTagL,
                    SectionGroupedBarTagLeft = (secGroupTagLeft.SelectedItem as TypeChoice)?.Value as MultiReferenceAnnotationType,
                    SectionStirrupTagLeft = (secStirrupTagLeft.SelectedItem as TypeChoice)?.Value as FamilySymbol,
                    SectionGroupedBarTagRight = (secGroupTagRight.SelectedItem as TypeChoice)?.Value as MultiReferenceAnnotationType,
                    SectionSingleBarTagRight = (secSingleTagRight.SelectedItem as TypeChoice)?.Value as FamilySymbol,
                    SectionStirrupTagRight = (secStirrupTagRight.SelectedItem as TypeChoice)?.Value as FamilySymbol,
                    SectionDrawBreakLines = secDrawBreak.IsChecked == true,
                    SectionTagReinforcement = secTagRebar.IsChecked == true,
                    SectionSpotElevations = secSpotElev.IsChecked == true,
                    SectionSlabThicknessDims = secSlabDim.IsChecked == true,
                    SectionViewName = secViewName.Text?.Trim()
                };
                WriteLastUsed(captureTemplate(badgeTxt.Text));
                window.DialogResult = true;
            };
            return window.ShowDialog() == true ? result : null;
        }

        private static UIElement MakeDrawingTab(CheckBox cross, CheckBox longitudinal, ComboBox titleBlock, TextBox number, TextBox name,
            ComboBox spotStyle, TextBox elevOffset, CheckBox dimensions, CheckBox many, CheckBox pickSupports, CheckBox threeD,
            CheckBox rebarSchedule, Button existingSheetButton)
        {
            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(cross);
            panel.Children.Add(longitudinal);
            panel.Children.Add(Label("Khung tên")); panel.Children.Add(titleBlock);
            panel.Children.Add(Label("Số bản vẽ")); panel.Children.Add(number);
            panel.Children.Add(Label("Tên bản vẽ")); panel.Children.Add(name);
            panel.Children.Add(Label("Kiểu cao độ")); panel.Children.Add(spotStyle);
            panel.Children.Add(Label("Cao độ cách dầm (mm)")); panel.Children.Add(elevOffset);
            panel.Children.Add(dimensions);
            panel.Children.Add(many);
            panel.Children.Add(pickSupports);
            panel.Children.Add(threeD);
            panel.Children.Add(rebarSchedule);
            panel.Children.Add(existingSheetButton);
            return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static UIElement MakeDetailTab(TextBox dimSpacing, TextBox bottomDimOffset, TextBox topDimOffset, TextBox tagBelow, TextBox tagAbove,
            ComboBox dimStyle, ComboBox breakLine, ComboBox viewType, TextBox scale, ComboBox viewTemplate, ComboBox viewportType,
            ComboBox mainTagLeft, ComboBox mainTagRight, ComboBox stirrupTagLeft, CheckBox tagRebar, CheckBox rebarBreak, TextBox viewName)
        {
            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(Label("Khoảng cách hai dim (mm giấy)")); panel.Children.Add(dimSpacing);
            panel.Children.Add(Label("Dim dưới cách dầm (mm)")); panel.Children.Add(bottomDimOffset);
            panel.Children.Add(Label("Dim trên cách dầm (mm)")); panel.Children.Add(topDimOffset);
            panel.Children.Add(Label("Tag cách dầm - phía dưới (mm)")); panel.Children.Add(tagBelow);
            panel.Children.Add(Label("Tag cách dầm - phía trên (mm, 0 = tự động)")); panel.Children.Add(tagAbove);
            panel.Children.Add(Label("Kiểu dim")); panel.Children.Add(dimStyle);
            panel.Children.Add(Label("Family đường ngắt")); panel.Children.Add(breakLine);
            panel.Children.Add(Label("Loại view")); panel.Children.Add(viewType);
            panel.Children.Add(Label("Tỷ lệ 1 :")); panel.Children.Add(scale);
            panel.Children.Add(Label("View template")); panel.Children.Add(viewTemplate);
            panel.Children.Add(Label("Kiểu viewport")); panel.Children.Add(viewportType);
            panel.Children.Add(Label("Tag thép chủ — trái")); panel.Children.Add(mainTagLeft);
            panel.Children.Add(Label("Tag thép chủ — phải")); panel.Children.Add(mainTagRight);
            panel.Children.Add(Label("Tag đai — trái")); panel.Children.Add(stirrupTagLeft);
            panel.Children.Add(tagRebar);
            panel.Children.Add(rebarBreak);
            panel.Children.Add(Label("Tên mặt cắt dọc")); panel.Children.Add(viewName);
            return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static UIElement MakeSectionTab(CheckBox autoDeep, TextBox deepThreshold, CheckBox autoSeparate, TextBox tagRowGap,
            TextBox dimSpacing, TextBox tagOffset, TextBox rowA, TextBox rowB, TextBox rowC, TextBox rowD,
            TextBox breakOffset, TextBox sideDimOffset, TextBox bottomDimOffset, ComboBox dimStyle, ComboBox viewType,
            TextBox scale, ComboBox viewTemplate, ComboBox viewportType, ComboBox singleTagLeft, ComboBox groupTagLeft,
            ComboBox stirrupTagLeft, ComboBox groupTagRight, ComboBox singleTagRight, ComboBox stirrupTagRight,
            CheckBox drawBreak, CheckBox tagRebar, CheckBox spotElev, CheckBox slabDim, TextBox viewName)
        {
            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(autoDeep);
            panel.Children.Add(Label("Áp dụng khi chiều cao từ (mm)")); panel.Children.Add(deepThreshold);
            panel.Children.Add(autoSeparate);
            panel.Children.Add(Label("Khe giữa các hàng tag (mm giấy)")); panel.Children.Add(tagRowGap);
            panel.Children.Add(Label("Khoảng cách hai dim (mm giấy)")); panel.Children.Add(dimSpacing);
            panel.Children.Add(Label("Tag cách dầm (mm)")); panel.Children.Add(tagOffset);
            panel.Children.Add(Label("A - hàng tag thép thứ 2 phía trên, cách mặt dầm (mm, 0 = tự động)")); panel.Children.Add(rowA);
            panel.Children.Add(Label("B - hàng tag thép thứ 1 phía trên, cách mặt dầm (mm, 0 = tự động)")); panel.Children.Add(rowB);
            panel.Children.Add(Label("C - hàng tag thép thứ 2 phía dưới, cách mặt dầm (mm, 0 = tự động)")); panel.Children.Add(rowC);
            panel.Children.Add(Label("D - hàng tag thép thứ 1 phía dưới, cách mặt dầm (mm, 0 = tự động)")); panel.Children.Add(rowD);
            panel.Children.Add(Label("Đường ngắt cách dầm (mm)")); panel.Children.Add(breakOffset);
            panel.Children.Add(Label("Dim bên cách dầm (mm)")); panel.Children.Add(sideDimOffset);
            panel.Children.Add(Label("Dim dưới cách dầm (mm)")); panel.Children.Add(bottomDimOffset);
            panel.Children.Add(Label("Kiểu dim")); panel.Children.Add(dimStyle);
            panel.Children.Add(Label("Loại view")); panel.Children.Add(viewType);
            panel.Children.Add(Label("Tỷ lệ 1 :")); panel.Children.Add(scale);
            panel.Children.Add(Label("View template")); panel.Children.Add(viewTemplate);
            panel.Children.Add(Label("Kiểu viewport")); panel.Children.Add(viewportType);
            panel.Children.Add(Label("Tag thép đơn — trái")); panel.Children.Add(singleTagLeft);
            panel.Children.Add(Label("Tag nhóm thép — trái")); panel.Children.Add(groupTagLeft);
            panel.Children.Add(Label("Tag đai — trái")); panel.Children.Add(stirrupTagLeft);
            panel.Children.Add(Label("Tag nhóm thép — phải")); panel.Children.Add(groupTagRight);
            panel.Children.Add(Label("Tag thép đơn — phải")); panel.Children.Add(singleTagRight);
            panel.Children.Add(Label("Tag đai — phải")); panel.Children.Add(stirrupTagRight);
            panel.Children.Add(drawBreak);
            panel.Children.Add(tagRebar);
            panel.Children.Add(spotElev);
            panel.Children.Add(slabDim);
            panel.Children.Add(Label("Tên mặt cắt ngang")); panel.Children.Add(viewName);
            return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static UIElement MakeTemplateTab(Window owner, Func<string, Template> capture, Action<Template> apply)
        {
            var panel = new StackPanel { Margin = new Thickness(12) };
            var list = new ListBox { Height = 200, Margin = new Thickness(3, 0, 3, 10) };
            var templateName = MakeTextBox("BS-A1-25-BEAM-DX");
            var addBtn = MakeButton("Thêm", 56);
            var updateBtn = MakeButton("Cập Nhật", 72);
            var deleteBtn = MakeButton("Xóa", 48);
            var loadBtn = MakeButton("Tải vào", 62);
            var exportBtn = MakeButton("Xuất", 50);
            var upBtn = MakeButton("↑", 30);
            var downBtn = MakeButton("↓", 30);

            var btnWrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var b in new[] { addBtn, updateBtn, deleteBtn, loadBtn, exportBtn, upBtn, downBtn })
            {
                b.Margin = new Thickness(2);
                b.Padding = new Thickness(4, 2, 4, 2);
                btnWrap.Children.Add(b);
            }

            List<Template> items = ReadTemplates();
            if (items.Count == 0)
            {
                foreach (string seed in new[] { "BS-A1-25-BEAM-DX", "BS-A1-25-BEAM-DY", "BS-A2-25-BEAM-DX", "BS-A2-25-BEAM-DY", "BS-A3-25-BEAM-DX", "BS-A3-25-BEAM-DY" })
                    items.Add(new Template { Name = seed });
            }

            Action syncButtons = () =>
            {
                bool hasName = !string.IsNullOrWhiteSpace(templateName.Text);
                addBtn.IsEnabled = hasName;
                updateBtn.IsEnabled = hasName && list.SelectedIndex >= 0;
                deleteBtn.IsEnabled = list.SelectedIndex >= 0;
                upBtn.IsEnabled = list.SelectedIndex > 0;
                downBtn.IsEnabled = list.SelectedIndex >= 0 && list.SelectedIndex < items.Count - 1;
            };

            Action<int> reload = selectIdx =>
            {
                list.Items.Clear();
                foreach (var x in items) list.Items.Add(x.Name);
                if (items.Count > 0)
                    list.SelectedIndex = Math.Max(0, Math.Min(items.Count - 1, selectIdx));
                syncButtons();
            };

            templateName.TextChanged += (s, e) => syncButtons();
            list.SelectionChanged += (s, e) =>
            {
                if (list.SelectedIndex >= 0 && list.SelectedIndex < items.Count)
                {
                    var tpl = items[list.SelectedIndex];
                    templateName.Text = tpl.Name;
                    apply(tpl);
                }
                syncButtons();
            };
            addBtn.Click += (s, e) =>
            {
                string n = templateName.Text?.Trim();
                if (string.IsNullOrWhiteSpace(n)) return;
                items.RemoveAll(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
                items.Add(capture(n));
                WriteTemplates(items);
                reload(items.Count - 1);
            };
            updateBtn.Click += (s, e) =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= items.Count) return;
                string n = templateName.Text?.Trim();
                if (string.IsNullOrWhiteSpace(n)) return;
                int idx = list.SelectedIndex;
                items[idx] = capture(n);
                WriteTemplates(items);
                reload(idx);
            };
            deleteBtn.Click += (s, e) =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= items.Count) return;
                int idx = list.SelectedIndex;
                items.RemoveAt(idx);
                WriteTemplates(items);
                reload(Math.Max(0, idx - 1));
            };
            upBtn.Click += (s, e) =>
            {
                int idx = list.SelectedIndex;
                if (idx <= 0) return;
                var tmp = items[idx - 1]; items[idx - 1] = items[idx]; items[idx] = tmp;
                WriteTemplates(items);
                reload(idx - 1);
            };
            downBtn.Click += (s, e) =>
            {
                int idx = list.SelectedIndex;
                if (idx < 0 || idx >= items.Count - 1) return;
                var tmp = items[idx + 1]; items[idx + 1] = items[idx]; items[idx] = tmp;
                WriteTemplates(items);
                reload(idx + 1);
            };
            loadBtn.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "JSON / XML Beam Template (*.json;*.xml)|*.json;*.xml|JSON (*.json)|*.json|XML (*.xml)|*.xml|All files (*.*)|*.*", Title = "Tải mẫu thiết lập bản vẽ dầm" };
                if (dlg.ShowDialog(owner) == true)
                {
                    var loaded = ReadTemplatesFrom(dlg.FileName);
                    if (loaded.Count > 0)
                    {
                        items = loaded;
                        WriteTemplates(items);
                        reload(0);
                    }
                    else MessageBox.Show(owner, "Không đọc được mẫu từ tệp đã chọn.", "KStruct - Bản vẽ dầm", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            exportBtn.Click += (s, e) =>
            {
                var dlg = new SaveFileDialog { Filter = "JSON Beam Template (*.json)|*.json|XML Beam Template (*.xml)|*.xml", DefaultExt = ".json", FileName = "BeamDrawingPresets.json", Title = "Xuất mẫu thiết lập bản vẽ dầm" };
                if (dlg.ShowDialog(owner) == true)
                    WriteTemplatesTo(dlg.FileName, items);
            };

            reload(0);
            panel.Children.Add(list);
            panel.Children.Add(templateName);
            panel.Children.Add(btnWrap);
            return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static void ShowEnlargedPreview(Window owner, BeamDrawingPreviewInput input, bool isDark)
        {
            var win = new Window
            {
                Title = "Phóng to bản vẽ dầm — Xem trước",
                Owner = owner,
                Width = 1120,
                Height = 760,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            FootingDrawingTheme.ApplyPalette(win.Resources, isDark);
            var canvas = new Canvas { ClipToBounds = true };
            win.Content = canvas;
            win.Loaded += (s, e) => RevitBeamDrawingPreviewRenderer.Render(canvas, input);
            win.SizeChanged += (s, e) => RevitBeamDrawingPreviewRenderer.Render(canvas, input);
            win.ShowDialog();
        }

        private static Template CaptureTemplate(string name,
            TextBox sheetNumber, TextBox sheetName, ComboBox titleBlock, ComboBox spotStyle, CheckBox cross, CheckBox longitudinal, CheckBox dimensions, CheckBox rebarSchedule, CheckBox multipleCross, CheckBox pickSupports, CheckBox create3D, TextBox elevOffset,
            TextBox detailDimSpacing, TextBox detailBottomDimOffset, TextBox detailTopDimOffset, TextBox detailTagBelow, TextBox detailTagAbove, ComboBox detailDimStyle, ComboBox detailBreakLine, ComboBox detailViewType, TextBox detailScale, ComboBox detailViewTemplate, ComboBox detailViewportType, ComboBox detailMainTagLeft, ComboBox detailMainTagRight, ComboBox detailStirrupTagLeft, CheckBox detailTagRebar, CheckBox detailRebarBreak, TextBox detailViewName,
            BeamSectionLayoutMode layoutMode, CheckBox secAutoDeep, TextBox secDeepThreshold, CheckBox secAutoSeparate, TextBox secTagRowGap, TextBox secDimSpacing, TextBox secTagOffset, TextBox secRowA, TextBox secRowB, TextBox secRowC, TextBox secRowD, TextBox secBreakOffset, TextBox secSideDimOffset, TextBox secBottomDimOffset, ComboBox secDimStyle, ComboBox secViewType, TextBox secScale, ComboBox secViewTemplate, ComboBox secViewportType, ComboBox secSingleTagLeft, ComboBox secGroupTagLeft, ComboBox secStirrupTagLeft, ComboBox secGroupTagRight, ComboBox secSingleTagRight, ComboBox secStirrupTagRight, CheckBox secDrawBreak, CheckBox secTagRebar, CheckBox secSpotElev, CheckBox secSlabDim, TextBox secViewName)
        {
            double Parse(TextBox tb, double fallback = 0) => TryParseNumber(tb.Text, out double v, false) ? v : fallback;
            return new Template
            {
                Name = name,
                SheetNumber = sheetNumber.Text,
                SheetName = sheetName.Text,
                TitleBlockName = (titleBlock.SelectedItem as TypeChoice)?.Label,
                SpotElevationStyleName = (spotStyle.SelectedItem as TypeChoice)?.Label,
                SectionTypeName = (secViewType.SelectedItem as TypeChoice)?.Label,
                CreateLongitudinal = longitudinal.IsChecked == true,
                CreateCross = cross.IsChecked == true,
                AddDimensions = dimensions.IsChecked == true,
                AddRebarTags = detailTagRebar.IsChecked == true || secTagRebar.IsChecked == true,
                AddRebarSchedule = rebarSchedule.IsChecked == true,
                CreateCrossForMany = multipleCross.IsChecked == true,
                PickSupportsForDim = pickSupports.IsChecked == true,
                Create3D = create3D.IsChecked == true,
                ElevationOffsetMm = Parse(elevOffset),

                DetailDimSpacingPaperMm = Parse(detailDimSpacing, 6),
                DetailBottomDimOffsetMm = Parse(detailBottomDimOffset, 550),
                DetailTopDimOffsetMm = Parse(detailTopDimOffset, 500),
                DetailTagOffsetBelowMm = Parse(detailTagBelow, 200),
                DetailTagOffsetAboveMm = Parse(detailTagAbove, 0),
                DetailDimensionStyleName = (detailDimStyle.SelectedItem as TypeChoice)?.Label,
                DetailBreakLineFamilyName = (detailBreakLine.SelectedItem as TypeChoice)?.Label,
                DetailSectionTypeName = (detailViewType.SelectedItem as TypeChoice)?.Label,
                DetailScale = Math.Max(1, (int)Math.Round(Parse(detailScale, 25))),
                DetailViewTemplateName = (detailViewTemplate.SelectedItem as TypeChoice)?.Label,
                DetailViewportTypeName = (detailViewportType.SelectedItem as TypeChoice)?.Label,
                DetailMainBarTagLeftName = (detailMainTagLeft.SelectedItem as TypeChoice)?.Label,
                DetailMainBarTagRightName = (detailMainTagRight.SelectedItem as TypeChoice)?.Label,
                DetailStirrupTagLeftName = (detailStirrupTagLeft.SelectedItem as TypeChoice)?.Label,
                DetailTagReinforcement = detailTagRebar.IsChecked == true,
                DetailRebarBreakSymbols = detailRebarBreak.IsChecked == true,
                DetailViewName = detailViewName.Text,

                SectionLayoutMode = (int)layoutMode,
                AutoDeepBeam = secAutoDeep.IsChecked == true,
                DeepBeamThresholdMm = Math.Max(300, Parse(secDeepThreshold, 1200)),
                AutoSeparateTags = secAutoSeparate.IsChecked == true,
                SectionTagRowGapPaperMm = Math.Max(0, Parse(secTagRowGap, 2)),
                SectionDimSpacingPaperMm = Math.Max(0, Parse(secDimSpacing, 6)),
                SectionTagOffsetMm = Math.Max(0, Parse(secTagOffset, 120)),
                TagRowAOffsetMm = Math.Max(0, Parse(secRowA, 0)),
                TagRowBOffsetMm = Math.Max(0, Parse(secRowB, 0)),
                TagRowCOffsetMm = Math.Max(0, Parse(secRowC, 0)),
                TagRowDOffsetMm = Math.Max(0, Parse(secRowD, 0)),
                BreakLineOffsetMm = Math.Max(0, Parse(secBreakOffset, 50)),
                SectionSideDimOffsetMm = Math.Max(0, Parse(secSideDimOffset, 200)),
                SectionBottomDimOffsetMm = Math.Max(0, Parse(secBottomDimOffset, 200)),
                SectionDimensionStyleName = (secDimStyle.SelectedItem as TypeChoice)?.Label,
                SectionViewTypeName = (secViewType.SelectedItem as TypeChoice)?.Label,
                SectionScale = Math.Max(1, (int)Math.Round(Parse(secScale, 25))),
                SectionViewTemplateName = (secViewTemplate.SelectedItem as TypeChoice)?.Label,
                SectionViewportTypeName = (secViewportType.SelectedItem as TypeChoice)?.Label,
                SectionSingleBarTagLeftName = (secSingleTagLeft.SelectedItem as TypeChoice)?.Label,
                SectionGroupedBarTagLeftName = (secGroupTagLeft.SelectedItem as TypeChoice)?.Label,
                SectionStirrupTagLeftName = (secStirrupTagLeft.SelectedItem as TypeChoice)?.Label,
                SectionGroupedBarTagRightName = (secGroupTagRight.SelectedItem as TypeChoice)?.Label,
                SectionSingleBarTagRightName = (secSingleTagRight.SelectedItem as TypeChoice)?.Label,
                SectionStirrupTagRightName = (secStirrupTagRight.SelectedItem as TypeChoice)?.Label,
                SectionDrawBreakLines = secDrawBreak.IsChecked == true,
                SectionTagReinforcement = secTagRebar.IsChecked == true,
                SectionSpotElevations = secSpotElev.IsChecked == true,
                SectionSlabThicknessDims = secSlabDim.IsChecked == true,
                SectionViewName = secViewName.Text
            };
        }

        private static List<TypeChoice> MakeChoices<T>(IList<T> items, Func<T, string> label) where T : Element
        {
            if (items == null) return new List<TypeChoice>();
            return items.Where(x => x != null).Select(x => new TypeChoice(x, label(x))).ToList();
        }

        private static void SelectByLabel(ComboBox combo, string label)
        {
            if (string.IsNullOrWhiteSpace(label) || combo?.ItemsSource == null) return;
            var list = combo.ItemsSource.Cast<TypeChoice>().ToList();
            int idx = list.FindIndex(x => string.Equals(x.Label, label, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) combo.SelectedIndex = idx;
        }

        private static void EnsureValidDefaultTagSelection(ComboBox combo, int desiredSide, bool isStirrup, params string[] keywords)
        {
            if (combo?.ItemsSource == null) return;
            var cur = combo.SelectedItem as TypeChoice;
            if (cur?.Value is FamilySymbol sym)
            {
                int actualSide = global::KStruct.Core.RebarTagPlacement.ResolveSide(sym.FamilyName, sym.Name, desiredSide);
                bool labelLooksLikeMainBar = (sym.Name ?? "").IndexOf("SL&DK", StringComparison.OrdinalIgnoreCase) >= 0;
                bool sideMatches = actualSide == desiredSide;
                bool kindMatches = !isStirrup || !labelLooksLikeMainBar;
                if (sideMatches && kindMatches) return;
            }
            var list = combo.ItemsSource.Cast<TypeChoice>().ToList();
            foreach (string kw in keywords)
            {
                int idx = list.FindIndex(x =>
                {
                    if (x?.Label == null || x.Label.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) return false;
                    if (x.Value is FamilySymbol s)
                    {
                        if (global::KStruct.Core.RebarTagPlacement.ResolveSide(s.FamilyName, s.Name, desiredSide) != desiredSide)
                            return false;
                        if (isStirrup && (s.Name ?? "").IndexOf("SL&DK", StringComparison.OrdinalIgnoreCase) >= 0)
                            return false;
                    }
                    return true;
                });
                if (idx >= 0) { combo.SelectedIndex = idx; return; }
            }
            SelectPreferredLabel(combo, keywords);
        }

        private static void SelectPreferredLabel(ComboBox combo, params string[] keywords)
        {
            if (combo?.ItemsSource == null || keywords == null || keywords.Length == 0) return;
            var list = combo.ItemsSource.Cast<TypeChoice>().ToList();
            foreach (string kw in keywords)
            {
                int idx = list.FindIndex(x => x.Label != null && x.Label.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                if (idx >= 0) { combo.SelectedIndex = idx; return; }
            }
        }

        private static ComboBox MakeCombo(List<TypeChoice> choices) => new ComboBox
        {
            ItemsSource = choices,
            DisplayMemberPath = "Label",
            SelectedIndex = choices.Count > 0 ? 0 : -1,
            IsEnabled = choices.Count > 0,
            Height = 29,
            Margin = new Thickness(3, 3, 3, 7)
        };

        private static TextBox MakeTextBox(string text) => new TextBox
        {
            Text = text ?? "",
            Height = 28,
            Margin = new Thickness(3, 3, 3, 7),
            Padding = new Thickness(7, 4, 7, 4)
        };

        private static void ApplyAccentStyle(Button btn)
        {
            btn.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeAccent");
            btn.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "ThemeAccentBorder");
            btn.Foreground = Brushes.White;
        }

        private static List<Template> ReadTemplates() => ReadTemplatesFrom(TemplatePath());
        private static void WriteTemplates(List<Template> templates) => WriteTemplatesTo(TemplatePath(), templates);

        private static List<Template> ReadTemplatesFrom(string path)
        {
            try
            {
                if (!File.Exists(path)) return new List<Template>();
                string ext = Path.GetExtension(path) ?? "";
                if (ext.Equals(".json", StringComparison.OrdinalIgnoreCase))
                {
                    string json = File.ReadAllText(path, System.Text.Encoding.UTF8)?.Trim();
                    if (string.IsNullOrWhiteSpace(json)) return new List<Template>();
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                    if (json.StartsWith("["))
                    {
                        using (var ms = new MemoryStream(bytes))
                        {
                            var arrSer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(List<Template>));
                            return (arrSer.ReadObject(ms) as List<Template>) ?? new List<Template>();
                        }
                    }
                    try
                    {
                        using (var ms = new MemoryStream(bytes))
                        {
                            var listSer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(TemplateList));
                            var list = listSer.ReadObject(ms) as TemplateList;
                            if (list?.Items != null && list.Items.Count > 0) return list.Items;
                        }
                    }
                    catch { }
                    using (var ms = new MemoryStream(bytes))
                    {
                        var singleSer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Template));
                        var single = singleSer.ReadObject(ms) as Template;
                        if (single != null)
                        {
                            if (string.IsNullOrWhiteSpace(single.Name))
                                single.Name = Path.GetFileNameWithoutExtension(path);
                            return new List<Template> { single };
                        }
                    }
                    return new List<Template>();
                }
                using (var f = File.OpenRead(path))
                    return ((TemplateList)new XmlSerializer(typeof(TemplateList)).Deserialize(f)).Items ?? new List<Template>();
            }
            catch { return new List<Template>(); }
        }

        private static void WriteTemplatesTo(string path, List<Template> templates)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string ext = Path.GetExtension(path) ?? "";
                byte[] data;
                using (var ms = new MemoryStream())
                {
                    if (ext.Equals(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        var ser = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(TemplateList));
                        ser.WriteObject(ms, new TemplateList { Items = templates ?? new List<Template>() });
                    }
                    else
                    {
                        new XmlSerializer(typeof(TemplateList)).Serialize(ms, new TemplateList { Items = templates ?? new List<Template>() });
                    }
                    data = ms.ToArray();
                }
                WriteFileAtomic(path, data);
            }
            catch { }
        }

        private static string TemplatePath() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KStruct", "BeamDocumentationTemplates.xml");
        private static string LastUsedPath() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KStruct", "BeamDocumentationLastUsed.xml");

        private static Template ReadLastUsed()
        {
            try
            {
                string path = LastUsedPath();
                if (!File.Exists(path) || new FileInfo(path).Length == 0) return null;
                using (var f = File.OpenRead(path))
                    return new XmlSerializer(typeof(Template)).Deserialize(f) as Template;
            }
            catch { return null; }
        }

        private static void WriteLastUsed(Template template)
        {
            if (template == null) return;
            try
            {
                string path = LastUsedPath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                byte[] data;
                using (var ms = new MemoryStream())
                {
                    new XmlSerializer(typeof(Template)).Serialize(ms, template);
                    data = ms.ToArray();
                }
                WriteFileAtomic(path, data);
            }
            catch { }
        }

        private static void WriteFileAtomic(string path, byte[] data)
        {
            string tmpPath = path + ".tmp";
            File.WriteAllBytes(tmpPath, data);
            if (File.Exists(path))
                File.Replace(tmpPath, path, null);
            else
                File.Move(tmpPath, path);
        }
        private static TextBlock Label(string text)
        {
            var tb = new TextBlock { Text = text, Margin = new Thickness(3, 2, 3, 0), TextWrapping = TextWrapping.Wrap };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            return tb;
        }
        private static Button MakeButton(string text, double width) => new Button
        {
            Content = text,
            Width = width,
            Height = 30,
            Margin = new Thickness(3),
            Padding = new Thickness(6, 3, 6, 3)
        };
    }
}
