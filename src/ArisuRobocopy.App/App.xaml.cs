using System.Windows;
using System.Windows.Threading;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.App.ViewModels;
using ArisuRobocopy.App.Views;
using ArisuRobocopy.App.Views.Pages;
using ArisuRobocopy.Core.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui;

namespace ArisuRobocopy.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    public static IServiceProvider Services => ((App)Current)._services!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var services = new ServiceCollection();

        services.AddSingleton(new AppPaths());
        services.AddSingleton<DataStore>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<LocalizationService>();
        services.AddSingleton<AppThemeService>();
        services.AddSingleton<JobLibrary>();
        services.AddSingleton<HistoryService>();
        services.AddSingleton<EditorService>();
        services.AddSingleton<RunService>();
        services.AddSingleton<Navigator>();
        services.AddSingleton<INavigator>(sp => sp.GetRequiredService<Navigator>());
        services.AddSingleton<PageProvider>();
        services.AddSingleton<IContentDialogService, ContentDialogService>();
        services.AddSingleton<ISnackbarService, SnackbarService>();
        services.AddSingleton<DialogService>();

        services.AddSingleton<CopyViewModel>();
        services.AddSingleton<AdvancedViewModel>();
        services.AddSingleton<RunViewModel>();
        services.AddSingleton<JobsViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<SettingsViewModel>();

        services.AddSingleton<CopyPage>();
        services.AddSingleton<AdvancedPage>();
        services.AddSingleton<RunPage>();
        services.AddSingleton<JobsPage>();
        services.AddSingleton<HistoryPage>();
        services.AddSingleton<SettingsPage>();
        services.AddSingleton<MainWindow>();

        _services = services.BuildServiceProvider();

        var settings = _services.GetRequiredService<SettingsService>();
        _services.GetRequiredService<LocalizationService>().Apply(settings.Settings.Language);

        // 便携版：数据只写在程序目录下，不可写时提示用户
        var paths = _services.GetRequiredService<AppPaths>();
        if (!paths.CanWrite())
        {
            MessageBox.Show(Loc.F("App.ReadOnly", paths.DataDirectory), "Arisu Robocopy", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        var window = _services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        MessageBox.Show(e.Exception.ToString(), "Arisu Robocopy", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
