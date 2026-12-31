using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Bảng màu &amp; style WPF đồng bộ hoàn toàn với giao diện Thép sàn 3.0 (SlabModernTheme).
    /// </summary>
    internal static class StairModernTheme
    {
        private static string PreferencePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KStruct", "SlabModernTheme.txt");

        public static bool LoadIsDark()
        {
            try
            {
                if (!File.Exists(PreferencePath)) return true;
                return !File.ReadAllText(PreferencePath).Trim().Equals("Light", StringComparison.OrdinalIgnoreCase);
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
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(PreferencePath, isDark ? "Dark" : "Light");
            }
            catch { }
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
            window.FontFamily = new FontFamily("Segoe UI");
            window.SetResourceReference(Control.BackgroundProperty, "StairWindowBg");
            window.SetResourceReference(Control.ForegroundProperty, "StairTextPrimary");
        }

        public static void ApplyPalette(ResourceDictionary resources, bool isDark)
        {
            if (resources == null) return;
            var palette = isDark
                ? new Dictionary<string, string>
                {
                    { "StairWindowBg",       "#0B1120" },
                    { "StairHeaderBg",       "#111C33" },
                    { "StairHeaderBorder",   "#1E3A5F" },
                    { "StairHeaderTitle",    "#F8FAFC" },
                    { "StairHeaderSub",      "#94A3B8" },
                    { "StairCardBg",         "#131C2E" },
                    { "StairCardBorder",     "#24324A" },
                    { "StairCanvasBg",       "#090E1A" },
                    { "StairInputBg",        "#0F172A" },
                    { "StairInputBorder",    "#334155" },
                    { "StairHoverBg",        "#1E293B" },
                    { "StairPressedBg",      "#293548" },
                    { "StairSelectedBg",     "#1E3A5F" },
                    { "StairTextStrong",     "#F8FAFC" },
                    { "StairTextPrimary",    "#E2E8F0" },
                    { "StairTextMuted",      "#94A3B8" },
                    { "StairHeadingAccent",  "#38BDF8" },
                    { "StairPrimaryBtnBg",   "#0284C7" },
                    { "StairPrimaryBtnHover","#0369A1" },
                    { "StairPrimaryBtnText", "#FFFFFF" }
                }
                : new Dictionary<string, string>
                {
                    { "StairWindowBg",       "#F3F6FB" },
                    { "StairHeaderBg",       "#16324F" },
                    { "StairHeaderBorder",   "#1E3A5F" },
                    { "StairHeaderTitle",    "#FFFFFF" },
                    { "StairHeaderSub",      "#CBD5E1" },
                    { "StairCardBg",         "#FFFFFF" },
                    { "StairCardBorder",     "#D5E1EE" },
                    { "StairCanvasBg",       "#FFFFFF" },
                    { "StairInputBg",        "#FFFFFF" },
                    { "StairInputBorder",    "#CBD5E1" },
                    { "StairHoverBg",        "#EFF6FF" },
                    { "StairPressedBg",      "#DBEAFE" },
                    { "StairSelectedBg",     "#E0F2FE" },
                    { "StairTextStrong",     "#0F172A" },
                    { "StairTextPrimary",    "#1E293B" },
                    { "StairTextMuted",      "#64748B" },
                    { "StairHeadingAccent",  "#0369A1" },
                    { "StairPrimaryBtnBg",   "#16324F" },
                    { "StairPrimaryBtnHover","#1E4268" },
                    { "StairPrimaryBtnText", "#FFFFFF" }
                };

            foreach (var kv in palette)
                resources[kv.Key] = BrushFromHex(kv.Value);
        }

        public static void StylePrimaryButton(Button button)
        {
            if (button == null) return;
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("StairPrimaryBtnBg")));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("StairPrimaryBtnText")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("StairHeadingAccent")));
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
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource StairPrimaryBtnHover}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            button.Style = style;
        }

        private static void RegisterStyles(ResourceDictionary resources)
        {
            var tbStyle = new Style(typeof(TextBlock));
            tbStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("StairTextPrimary")));
            resources[typeof(TextBlock)] = tbStyle;

            var chkStyle = new Style(typeof(CheckBox));
            chkStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("StairTextPrimary")));
            resources[typeof(CheckBox)] = chkStyle;

            var gbStyle = new Style(typeof(GroupBox));
            gbStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("StairHeadingAccent")));
            gbStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("StairCardBorder")));
            gbStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("StairCardBg")));
            gbStyle.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            gbStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""GroupBox"">
                    <Border Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""1"" CornerRadius=""6"" Padding=""8"">
                        <DockPanel>
                            <ContentPresenter DockPanel.Dock=""Top"" ContentSource=""Header"" Margin=""0,0,0,6""/>
                            <ContentPresenter TextElement.FontWeight=""Normal""/>
                        </DockPanel>
                    </Border>
                </ControlTemplate>")));
            resources[typeof(GroupBox)] = gbStyle;

            var btnStyle = new Style(typeof(Button));
            btnStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("StairCardBg")));
            btnStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("StairTextStrong")));
            btnStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("StairInputBorder")));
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
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource StairHoverBg}""/>
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""{DynamicResource StairHeadingAccent}""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource StairPressedBg}""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(Button)] = btnStyle;

            var txtStyle = new Style(typeof(TextBox));
            txtStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("StairInputBg")));
            txtStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("StairTextStrong")));
            txtStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("StairInputBorder")));
            txtStyle.Setters.Add(new Setter(TextBox.CaretBrushProperty, new DynamicResourceExtension("StairTextStrong")));
            resources[typeof(TextBox)] = txtStyle;

            var cbStyle = new Style(typeof(ComboBox));
            cbStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("StairInputBg")));
            cbStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("StairTextStrong")));
            cbStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("StairInputBorder")));
            resources[typeof(ComboBox)] = cbStyle;

            var cbiStyle = new Style(typeof(ComboBoxItem));
            cbiStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("StairCardBg")));
            cbiStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("StairTextStrong")));
            resources[typeof(ComboBoxItem)] = cbiStyle;
        }
    }
}
