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
        public event Action CancelRequested;

        public SlabRebarPlansWindow(SlabRebarPlansViewModel viewModel)
        {
            WpfHotReloadHelper.LoadComponentSafe(this, "views/slabrebarplanswindow.baml", InitializeComponent);
            ViewModel = viewModel ?? new SlabRebarPlansViewModel();
            DataContext = ViewModel;

            BtnPreview = (System.Windows.Controls.Button)FindName("BtnPreview");
            BtnGenerate = (System.Windows.Controls.Button)FindName("BtnGenerate");
            BtnCancel = (System.Windows.Controls.Button)FindName("BtnCancel");

            BtnPreview.Click += (_, __) => PreviewRequested?.Invoke();
            BtnGenerate.Click += (_, __) => GenerateRequested?.Invoke();
            BtnCancel.Click += (_, __) =>
            {
                CancelRequested?.Invoke();
                Close();
            };
        }
    }
}
