using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingReport
    {
        internal static void Show(string title, string summary, IEnumerable<string> warnings, IEnumerable<string> skipped)
        {
            var sections = new List<string> { summary };
            var failures = skipped.Distinct().ToList();
            var details = warnings.Distinct().ToList();
            if (failures.Count > 0) sections.Add("BỎ QUA:\n" + string.Join("\n", failures));
            if (details.Count > 0) sections.Add("CHI TIẾT CẢNH BÁO:\n" + string.Join("\n", details));
            var text = new TextBox
            {
                Text = string.Join("\n\n", sections), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(12)
            };
            var window = new Window
            {
                Title = title, Width = 760, Height = 560, MinWidth = 420, MinHeight = 240,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = text,
                ShowInTaskbar = false
            };
            window.ShowDialog();
        }
    }
}
