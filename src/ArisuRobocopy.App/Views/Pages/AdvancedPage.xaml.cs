using System.Windows.Controls;
using ArisuRobocopy.App.ViewModels;
using Wpf.Ui.Abstractions.Controls;

namespace ArisuRobocopy.App.Views.Pages;

public partial class AdvancedPage : Page, INavigableView<AdvancedViewModel>
{
    public AdvancedPage(AdvancedViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    public AdvancedViewModel ViewModel { get; }
}
