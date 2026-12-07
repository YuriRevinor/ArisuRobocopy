using System.Windows;
using System.Windows.Controls;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.App.ViewModels;
using Wpf.Ui.Abstractions.Controls;

namespace ArisuRobocopy.App.Views.Pages;

public partial class CopyPage : Page, INavigableView<CopyViewModel>
{
    private readonly INavigator _navigator;

    public CopyPage(CopyViewModel viewModel, INavigator navigator)
    {
        ViewModel = viewModel;
        _navigator = navigator;
        DataContext = viewModel;
        InitializeComponent();
    }

    public CopyViewModel ViewModel { get; }

    private static string[]? DroppedPaths(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;

    private void Sources_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedPaths(e) is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Sources_Drop(object sender, DragEventArgs e)
    {
        if (DroppedPaths(e) is { Length: > 0 } paths)
        {
            ViewModel.AddSources(paths);
        }
    }

    private void Destination_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedPaths(e) is { Length: 1 } ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void Destination_Drop(object sender, DragEventArgs e)
    {
        if (DroppedPaths(e) is { Length: 1 } paths)
        {
            var p = paths[0];
            ViewModel.Destination = Directory.Exists(p) ? p : Path.GetDirectoryName(p) ?? p;
            e.Handled = true;
        }
    }

    private void ImportCommand_Click(object sender, RoutedEventArgs e) => ViewModel.ImportCommandCommand.Execute(null);

    private void ImportRcj_Click(object sender, RoutedEventArgs e) => ViewModel.ImportRcjCommand.Execute(null);

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string format })
        {
            ViewModel.ExportCommand.Execute(format);
        }
    }

    private void MoreOptions_Click(object sender, RoutedEventArgs e) => _navigator.Navigate(typeof(AdvancedPage));
}
