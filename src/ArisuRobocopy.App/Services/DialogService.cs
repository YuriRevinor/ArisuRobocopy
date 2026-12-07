using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Wpf.Ui;
using Wpf.Ui.Controls;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace ArisuRobocopy.App.Services;

public enum ConfirmResult
{
    Primary,
    Secondary,
    Cancel,
}

/// <summary>对话框、文件选择与提示条。</summary>
public sealed class DialogService(IContentDialogService dialogs, ISnackbarService snackbar)
{
    public async Task<ConfirmResult> ConfirmAsync(string title, object content, string primary, string? secondary = null, string? close = null, bool danger = false)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content is string s ? new System.Windows.Controls.TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 } : content,
            PrimaryButtonText = primary,
            SecondaryButtonText = secondary ?? string.Empty,
            IsSecondaryButtonEnabled = secondary is not null,
            CloseButtonText = close ?? Loc.T("Common.Cancel"),
            DefaultButton = danger ? ContentDialogButton.Close : ContentDialogButton.Primary,
            PrimaryButtonAppearance = danger ? ControlAppearance.Danger : ControlAppearance.Primary,
        };

        var result = await dialogs.ShowAsync(dialog, CancellationToken.None);
        return result switch
        {
            ContentDialogResult.Primary => ConfirmResult.Primary,
            ContentDialogResult.Secondary => ConfirmResult.Secondary,
            _ => ConfirmResult.Cancel,
        };
    }

    public async Task<string?> PromptAsync(string title, string placeholder, string initial = "", bool multiline = false)
    {
        var box = new TextBox
        {
            PlaceholderText = placeholder,
            Text = initial,
            MinWidth = 480,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = multiline ? 120 : 0,
            FontFamily = multiline ? new System.Windows.Media.FontFamily("Cascadia Mono, Consolas") : new System.Windows.Media.FontFamily("Segoe UI Variable Text, Microsoft YaHei UI"),
        };

        var dialog = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = Loc.T("Common.OK"),
            CloseButtonText = Loc.T("Common.Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Loaded += (_, _) => box.Focus();

        var result = await dialogs.ShowAsync(dialog, CancellationToken.None);
        return result == ContentDialogResult.Primary ? box.Text : null;
    }

    public void Toast(string title, string message, ControlAppearance appearance = ControlAppearance.Secondary, SymbolRegular icon = SymbolRegular.Info24) =>
        snackbar.Show(title, message, appearance, new SymbolIcon(icon), TimeSpan.FromSeconds(4));

    public static string[] PickFolders(bool multiple)
    {
        var dlg = new OpenFolderDialog { Multiselect = multiple };
        return dlg.ShowDialog() == true ? dlg.FolderNames : [];
    }

    public static string[] PickFiles(string? filter = null, bool multiple = true)
    {
        var dlg = new OpenFileDialog { Multiselect = multiple, Filter = filter ?? Loc.T("Filter.AllFiles") };
        return dlg.ShowDialog() == true ? dlg.FileNames : [];
    }

    public static string? PickSave(string filter, string defaultName)
    {
        var dlg = new SaveFileDialog { Filter = filter, FileName = defaultName, AddExtension = true };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }
}
