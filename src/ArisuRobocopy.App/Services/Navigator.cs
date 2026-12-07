using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;

namespace ArisuRobocopy.App.Services;

public interface INavigator
{
    void Navigate(Type pageType);
}

/// <summary>主窗口创建后绑定 NavigationView。</summary>
public sealed class Navigator : INavigator
{
    private INavigationView? _view;

    public void Attach(INavigationView view) => _view = view;

    public void Navigate(Type pageType) => _view?.Navigate(pageType);
}

/// <summary>NavigationView 从 DI 容器取页面（页面注册为单例以保留状态）。</summary>
public sealed class PageProvider(IServiceProvider services) : INavigationViewPageProvider
{
    public object? GetPage(Type pageType) => services.GetService(pageType);
}
