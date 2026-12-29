using System;
using System.Windows;
using KL.SlabRebar.UI.ViewModels;

namespace KL.SlabRebar.UI.Views
{
    public partial class SlabRebarPlansWindow : Window
    {
        public SlabRebarPlansViewModel ViewModel { get; }
        public event Action PreviewRequested;
        public event Action GenerateRequested;
        public event Action ExportBbsRequested;
        public event Action ExportPdfRequested;
        public event Action ExportDwgRequested;
        public event Action CancelRequested;

        public SlabRebarPlansWindow(SlabRebarPlansViewModel viewModel)
        {
            WpfHotReloadHelper.LoadComponentSafe(this, "views/slabrebarplanswindow.baml", InitializeComponent);
            ViewModel = viewModel ?? new SlabRebarPlansViewModel();
            DataContext = ViewModel;

            BtnPreview = (System.Windows.Controls.Button)FindName("BtnPreview");
            BtnGenerate = (System.Windows.Controls.Button)FindName("BtnGenerate");
            BtnExportBbs = (System.Windows.Controls.Button)FindName("BtnExportBbs");
            BtnExportPdf = (System.Windows.Controls.Button)FindName("BtnExportPdf");
            BtnExportDwg = (System.Windows.Controls.Button)FindName("BtnExportDwg");
            BtnCancel = (System.Windows.Controls.Button)FindName("BtnCancel");

            BtnPreview.Click += (_, __) => PreviewRequested?.Invoke();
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
