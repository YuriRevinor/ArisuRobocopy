using System.Windows.Controls;
using System.Windows.Threading;
using ArisuRobocopy.App.ViewModels;
using Wpf.Ui.Abstractions.Controls;

namespace ArisuRobocopy.App.Views.Pages;

public partial class RunPage : Page, INavigableView<RunViewModel>
{
    public RunPage(RunViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.LogAppended += (_, _) => ScrollToEnd();
    }

    public RunViewModel ViewModel { get; }

    private void ScrollToEnd()
    {
        if (!ViewModel.AutoScroll || LogList.Items.Count == 0 || !IsVisible)
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (LogList.Items.Count > 0)
            {
                LogList.ScrollIntoView(LogList.Items[^1]);
            }
        });
    }
}
