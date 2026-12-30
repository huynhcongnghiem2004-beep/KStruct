using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace SDK_HD.KStruct
{
    public static class KStructModernTheme
    {
        private const string AppliedKey = "__KStructModernThemeApplied";
        private static bool _registered;

        public static void RegisterModuleWindows()
        {
            if (_registered) return;

            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(OnWindowLoaded), true);
            _registered = true;
        }

        public static void Apply(Window window)
        {
            if (window == null || window.Resources.Contains(AppliedKey)) return;

            ApplyPalette(window.Resources);
            RegisterStyles(window.Resources);
            window.SetResourceReference(Control.BackgroundProperty, "KStructThemeWindow");
            window.SetResourceReference(Control.ForegroundProperty, "KStructThemeText");
            window.Resources[AppliedKey] = true;
            ApplyVisualOverrides(window, window.Resources);
        }

        private static void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (!(sender is Window window) || HasExistingTheme(window) || !IsKStructModuleWindow(window))
                return;

            Apply(window);
        }

        private static bool HasExistingTheme(Window window)
        {
            return window.Resources.Contains("ThemeWindow") ||
                window.Resources.Contains("SlabWindowBg") ||
                window.Resources.Contains("KStructThemeWindow");
        }

        private static bool IsKStructModuleWindow(Window window)
        {
            for (Window current = window; current != null; current = current.Owner)
            {
                string assemblyName = current.GetType().Assembly.GetName().Name;
                if (string.Equals(assemblyName, "KStruct.Beam", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(assemblyName, "KStruct.Foundation", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(assemblyName, "KStruct.Column", StringComparison.OrdinalIgnoreCase))
                    return true;

                string title = current.Title ?? string.Empty;
                if (title.IndexOf("beam", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("dầm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("footing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("móng", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("column", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("cột", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("pile", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("cọc", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        private static void ApplyPalette(ResourceDictionary resources)
        {
            var palette = new Dictionary<string, string>
            {
                { "KStructThemeWindow", "#0B1120" },
                { "KStructThemeHeader", "#111C33" },
                { "KStructThemeCard", "#131C2E" },
                { "KStructThemeCardHeader", "#17233A" },
                { "KStructThemeCanvas", "#090E1A" },
                { "KStructThemeInput", "#0F172A" },
                { "KStructThemeBorder", "#24324A" },
                { "KStructThemeInputBorder", "#334155" },
                { "KStructThemeText", "#E2E8F0" },
                { "KStructThemeTextStrong", "#F8FAFC" },
                { "KStructThemeTextMuted", "#94A3B8" },
                { "KStructThemeAccent", "#38BDF8" },
                { "KStructThemePrimary", "#0284C7" },
                { "KStructThemePrimaryHover", "#0369A1" },
                { "KStructThemeHover", "#1E293B" },
                { "KStructThemePressed", "#293548" },
                { "KStructThemeSelected", "#1E3A5F" },
                { "KStructThemeWarning", "#F59E0B" }
            };

            foreach (KeyValuePair<string, string> item in palette)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(item.Value));
                brush.Freeze();
                resources[item.Key] = brush;
            }
        }

        private static void RegisterStyles(ResourceDictionary resources)
        {
            var textStyle = StyleFor(resources, typeof(TextBlock));
            textStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeText")));
            resources[typeof(TextBlock)] = textStyle;

            var labelStyle = StyleFor(resources, typeof(Label));
            labelStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeText")));
            resources[typeof(Label)] = labelStyle;

            var buttonStyle = StyleFor(resources, typeof(Button));
            buttonStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeCard")));
            buttonStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeTextStrong")));
            buttonStyle.Setters.Add(new Setter(Control.BorderBrushProperty,
                new DynamicResourceExtension("KStructThemeInputBorder")));
            buttonStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            buttonStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 5, 10, 5)));
            buttonStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            buttonStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Button"">
                    <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""6"">
                        <ContentPresenter Margin=""{TemplateBinding Padding}"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource KStructThemeHover}""/>
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""{DynamicResource KStructThemeAccent}""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""{DynamicResource KStructThemePressed}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>")));
            resources[typeof(Button)] = buttonStyle;

            var textBoxStyle = StyleFor(resources, typeof(TextBox));
            textBoxStyle.Setters.Add(new Setter(Control.MinHeightProperty, 28.0));
            textBoxStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            textBoxStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeInput")));
            textBoxStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeTextStrong")));
            textBoxStyle.Setters.Add(new Setter(Control.BorderBrushProperty,
                new DynamicResourceExtension("KStructThemeInputBorder")));
            textBoxStyle.Setters.Add(new Setter(TextBox.CaretBrushProperty,
                new DynamicResourceExtension("KStructThemeTextStrong")));
            resources[typeof(TextBox)] = textBoxStyle;

            var comboStyle = StyleFor(resources, typeof(ComboBox));
            comboStyle.Setters.Add(new Setter(Control.MinHeightProperty, 28.0));
            comboStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            comboStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeInput")));
            comboStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeTextStrong")));
            comboStyle.Setters.Add(new Setter(Control.BorderBrushProperty,
                new DynamicResourceExtension("KStructThemeInputBorder")));
            resources[typeof(ComboBox)] = comboStyle;

            var comboItemStyle = StyleFor(resources, typeof(ComboBoxItem));
            comboItemStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeCard")));
            comboItemStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeTextStrong")));
            comboItemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            comboItemStyle.Triggers.Add(new Trigger
            {
                Property = ComboBoxItem.IsHighlightedProperty,
                Value = true,
                Setters = { new Setter(Control.BackgroundProperty, new DynamicResourceExtension("KStructThemeSelected")) }
            });
            resources[typeof(ComboBoxItem)] = comboItemStyle;

            var checkStyle = StyleFor(resources, typeof(CheckBox));
            checkStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeText")));
            resources[typeof(CheckBox)] = checkStyle;

            var radioStyle = StyleFor(resources, typeof(RadioButton));
            radioStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeText")));
            resources[typeof(RadioButton)] = radioStyle;

            var groupStyle = StyleFor(resources, typeof(GroupBox));
            groupStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeAccent")));
            groupStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeCard")));
            groupStyle.Setters.Add(new Setter(Control.BorderBrushProperty,
                new DynamicResourceExtension("KStructThemeBorder")));
            resources[typeof(GroupBox)] = groupStyle;

            var listStyle = StyleFor(resources, typeof(ListBox));
            listStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeCard")));
            listStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeText")));
            listStyle.Setters.Add(new Setter(Control.BorderBrushProperty,
                new DynamicResourceExtension("KStructThemeInputBorder")));
            resources[typeof(ListBox)] = listStyle;

            var listItemStyle = StyleFor(resources, typeof(ListBoxItem));
            listItemStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            listItemStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeText")));
            listItemStyle.Triggers.Add(new Trigger
            {
                Property = ListBoxItem.IsSelectedProperty,
                Value = true,
                Setters =
                {
                    new Setter(Control.BackgroundProperty, new DynamicResourceExtension("KStructThemeSelected")),
                    new Setter(Control.ForegroundProperty, new DynamicResourceExtension("KStructThemeTextStrong"))
                }
            });
            resources[typeof(ListBoxItem)] = listItemStyle;

            var dataGridStyle = StyleFor(resources, typeof(DataGrid));
            dataGridStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeCard")));
            dataGridStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeText")));
            dataGridStyle.Setters.Add(new Setter(Control.BorderBrushProperty,
                new DynamicResourceExtension("KStructThemeBorder")));
            dataGridStyle.Setters.Add(new Setter(DataGrid.RowBackgroundProperty,
                new DynamicResourceExtension("KStructThemeCard")));
            dataGridStyle.Setters.Add(new Setter(DataGrid.AlternatingRowBackgroundProperty,
                new DynamicResourceExtension("KStructThemeCardHeader")));
            dataGridStyle.Setters.Add(new Setter(DataGrid.GridLinesVisibilityProperty, DataGridGridLinesVisibility.Horizontal));
            dataGridStyle.Setters.Add(new Setter(DataGrid.HorizontalGridLinesBrushProperty,
                new DynamicResourceExtension("KStructThemeBorder")));
            resources[typeof(DataGrid)] = dataGridStyle;

            var headerStyle = StyleFor(resources, typeof(DataGridColumnHeader));
            headerStyle.Setters.Add(new Setter(Control.BackgroundProperty,
                new DynamicResourceExtension("KStructThemeHeader")));
            headerStyle.Setters.Add(new Setter(Control.ForegroundProperty,
                new DynamicResourceExtension("KStructThemeTextStrong")));
            headerStyle.Setters.Add(new Setter(Control.BorderBrushProperty,
                new DynamicResourceExtension("KStructThemeBorder")));
            headerStyle.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            resources[typeof(DataGridColumnHeader)] = headerStyle;
        }

        private static Style StyleFor(ResourceDictionary resources, Type targetType)
        {
            Style existing = resources.Contains(targetType) ? resources[targetType] as Style : null;
            return existing == null ? new Style(targetType) : new Style(targetType, existing);
        }

        private static void ApplyVisualOverrides(DependencyObject current, ResourceDictionary resources)
        {
            if (current is FrameworkElement element)
            {
                if (element is Control control)
                {
                    if (control.Style == null)
                    {
                        Style style = FindStyle(resources, control.GetType());
                        if (style != null) control.Style = style;
                    }

                    if (IsLightSurface(control.Background))
                        control.Background = GetBrush(resources, "KStructThemeCard");
                    if (IsLightSurface(control.BorderBrush))
                        control.BorderBrush = GetBrush(resources, "KStructThemeBorder");
                    if (IsDarkText(control.Foreground))
                        control.Foreground = GetBrush(resources, "KStructThemeText");
                }

                if (element is TextBlock textBlock && IsDarkText(textBlock.Foreground))
                    textBlock.Foreground = GetBrush(resources, "KStructThemeText");

                if (element is Border border)
                {
                    if (IsLightSurface(border.Background))
                        border.Background = GetBrush(resources, "KStructThemeCard");
                    if (IsLightSurface(border.BorderBrush))
                        border.BorderBrush = GetBrush(resources, "KStructThemeBorder");
                }

                if (element is Panel panel && IsLightSurface(panel.Background))
                    panel.Background = GetBrush(resources,
                        panel is Canvas ? "KStructThemeCanvas" : "KStructThemeCard");
            }

            if (!(current is Visual) && !(current is Visual3D)) return;
            int count = VisualTreeHelper.GetChildrenCount(current);
            for (int i = 0; i < count; i++)
                ApplyVisualOverrides(VisualTreeHelper.GetChild(current, i), resources);
        }

        private static Style FindStyle(ResourceDictionary resources, Type type)
        {
            for (Type candidate = type; candidate != null; candidate = candidate.BaseType)
            {
                if (resources.Contains(candidate) && resources[candidate] is Style style)
                    return style;
            }
            return null;
        }

        private static Brush GetBrush(ResourceDictionary resources, string key)
        {
            return resources[key] as Brush;
        }

        private static bool IsLightSurface(Brush brush)
        {
            if (!(brush is SolidColorBrush solid) || solid.Color.A == 0) return false;
            Color color = solid.Color;
            int minimum = Math.Min(color.R, Math.Min(color.G, color.B));
            int maximum = Math.Max(color.R, Math.Max(color.G, color.B));
            return minimum >= 215 && maximum - minimum <= 16;
        }

        private static bool IsDarkText(Brush brush)
        {
            if (!(brush is SolidColorBrush solid) || solid.Color.A == 0) return false;
            Color color = solid.Color;
            int maximum = Math.Max(color.R, Math.Max(color.G, color.B));
            bool nearBlack = maximum <= 95;
            bool darkBlue = maximum <= 135 && color.B >= color.G && color.G >= color.R;
            return nearBlack || darkBlue;
        }
    }
}
