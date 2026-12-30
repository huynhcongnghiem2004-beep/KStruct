using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using WpfControl = System.Windows.Controls.Control;
using MediaColor = System.Windows.Media.Color;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal sealed class FootingPreviewPalette
    {
        internal Brush WorkspaceBg { get; set; }
        internal Brush PaperBg { get; set; }
        internal Brush PaperBorder { get; set; }
        internal Brush SheetOuterStroke { get; set; }
        internal Brush SheetInnerStroke { get; set; }
        internal Brush TitleBlockFill { get; set; }
        internal Brush ReserveFill { get; set; }
        internal Brush ConcreteFill { get; set; }
        internal Brush ConcreteStroke { get; set; }
        internal Brush ColumnFill { get; set; }
        internal Brush LeanFill { get; set; }
        internal Brush PileFill { get; set; }
        internal Brush Pile2DFill { get; set; }
        internal Brush PileStroke { get; set; }
        internal Brush Centerline { get; set; }
        internal Brush DimStroke { get; set; }
        internal Brush DimText { get; set; }
        internal Brush TextPrimary { get; set; }
        internal Brush TextMuted { get; set; }
        internal Brush AccentText { get; set; }
        internal Brush BotRebar { get; set; }
        internal Brush TopRebar { get; set; }
        internal Brush CropBlue { get; set; }
        internal Brush CutBlue { get; set; }
        internal Brush TagBg { get; set; }
    }

    internal static class FootingDrawingTheme
    {
        private static string PreferencePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KStruct", "FootingDrawingTheme.txt");

        internal static bool LoadIsDark()
        {
            try
            {
                if (!File.Exists(PreferencePath)) return false;
                string content = File.ReadAllText(PreferencePath).Trim();
                return content.Equals("Dark", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        internal static void SaveIsDark(bool dark)
        {
            try
            {
                string dir = Path.GetDirectoryName(PreferencePath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(PreferencePath, dark ? "Dark" : "Light");
            }
            catch { /* Ignore non-critical UI theme persistence errors. */ }
        }

        internal static SolidColorBrush Brush(string hex) =>
            new SolidColorBrush((MediaColor)ColorConverter.ConvertFromString(hex));

        internal static void ApplyPalette(ResourceDictionary resources, bool dark)
        {
            var palette = dark
                ? new Dictionary<string, string>
                {
                    { "ThemeWindow", "#111827" },
                    { "ThemeCard", "#1F2937" },
                    { "ThemeStrong", "#F1F5F9" },
                    { "ThemeText", "#E2E8F0" },
                    { "ThemeMuted", "#CBD5E1" },
                    { "ThemeSubtle", "#94A3B8" },
                    { "ThemeBorder", "#475569" },
                    { "ThemeInputBorder", "#64748B" },
                    { "ThemeSurface", "#334155" },
                    { "ThemeReadOnly", "#334155" },
                    { "ThemeBlueSurface", "#263B59" },
                    { "ThemeBadge", "#263B59" },
                    { "ThemeInfo", "#24364F" },
                    { "ThemeInfoIcon", "#334E73" },
                    { "ThemeBlueText", "#A9C8FF" },
                    { "ThemeBlueHeading", "#93C5FD" },
                    { "ThemeAccent", "#2563EB" },
                    { "ThemeAccentBorder", "#3B82F6" },
                    { "ThemeHover", "#3B4C63" },
                    { "ThemePressed", "#475A75" }
                }
                : new Dictionary<string, string>
                {
                    { "ThemeWindow", "#F3F6FB" },
                    { "ThemeCard", "#FFFFFF" },
                    { "ThemeStrong", "#0F172A" },
                    { "ThemeText", "#334155" },
                    { "ThemeMuted", "#475569" },
                    { "ThemeSubtle", "#64748B" },
                    { "ThemeBorder", "#D5E3EF" },
                    { "ThemeInputBorder", "#B7D0E5" },
                    { "ThemeSurface", "#F8FAFC" },
                    { "ThemeReadOnly", "#F1F5F9" },
                    { "ThemeBlueSurface", "#EFF6FF" },
                    { "ThemeBadge", "#E8EFFC" },
                    { "ThemeInfo", "#EAF2FF" },
                    { "ThemeInfoIcon", "#DBE8FF" },
                    { "ThemeBlueText", "#174A75" },
                    { "ThemeBlueHeading", "#135B96" },
                    { "ThemeAccent", "#006CD8" },
                    { "ThemeAccentBorder", "#005BB5" },
                    { "ThemeHover", "#E7F2FC" },
                    { "ThemePressed", "#CFE4F6" }
                };

            foreach (var entry in palette)
                resources[entry.Key] = Brush(entry.Value);
        }

        internal static void RegisterStyles(ResourceDictionary resources)
        {
            var textBlockStyle = new Style(typeof(TextBlock));
            textBlockStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("ThemeText")));
            resources[typeof(TextBlock)] = textBlockStyle;

            var buttonStyle = new Style(typeof(Button));
            buttonStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            buttonStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeBlueText")));
            buttonStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeInputBorder")));
            buttonStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            buttonStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(10, 5, 10, 5)));
            buttonStyle.Setters.Add(new Setter(WpfControl.MarginProperty, new Thickness(0, 0, 7, 0)));
            buttonStyle.Setters.Add(new Setter(WpfControl.CursorProperty, Cursors.Hand));
            buttonStyle.Triggers.Add(new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true,
                Setters =
                {
                    new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeHover")),
                    new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeAccent"))
                }
            });
            buttonStyle.Triggers.Add(new Trigger
            {
                Property = Button.IsPressedProperty,
                Value = true,
                Setters = { new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemePressed")) }
            });
            resources[typeof(Button)] = buttonStyle;

            var comboStyle = new Style(typeof(ComboBox));
            comboStyle.Setters.Add(new Setter(WpfControl.MinHeightProperty, 28.0));
            comboStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(7, 3, 7, 3)));
            comboStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeInputBorder")));
            comboStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            comboStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            comboStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            comboStyle.Setters.Add(new Setter(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
            comboStyle.Setters.Add(new Setter(WpfControl.TemplateProperty, XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""ComboBox"">
                    <Grid>
                        <ToggleButton Focusable=""False"" IsChecked=""{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}"" ClickMode=""Press"">
                            <ToggleButton.Template>
                                <ControlTemplate TargetType=""ToggleButton"">
                                    <Border Background=""{DynamicResource ThemeCard}"" BorderBrush=""{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}"" BorderThickness=""1"" CornerRadius=""4"">
                                        <Path Data=""M 0 0 L 4 4 L 8 0"" Stroke=""{DynamicResource ThemeSubtle}"" StrokeThickness=""1.5"" HorizontalAlignment=""Right"" VerticalAlignment=""Center"" Margin=""0,0,10,0""/>
                                    </Border>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter Margin=""8,4,26,4"" HorizontalAlignment=""Left"" VerticalAlignment=""Center"" IsHitTestVisible=""False""
                            TextElement.Foreground=""{DynamicResource ThemeStrong}""
                            Content=""{TemplateBinding SelectionBoxItem}"" ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}"" ContentTemplateSelector=""{TemplateBinding ItemTemplateSelector}""/>
                        <Popup x:Name=""PART_Popup"" Placement=""Bottom"" AllowsTransparency=""True"" Focusable=""False"" IsOpen=""{TemplateBinding IsDropDownOpen}"" PopupAnimation=""Slide"">
                            <Border Background=""{DynamicResource ThemeCard}"" BorderBrush=""{DynamicResource ThemeInputBorder}"" BorderThickness=""1"" CornerRadius=""4"" Padding=""2""
                                MinWidth=""{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}"" MaxHeight=""280"">
                                <ScrollViewer CanContentScroll=""True""><ItemsPresenter KeyboardNavigation.DirectionalNavigation=""Contained""/></ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsKeyboardFocusWithin"" Value=""True""><Setter Property=""BorderBrush"" Value=""{DynamicResource ThemeAccent}""/></Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False""><Setter Property=""Opacity"" Value=""0.55""/></Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(ComboBox)] = comboStyle;

            var comboItemStyle = new Style(typeof(ComboBoxItem));
            comboItemStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            comboItemStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            comboItemStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(8, 5, 8, 5)));
            comboItemStyle.Setters.Add(new Setter(WpfControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            comboItemStyle.Triggers.Add(new Trigger
            {
                Property = ComboBoxItem.IsHighlightedProperty,
                Value = true,
                Setters = { new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeBlueSurface")) }
            });
            resources[typeof(ComboBoxItem)] = comboItemStyle;

            var textStyle = new Style(typeof(TextBox));
            textStyle.Setters.Add(new Setter(WpfControl.MinHeightProperty, 28.0));
            textStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(7, 4, 7, 4)));
            textStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeInputBorder")));
            textStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            textStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            textStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            textStyle.Setters.Add(new Setter(TextBox.CaretBrushProperty, new DynamicResourceExtension("ThemeStrong")));
            resources[typeof(TextBox)] = textStyle;

            var checkStyle = new Style(typeof(CheckBox));
            checkStyle.Setters.Add(new Setter(WpfControl.MarginProperty, new Thickness(2, 4, 0, 4)));
            checkStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeText")));
            resources[typeof(CheckBox)] = checkStyle;

            var expanderStyle = new Style(typeof(Expander));
            expanderStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            expanderStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeSurface")));
            expanderStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeBorder")));
            expanderStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            expanderStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(4)));
            resources[typeof(Expander)] = expanderStyle;

            var tabControlStyle = new Style(typeof(TabControl));
            tabControlStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            tabControlStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeBorder")));
            tabControlStyle.Setters.Add(new Setter(WpfControl.TemplateProperty, XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""TabControl"">
                    <Grid>
                        <Grid.RowDefinitions><RowDefinition Height=""Auto""/><RowDefinition Height=""*""/></Grid.RowDefinitions>
                        <Border BorderBrush=""{DynamicResource ThemeBorder}"" BorderThickness=""0,0,0,1""><TabPanel IsItemsHost=""True""/></Border>
                        <ContentPresenter x:Name=""PART_SelectedContentHost"" Grid.Row=""1"" ContentSource=""SelectedContent"" Margin=""0,6,0,0""/>
                    </Grid>
                </ControlTemplate>")));
            resources[typeof(TabControl)] = tabControlStyle;

            var tabItemStyle = new Style(typeof(TabItem));
            tabItemStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeSubtle")));
            tabItemStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(12, 6, 12, 6)));
            tabItemStyle.Setters.Add(new Setter(WpfControl.TemplateProperty, XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""TabItem"">
                    <Border x:Name=""TabBorder"" Padding=""{TemplateBinding Padding}"" BorderThickness=""0,0,0,2"" BorderBrush=""Transparent"" Background=""Transparent"">
                        <ContentPresenter ContentSource=""Header"" HorizontalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsSelected"" Value=""True"">
                            <Setter TargetName=""TabBorder"" Property=""BorderBrush"" Value=""{DynamicResource ThemeAccent}""/>
                            <Setter Property=""Foreground"" Value=""{DynamicResource ThemeBlueHeading}""/>
                            <Setter Property=""FontWeight"" Value=""SemiBold""/>
                        </Trigger>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""TabBorder"" Property=""Background"" Value=""{DynamicResource ThemeSurface}""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(TabItem)] = tabItemStyle;

            var listBoxStyle = new Style(typeof(ListBox));
            listBoxStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            listBoxStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            listBoxStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeInputBorder")));
            listBoxStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            resources[typeof(ListBox)] = listBoxStyle;

            var listBoxItemStyle = new Style(typeof(ListBoxItem));
            listBoxItemStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, Brushes.Transparent));
            listBoxItemStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeText")));
            listBoxItemStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(8, 5, 8, 5)));
            listBoxItemStyle.Triggers.Add(new Trigger
            {
                Property = ListBoxItem.IsSelectedProperty,
                Value = true,
                Setters =
                {
                    new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeBlueSurface")),
                    new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeBlueHeading")),
                    new Setter(WpfControl.FontWeightProperty, FontWeights.SemiBold)
                }
            });
            listBoxItemStyle.Triggers.Add(new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true,
                Setters = { new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeHover")) }
            });
            resources[typeof(ListBoxItem)] = listBoxItemStyle;

            var radioStyle = new Style(typeof(RadioButton));
            radioStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeText")));
            resources[typeof(RadioButton)] = radioStyle;
        }

        internal static FootingPreviewPalette GetPreviewPalette(bool dark)
        {
            if (dark)
            {
                return new FootingPreviewPalette
                {
                    WorkspaceBg = Brush("#0F172A"),
                    PaperBg = Brush("#181E29"),
                    PaperBorder = Brush("#475569"),
                    SheetOuterStroke = Brush("#CBD5E1"),
                    SheetInnerStroke = Brush("#64748B"),
                    TitleBlockFill = Brush("#1E293B"),
                    ReserveFill = Brush("#293548"),
                    ConcreteFill = Brush("#223044"),
                    ConcreteStroke = Brush("#E2E8F0"),
                    ColumnFill = Brush("#334155"),
                    LeanFill = Brush("#475569"),
                    PileFill = Brush("#1E293B"),
                    Pile2DFill = Brush("#1E3A5F"),
                    PileStroke = Brush("#94A3B8"),
                    Centerline = Brush("#64748B"),
                    DimStroke = Brush("#94A3B8"),
                    DimText = Brush("#F1F5F9"),
                    TextPrimary = Brush("#F1F5F9"),
                    TextMuted = Brush("#94A3B8"),
                    AccentText = Brush("#60A5FA"),
                    BotRebar = Brush("#F87171"),
                    TopRebar = Brush("#60A5FA"),
                    CropBlue = Brush("#38BDF8"),
                    CutBlue = Brush("#38BDF8"),
                    TagBg = Brush("#1E293B")
                };
            }
            return new FootingPreviewPalette
            {
                WorkspaceBg = Brush("#E2E8F0"),
                PaperBg = Brushes.White,
                PaperBorder = Brush("#94A3B8"),
                SheetOuterStroke = Brush("#0F172A"),
                SheetInnerStroke = Brush("#334155"),
                TitleBlockFill = Brush("#F8FAFC"),
                ReserveFill = Brush("#F1F5F9"),
                ConcreteFill = Brush("#F8FAFC"),
                ConcreteStroke = Brush("#0F172A"),
                ColumnFill = Brush("#E2E8F0"),
                LeanFill = Brush("#CBD5E1"),
                PileFill = Brush("#F8FAFC"),
                Pile2DFill = Brush("#E0F2FE"),
                PileStroke = Brush("#475569"),
                Centerline = Brush("#64748B"),
                DimStroke = Brush("#1E293B"),
                DimText = Brush("#0F172A"),
                TextPrimary = Brush("#0F172A"),
                TextMuted = Brush("#64748B"),
                AccentText = Brush("#0369A1"),
                BotRebar = Brush("#B91C1C"),
                TopRebar = Brush("#1D4ED8"),
                CropBlue = Brush("#2563EB"),
                CutBlue = Brush("#0284C7"),
                TagBg = Brushes.White
            };
        }
    }
}
