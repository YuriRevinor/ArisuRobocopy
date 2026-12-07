using System.Windows.Controls;
using ArisuRobocopy.App.ViewModels;
using Wpf.Ui.Abstractions.Controls;

namespace ArisuRobocopy.App.Views.Pages;

public partial class JobsPage : Page, INavigableView<JobsViewModel>
{
    public JobsPage(JobsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    public JobsViewModel ViewModel { get; }
}
