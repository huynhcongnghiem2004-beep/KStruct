using System;
using System.Windows;
using KL.SlabRebar.UI.ViewModels;

namespace KL.SlabRebar.UI.Views
{
    public partial class SlabRebarWindow : Window
    {
        public SlabRebarViewModel ViewModel { get; }
        public event Action PreviewRequested;
        public event Action CreateRequested;

        public SlabRebarWindow(SlabRebarViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel ?? new SlabRebarViewModel();
            DataContext = ViewModel;

            BtnPreview.Click += (_, __) => PreviewRequested?.Invoke();
            BtnCreate.Click += (_, __) => CreateRequested?.Invoke();
            BtnClose.Click += (_, __) => Close();
        }
    }
}
