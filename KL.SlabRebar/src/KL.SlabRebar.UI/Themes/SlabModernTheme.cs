using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace KL.SlabRebar.UI.Themes
{
    /// <summary>
    /// Modern Negative / Dark ("Âm bản hiện đại") &amp; Light WPF theme system for the KStruct Slab Suite
    /// (SlabRebarWindow, SlabRebarPlansWindow, and SlabLongSectionWindow).
    /// Defaults to Dark ("Âm bản") on first launch and persists user choice across sessions.
    /// </summary>
    public static class SlabModernTheme
    {
        private static string PreferencePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KStruct", "SlabModernTheme.txt");

        public static bool LoadIsDark()
        {
            try
            {
                if (!File.Exists(PreferencePath))
                    return true; // Default to modern negative / dark ("Âm bản")
                string text = File.ReadAllText(PreferencePath).Trim();
                return !text.Equals("Light", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return true;
            }
        }

        public static void SaveIsDark(bool isDark)
        {
            try
            {
                string dir = Path.GetDirectoryName(PreferencePath);
                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(PreferencePath, isDark ? "Dark" : "Light");
            }
            catch
            {
                // Non-critical UI preference write
            }
        }

        public static SolidColorBrush BrushFromHex(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        public static void Apply(Window window, bool isDark)
        {
            if (window == null) return;
            ApplyPalette(window.Resources, isDark);
            RegisterStyles(window.Resources);
            window.SetResourceReference(Control.BackgroundProperty, "SlabWindowBg");
            window.SetResourceReference(Control.ForegroundProperty, "SlabTextPrimary");
        }

        public static void ApplyPalette(ResourceDictionary resources, bool isDark)
        {
            if (resources == null) return;

            var palette = isDark
                ? new Dictionary<string, string>
                {
                    { "SlabWindowBg",       "#0B1120" }, // Deep obsidian negative backdrop
                    { "SlabHeaderBg",       "#111C33" }, // Elevated slate-navy banner
                    { "SlabHeaderBorder",   "#1E3A5F" },
                    { "SlabHeaderTitle",    "#F8FAFC" },
                    { "SlabHeaderSub",      "#94A3B8" },
                    { "SlabCardBg",         "#131C2E" }, // Modern dark card surface
                    { "SlabCardHeaderBg",   "#17233A" },
                    { "SlabCardBorder",     "#24324A" },
                    { "SlabCanvasBg",       "#090E1A" }, // CAD/Revit dark blueprint canvas
                    { "SlabInputBg",        "#0F172A" },
                    { "SlabInputBorder",    "#334155" },
                    { "SlabHoverBg",        "#1E293B" },
                    { "SlabPressedBg",      "#293548" },
                    { "SlabSelectedBg",     "#1E3A5F" },
                    { "SlabTextStrong",     "#F8FAFC" },
                    { "SlabTextPrimary",    "#E2E8F0" },
                    { "SlabTextMuted",      "#94A3B8" },
                    { "SlabHeadingAccent",  "#38BDF8" }, // Cyan blueprint accent
                    { "SlabPrimaryBtnBg",   "#0284C7" },
                    { "SlabPrimaryBtnHover","#0369A1" },
                    { "SlabPrimaryBtnText", "#FFFFFF" },
                    { "SlabWarnAccent",     "#F59E0B" },
                    { "SlabWarnText",       "#FBBF24" }
                }
                : new Dictionary<string, string>
                {
                    { "SlabWindowBg",       "#F3F6FB" },
                    { "SlabHeaderBg",       "#16324F" },
                    { "SlabHeaderBorder",   "#1E3A5F" },
                    { "SlabHeaderTitle",    "#FFFFFF" },
                    { "SlabHeaderSub",      "#CBD5E1" },
                    { "SlabCardBg",         "#FFFFFF" },
                    { "SlabCardHeaderBg",   "#F8FAFC" },
                    { "SlabCardBorder",     "#D5E1EE" },
                    { "SlabCanvasBg",       "#FFFFFF" },
                    { "SlabInputBg",        "#FFFFFF" },
                    { "SlabInputBorder",    "#CBD5E1" },
                    { "SlabHoverBg",        "#EFF6FF" },
                    { "SlabPressedBg",      "#DBEAFE" },
                    { "SlabSelectedBg",     "#E0F2FE" },
                    { "SlabTextStrong",     "#0F172A" },
                    { "SlabTextPrimary",    "#1E293B" },
                    { "SlabTextMuted",      "#64748B" },
                    { "SlabHeadingAccent",  "#0369A1" },
                    { "SlabPrimaryBtnBg",   "#16324F" },
                    { "SlabPrimaryBtnHover","#1E4268" },
                    { "SlabPrimaryBtnText", "#FFFFFF" },
                    { "SlabWarnAccent",     "#D97706" },
                    { "SlabWarnText",       "#B45309" }
                };

            foreach (var kv in palette)
                resources[kv.Key] = BrushFromHex(kv.Value);
        }

        public static void StylePrimaryButton(Button button)
        {
            if (button == null) return;
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabPrimaryBtnBg")));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabPrimaryBtnText")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("SlabHeadingAccent")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(14, 5, 14, 5)));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Button"">
                    <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource SlabPrimaryBtnHover}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            button.Style = style;
        }

        public static void RegisterStyles(ResourceDictionary resources)
        {
            if (resources == null || resources.Contains("__SlabModernStylesRegistered"))
                return;
            resources["__SlabModernStylesRegistered"] = true;

            // TextBlock
            var tbStyle = new Style(typeof(TextBlock));
            tbStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("SlabTextPrimary")));
            resources[typeof(TextBlock)] = tbStyle;

            // Modern rounded card GroupBox (replaces legacy Win32 white-etched frame)
            var gbStyle = new Style(typeof(GroupBox));
            gbStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextPrimary")));
            gbStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""GroupBox"">
                    <Border Background=""{DynamicResource SlabCardBg}"" BorderBrush=""{DynamicResource SlabCardBorder}""
                            BorderThickness=""1"" CornerRadius=""8"" SnapsToDevicePixels=""True"">
                        <Grid>
                            <Grid.RowDefinitions>
                                <RowDefinition Height=""Auto""/>
                                <RowDefinition Height=""*""/>
                            </Grid.RowDefinitions>
                            <Border Grid.Row=""0"" Background=""{DynamicResource SlabCardHeaderBg}""
                                    BorderBrush=""{DynamicResource SlabCardBorder}"" BorderThickness=""0,0,0,1""
                                    CornerRadius=""8,8,0,0"" Padding=""10,6"">
                                <StackPanel Orientation=""Horizontal"">
                                    <Border Width=""3"" Height=""13"" CornerRadius=""1.5"" Background=""{DynamicResource SlabHeadingAccent}"" Margin=""0,0,8,0"" VerticalAlignment=""Center""/>
                                    <ContentPresenter ContentSource=""Header"" RecognizesAccessKey=""True""
                                                      TextElement.Foreground=""{DynamicResource SlabHeadingAccent}""
                                                      TextElement.FontWeight=""SemiBold"" TextElement.FontSize=""12""/>
                                </StackPanel>
                            </Border>
                            <Border Grid.Row=""1"" Padding=""{TemplateBinding Padding}"">
                                <ContentPresenter/>
                            </Border>
                        </Grid>
                    </Border>
                </ControlTemplate>")));
            resources[typeof(GroupBox)] = gbStyle;

            // Modern Button
            var btnStyle = new Style(typeof(Button));
            btnStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabInputBg")));
            btnStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextStrong")));
            btnStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("SlabInputBorder")));
            btnStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            btnStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 4, 10, 4)));
            btnStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            btnStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Button"">
                    <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource SlabHoverBg}""/>
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource SlabPressedBg}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(Button)] = btnStyle;

            // Modern TextBox
            var txtStyle = new Style(typeof(TextBox));
            txtStyle.Setters.Add(new Setter(Control.MinHeightProperty, 28.0));
            txtStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            txtStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabInputBg")));
            txtStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextStrong")));
            txtStyle.Setters.Add(new Setter(TextBoxBase.CaretBrushProperty, new DynamicResourceExtension("SlabTextStrong")));
            txtStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("SlabInputBorder")));
            txtStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            txtStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""TextBox"">
                    <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""5"">
                        <ScrollViewer x:Name=""PART_ContentHost"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsKeyboardFocusWithin"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.5""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(TextBox)] = txtStyle;

            // Modern ComboBox & ComboBoxItem (dark popup support)
            var cbStyle = new Style(typeof(ComboBox));
            cbStyle.Setters.Add(new Setter(Control.MinHeightProperty, 28.0));
            cbStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            cbStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabInputBg")));
            cbStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextStrong")));
            cbStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("SlabInputBorder")));
            cbStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            cbStyle.Setters.Add(new Setter(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
            cbStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""ComboBox"">
                    <Grid>
                        <ToggleButton Focusable=""False"" IsChecked=""{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}"" ClickMode=""Press"">
                            <ToggleButton.Template>
                                <ControlTemplate TargetType=""ToggleButton"">
                                    <Border x:Name=""TbBd"" Background=""{DynamicResource SlabInputBg}"" BorderBrush=""{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}""
                                            BorderThickness=""1"" CornerRadius=""5"">
                                        <Path Data=""M 0 0 L 4 4 L 8 0"" Stroke=""{DynamicResource SlabTextMuted}"" StrokeThickness=""1.5""
                                              HorizontalAlignment=""Right"" VerticalAlignment=""Center"" Margin=""0,0,10,0""/>
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property=""IsMouseOver"" Value=""True"">
                                            <Setter TargetName=""TbBd"" Property=""Background"" Value=""{DynamicResource SlabHoverBg}""/>
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter Margin=""9,4,26,4"" HorizontalAlignment=""Left"" VerticalAlignment=""Center"" IsHitTestVisible=""False""
                                          TextElement.Foreground=""{DynamicResource SlabTextStrong}""
                                          Content=""{TemplateBinding SelectionBoxItem}""
                                          ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}""
                                          ContentTemplateSelector=""{TemplateBinding ItemTemplateSelector}""/>
                        <Popup x:Name=""PART_Popup"" Placement=""Bottom"" AllowsTransparency=""True"" Focusable=""False""
                               IsOpen=""{TemplateBinding IsDropDownOpen}"" PopupAnimation=""Slide"">
                            <Border Background=""{DynamicResource SlabCardBg}"" BorderBrush=""{DynamicResource SlabHeadingAccent}""
                                    BorderThickness=""1"" CornerRadius=""6"" Padding=""3""
                                    MinWidth=""{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}"" MaxHeight=""300"">
                                <ScrollViewer CanContentScroll=""True"">
                                    <ItemsPresenter KeyboardNavigation.DirectionalNavigation=""Contained""/>
                                </ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsKeyboardFocusWithin"" Value=""True"">
                            <Setter Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.5""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(ComboBox)] = cbStyle;

            var cbiStyle = new Style(typeof(ComboBoxItem));
            cbiStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            cbiStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextStrong")));
            cbiStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            cbiStyle.Triggers.Add(new Trigger
            {
                Property = ComboBoxItem.IsHighlightedProperty,
                Value = true,
                Setters = { new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabSelectedBg")) }
            });
            resources[typeof(ComboBoxItem)] = cbiStyle;

            // Modern CheckBox & RadioButton (crisp dark indicator box)
            var chkStyle = new Style(typeof(CheckBox));
            chkStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextPrimary")));
            chkStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            chkStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""CheckBox"">
                    <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
                        <Border x:Name=""Box"" Width=""16"" Height=""16"" CornerRadius=""4""
                                Background=""{DynamicResource SlabInputBg}"" BorderBrush=""{DynamicResource SlabInputBorder}""
                                BorderThickness=""1.2"" VerticalAlignment=""Center"" Margin=""0,0,7,0"">
                            <Path x:Name=""Mark"" Data=""M 2.5 8 L 6 11.5 L 13 3.5"" Stroke=""#FFFFFF"" StrokeThickness=""2""
                                  Visibility=""Collapsed"" StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round""/>
                        </Border>
                        <ContentPresenter VerticalAlignment=""Center"" RecognizesAccessKey=""True""/>
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsChecked"" Value=""True"">
                            <Setter TargetName=""Box"" Property=""Background"" Value=""{DynamicResource SlabPrimaryBtnBg}""/>
                            <Setter TargetName=""Box"" Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                            <Setter TargetName=""Mark"" Property=""Visibility"" Value=""Visible""/>
                        </Trigger>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Box"" Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.5""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(CheckBox)] = chkStyle;

            var rbStyle = new Style(typeof(RadioButton));
            rbStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextPrimary")));
            rbStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            rbStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""RadioButton"">
                    <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
                        <Border x:Name=""Ring"" Width=""16"" Height=""16"" CornerRadius=""8""
                                Background=""{DynamicResource SlabInputBg}"" BorderBrush=""{DynamicResource SlabInputBorder}""
                                BorderThickness=""1.2"" VerticalAlignment=""Center"" Margin=""0,0,7,0"">
                            <Ellipse x:Name=""Dot"" Width=""8"" Height=""8"" Fill=""{DynamicResource SlabHeadingAccent}"" Visibility=""Collapsed""/>
                        </Border>
                        <ContentPresenter VerticalAlignment=""Center"" RecognizesAccessKey=""True""/>
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsChecked"" Value=""True"">
                            <Setter TargetName=""Ring"" Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                            <Setter TargetName=""Dot"" Property=""Visibility"" Value=""Visible""/>
                        </Trigger>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Ring"" Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.5""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(RadioButton)] = rbStyle;

            // Modern TabControl & TabItem
            var tcStyle = new Style(typeof(TabControl));
            tcStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            tcStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            tcStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""TabControl"">
                    <Grid>
                        <Grid.RowDefinitions>
                            <RowDefinition Height=""Auto""/>
                            <RowDefinition Height=""*""/>
                        </Grid.RowDefinitions>
                        <Border BorderBrush=""{DynamicResource SlabCardBorder}"" BorderThickness=""0,0,0,1"">
                            <TabPanel IsItemsHost=""True""/>
                        </Border>
                        <ContentPresenter x:Name=""PART_SelectedContentHost"" Grid.Row=""1"" ContentSource=""SelectedContent"" Margin=""0,6,0,0""/>
                    </Grid>
                </ControlTemplate>")));
            resources[typeof(TabControl)] = tcStyle;

            var tiStyle = new Style(typeof(TabItem));
            tiStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextMuted")));
            tiStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(14, 7, 14, 7)));
            tiStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            tiStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""TabItem"">
                    <Border x:Name=""Bd"" Padding=""{TemplateBinding Padding}"" BorderThickness=""0,0,0,2.5"" BorderBrush=""Transparent"" Background=""Transparent"">
                        <ContentPresenter ContentSource=""Header"" HorizontalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsSelected"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""{DynamicResource SlabHeadingAccent}""/>
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource SlabCardBg}""/>
                            <Setter Property=""Foreground"" Value=""{DynamicResource SlabTextStrong}""/>
                            <Setter Property=""FontWeight"" Value=""SemiBold""/>
                        </Trigger>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource SlabHoverBg}""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(TabItem)] = tiStyle;

            // Modern ListBox & ListBoxItem
            var lbStyle = new Style(typeof(ListBox));
            lbStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabInputBg")));
            lbStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextPrimary")));
            lbStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("SlabCardBorder")));
            lbStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            resources[typeof(ListBox)] = lbStyle;

            var lbiStyle = new Style(typeof(ListBoxItem));
            lbiStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextPrimary")));
            lbiStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            lbiStyle.Triggers.Add(new Trigger
            {
                Property = ListBoxItem.IsSelectedProperty,
                Value = true,
                Setters =
                {
                    new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabSelectedBg")),
                    new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabTextStrong"))
                }
            });
            lbiStyle.Triggers.Add(new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true,
                Setters = { new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabHoverBg")) }
            });
            resources[typeof(ListBoxItem)] = lbiStyle;

            // Separator & ProgressBar
            var sepStyle = new Style(typeof(Separator));
            sepStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabCardBorder")));
            resources[typeof(Separator)] = sepStyle;

            var pbStyle = new Style(typeof(ProgressBar));
            pbStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SlabInputBg")));
            pbStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("SlabCardBorder")));
            pbStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("SlabHeadingAccent")));
            resources[typeof(ProgressBar)] = pbStyle;
        }
    }
}
