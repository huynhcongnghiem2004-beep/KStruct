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

namespace SDK_HD.KStruct.NativeRebar
{
    /// <summary>
    /// Shared Light/Dark WPF theme for Beam Rebar windows, synchronized with FootingDrawingTheme
    /// palette (#F3F6FB/#FFFFFF Light, #111827/#1F2937 Dark) and persisted preference file.
    /// </summary>
    internal static class BeamUiTheme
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

        internal static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((MediaColor)ColorConverter.ConvertFromString(hex));
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        internal static Brush CanvasBackground(bool dark) => dark ? Brush("#181E29") : Brushes.White;

        internal static void ApplyPalette(ResourceDictionary resources, bool dark)
        {
            var palette = dark
                ? new Dictionary<string, string>
                {
                    { "ThemeWindow", "#111827" },
                    { "ThemeCard", "#1F2937" },
                    { "ThemeHeaderBg", "#1E293B" },
                    { "ThemeHeaderBorder", "#3B82F6" },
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
                    { "ThemeBlueText", "#A9C8FF" },
                    { "ThemeBlueHeading", "#93C5FD" },
                    { "ThemeAccent", "#2563EB" },
                    { "ThemeAccentBorder", "#3B82F6" },
                    { "ThemeHover", "#3B4C63" },
                    { "ThemePressed", "#475A75" },
                    { "ThemeCanvasBg", "#181E29" }
                }
                : new Dictionary<string, string>
                {
                    { "ThemeWindow", "#F3F6FB" },
                    { "ThemeCard", "#FFFFFF" },
                    { "ThemeHeaderBg", "#173047" },
                    { "ThemeHeaderBorder", "#006CD8" },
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
                    { "ThemeBlueText", "#174A75" },
                    { "ThemeBlueHeading", "#135B96" },
                    { "ThemeAccent", "#006CD8" },
                    { "ThemeAccentBorder", "#005BB5" },
                    { "ThemeHover", "#E7F2FC" },
                    { "ThemePressed", "#CFE4F6" },
                    { "ThemeCanvasBg", "#FFFFFF" }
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
            buttonStyle.Triggers.Add(new Trigger
            {
                Property = UIElement.IsEnabledProperty,
                Value = false,
                Setters =
                {
                    new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeSurface")),
                    new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeBorder")),
                    new Setter(UIElement.OpacityProperty, 0.55)
                }
            });
            resources[typeof(Button)] = buttonStyle;

            var comboStyle = new Style(typeof(ComboBox));
            comboStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            comboStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            comboStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeInputBorder")));
            comboStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            comboStyle.Setters.Add(new Setter(WpfControl.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""ComboBox"">
                    <Grid>
                        <ToggleButton x:Name=""ToggleButton"" Focusable=""False"" ClickMode=""Press""
                            IsChecked=""{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"">
                            <ToggleButton.Template>
                                <ControlTemplate TargetType=""ToggleButton"">
                                    <Border x:Name=""Border"" Background=""{DynamicResource ThemeCard}"" BorderBrush=""{DynamicResource ThemeInputBorder}"" BorderThickness=""1"" CornerRadius=""4"">
                                        <Grid>
                                            <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/><ColumnDefinition Width=""22""/></Grid.ColumnDefinitions>
                                            <Path Grid.Column=""1"" Data=""M 0 0 L 4 4 L 8 0 Z"" Fill=""{DynamicResource ThemeMuted}"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                                        </Grid>
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property=""IsMouseOver"" Value=""True"">
                                            <Setter TargetName=""Border"" Property=""BorderBrush"" Value=""{DynamicResource ThemeAccent}""/>
                                            <Setter TargetName=""Border"" Property=""Background"" Value=""{DynamicResource ThemeHover}""/>
                                        </Trigger>
                                        <Trigger Property=""IsEnabled"" Value=""False"">
                                            <Setter TargetName=""Border"" Property=""Opacity"" Value=""0.5""/>
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter x:Name=""ContentSite"" IsHitTestVisible=""False""
                            Content=""{TemplateBinding SelectionBoxItem}""
                            ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}""
                            ContentTemplateSelector=""{TemplateBinding ItemTemplateSelector}""
                            Margin=""8,3,24,3"" VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
                        <Popup x:Name=""Popup"" Placement=""Bottom"" IsOpen=""{TemplateBinding IsDropDownOpen}"" AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""Slide"">
                            <Grid x:Name=""DropDown"" SnapsToDevicePixels=""True"" MinWidth=""{TemplateBinding ActualWidth}"" MaxHeight=""{TemplateBinding MaxDropDownHeight}"">
                                <Border Background=""{DynamicResource ThemeCard}"" BorderBrush=""{DynamicResource ThemeInputBorder}"" BorderThickness=""1"" CornerRadius=""4"" Margin=""0,2,0,0"">
                                    <ScrollViewer Margin=""2"" SnapsToDevicePixels=""True"">
                                        <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Contained""/>
                                    </ScrollViewer>
                                </Border>
                            </Grid>
                        </Popup>
                    </Grid>
                </ControlTemplate>")));
            resources[typeof(ComboBox)] = comboStyle;

            var comboItemStyle = new Style(typeof(ComboBoxItem));
            comboItemStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            comboItemStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            comboItemStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(8, 5, 8, 5)));
            comboItemStyle.Triggers.Add(new Trigger
            {
                Property = ComboBoxItem.IsHighlightedProperty,
                Value = true,
                Setters =
                {
                    new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeBlueSurface")),
                    new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeBlueHeading"))
                }
            });
            resources[typeof(ComboBoxItem)] = comboItemStyle;

            var textBoxStyle = new Style(typeof(TextBox));
            textBoxStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            textBoxStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            textBoxStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeInputBorder")));
            textBoxStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            textBoxStyle.Setters.Add(new Setter(TextBox.CaretBrushProperty, new DynamicResourceExtension("ThemeStrong")));
            resources[typeof(TextBox)] = textBoxStyle;

            var checkBoxStyle = new Style(typeof(CheckBox));
            checkBoxStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeText")));
            resources[typeof(CheckBox)] = checkBoxStyle;

            var radioStyle = new Style(typeof(RadioButton));
            radioStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeText")));
            resources[typeof(RadioButton)] = radioStyle;

            var expanderStyle = new Style(typeof(Expander));
            expanderStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeStrong")));
            expanderStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            expanderStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeBorder")));
            resources[typeof(Expander)] = expanderStyle;

            var tabControlStyle = new Style(typeof(TabControl));
            tabControlStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, new DynamicResourceExtension("ThemeCard")));
            tabControlStyle.Setters.Add(new Setter(WpfControl.BorderBrushProperty, new DynamicResourceExtension("ThemeBorder")));
            tabControlStyle.Setters.Add(new Setter(WpfControl.BorderThicknessProperty, new Thickness(1)));
            tabControlStyle.Setters.Add(new Setter(WpfControl.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""TabControl"">
                    <Grid KeyboardNavigation.TabNavigation=""Local"">
                        <Grid.RowDefinitions><RowDefinition Height=""Auto""/><RowDefinition Height=""*""/></Grid.RowDefinitions>
                        <Border Grid.Row=""0"" Background=""{DynamicResource ThemeCard}"" BorderBrush=""{DynamicResource ThemeBorder}"" BorderThickness=""0,0,0,1"">
                            <TabPanel x:Name=""HeaderPanel"" IsItemsHost=""True"" Margin=""4,2,4,0"" Panel.ZIndex=""1""/>
                        </Border>
                        <Border Grid.Row=""1"" Background=""{DynamicResource ThemeCard}"" BorderBrush=""{DynamicResource ThemeBorder}"" BorderThickness=""1,0,1,1"">
                            <ContentPresenter x:Name=""PART_SelectedContentHost"" ContentSource=""SelectedContent"" Margin=""4""/>
                        </Border>
                    </Grid>
                </ControlTemplate>")));
            resources[typeof(TabControl)] = tabControlStyle;

            var tabItemStyle = new Style(typeof(TabItem));
            tabItemStyle.Setters.Add(new Setter(WpfControl.ForegroundProperty, new DynamicResourceExtension("ThemeMuted")));
            tabItemStyle.Setters.Add(new Setter(WpfControl.BackgroundProperty, Brushes.Transparent));
            tabItemStyle.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(10, 6, 10, 6)));
            tabItemStyle.Setters.Add(new Setter(WpfControl.TemplateProperty, (ControlTemplate)XamlReader.Parse(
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
        }
    }
}
