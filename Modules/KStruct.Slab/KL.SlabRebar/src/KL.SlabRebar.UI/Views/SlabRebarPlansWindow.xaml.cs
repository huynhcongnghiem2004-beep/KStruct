using System;
using System.Windows;
using System.Windows.Controls;
using KL.SlabRebar.UI.Themes;
using KL.SlabRebar.UI.ViewModels;

namespace KL.SlabRebar.UI.Views
{
    public partial class SlabRebarPlansWindow : Window
    {
        public SlabRebarPlansViewModel ViewModel { get; }
        public event Action PreviewRequested;
        public event Action UpdateRequested;
        public event Action GenerateRequested;
        public event Action ExportBbsRequested;
        public event Action ExportPdfRequested;
        public event Action ExportDwgRequested;
        public event Action CancelRequested;

        private bool _isDark;

        public SlabRebarPlansWindow(SlabRebarPlansViewModel viewModel)
        {
            _isDark = SlabModernTheme.LoadIsDark();
            SlabModernTheme.Apply(this, _isDark);

            WpfHotReloadHelper.LoadComponentSafe(this, "views/slabrebarplanswindow.baml", InitializeComponent);
            SlabModernTheme.Apply(this, _isDark);

            ViewModel = viewModel ?? new SlabRebarPlansViewModel();
            DataContext = ViewModel;

            BtnPreview = (Button)FindName("BtnPreview");
            BtnUpdate = FindName("BtnUpdate") as Button;
            BtnGenerate = (Button)FindName("BtnGenerate");
            BtnExportBbs = (Button)FindName("BtnExportBbs");
            BtnExportPdf = (Button)FindName("BtnExportPdf");
            BtnExportDwg = (Button)FindName("BtnExportDwg");
            BtnCancel = (Button)FindName("BtnCancel");
            var cbTheme = FindName("CbTheme") as ComboBox;

            SlabModernTheme.StylePrimaryButton(BtnGenerate);
            if (cbTheme != null)
            {
                cbTheme.SelectedIndex = _isDark ? 0 : 1;
                cbTheme.SelectionChanged += (_, __) =>
                {
                    _isDark = cbTheme.SelectedIndex == 0;
                    SlabModernTheme.ApplyPalette(Resources, _isDark);
                    SlabModernTheme.SaveIsDark(_isDark);
                };
            }

            BtnPreview.Click += (_, __) => PreviewRequested?.Invoke();
            if (BtnUpdate != null) BtnUpdate.Click += (_, __) => UpdateRequested?.Invoke();
            BtnGenerate.Click += (_, __) => GenerateRequested?.Invoke();
            if (BtnExportBbs != null) BtnExportBbs.Click += (_, __) => ExportBbsRequested?.Invoke();
            if (BtnExportPdf != null) BtnExportPdf.Click += (_, __) => ExportPdfRequested?.Invoke();
            if (BtnExportDwg != null) BtnExportDwg.Click += (_, __) => ExportDwgRequested?.Invoke();
            BtnCancel.Click += (_, __) =>
            {
                CancelRequested?.Invoke();
                Close();
            };
        }
    }
}
