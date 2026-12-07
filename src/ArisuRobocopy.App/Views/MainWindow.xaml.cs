using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.App.ViewModels;
using ArisuRobocopy.App.Views.Pages;
using Wpf.Ui;
using Wpf.Ui.Controls;

namespace ArisuRobocopy.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly SettingsService _settings;
    private readonly EditorService _editor;
    private readonly RunService _run;
    private readonly DialogService _dialogs;
    private bool _closeConfirmed;

    public MainWindow(
        SettingsService settings,
        AppThemeService theme,
        PageProvider pages,
        Navigator navigator,
        IContentDialogService dialogService,
        ISnackbarService snackbar,
        EditorService editor,
        RunService run,
        RunViewModel runVm,
        DialogService dialogs)
    {
        _settings = settings;
        _editor = editor;
        _run = run;
        _dialogs = dialogs;

        InitializeComponent();

        // 不超过屏幕工作区（高 DPI 缩放下 900 可能超出）
        var work = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(settings.Settings.WindowWidth, work.Width));
        Height = Math.Max(MinHeight, Math.Min(settings.Settings.WindowHeight, work.Height));

        RootNavigation.SetPageProviderService(pages);
        navigator.Attach(RootNavigation);
        dialogService.SetDialogHost(DialogHost);
        snackbar.SetSnackbarPresenter(SnackbarPresenter);

        // 任务栏进度
        BindingOperations.SetBinding(Taskbar, System.Windows.Shell.TaskbarItemInfo.ProgressStateProperty, new Binding(nameof(RunViewModel.TaskbarState)) { Source = runVm });
        BindingOperations.SetBinding(Taskbar, System.Windows.Shell.TaskbarItemInfo.ProgressValueProperty, new Binding(nameof(RunViewModel.TaskbarValue)) { Source = runVm });

        theme.Apply(settings.Settings.Theme, this);
        Loaded += (_, _) => RootNavigation.Navigate(typeof(CopyPage));
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_run.IsRunning && !_closeConfirmed)
        {
            e.Cancel = true;
            var r = await _dialogs.ConfirmAsync(Loc.T("Close.Title"), Loc.T("Close.Body"), Loc.T("Close.Confirm"), danger: true);
            if (r != ConfirmResult.Primary)
            {
                return;
            }

            _closeConfirmed = true;
            _run.CancelAll();
            Close();
            return;
        }

        if (WindowState == WindowState.Normal)
        {
            _settings.Settings.WindowWidth = Width;
            _settings.Settings.WindowHeight = Height;
        }

        _editor.SaveDraft();
        base.OnClosing(e);
    }
}
