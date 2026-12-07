using System.Windows.Controls;
using ArisuRobocopy.App.ViewModels;
using Wpf.Ui.Abstractions.Controls;

namespace ArisuRobocopy.App.Views.Pages;

public partial class HistoryPage : Page, INavigableView<HistoryViewModel>
{
    public HistoryPage(HistoryViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    public HistoryViewModel ViewModel { get; }
}
