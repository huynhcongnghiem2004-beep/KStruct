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
            InitializeComponent();
            ViewModel = viewModel ?? new SlabRebarPlansViewModel();
            DataContext = ViewModel;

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
