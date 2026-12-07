using System.Collections.ObjectModel;
using System.Reflection;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.Core.Command;
using ArisuRobocopy.Core.Execution;
using ArisuRobocopy.Core.Jobs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace ArisuRobocopy.App.ViewModels;

/// <summary>任务页：队列、已保存任务、我的预设。</summary>
public sealed partial class JobsViewModel(RunService run, JobLibrary library, EditorService editor, DialogService dialogs, INavigator navigator, CopyViewModel copy) : ObservableObject
{
    public RunService Run => run;

    public ObservableCollection<CopyJob> Jobs => library.Jobs;

    public ObservableCollection<Preset> Presets => library.UserPresets;

    public static string Describe(CopyJob job) => CommandBuilder.Join(CommandBuilder.BuildOptionTokens(job.Options));

    [RelayCommand]
    private Task StartQueueAsync()
    {
        navigator.Navigate(typeof(Views.Pages.RunPage));
        return run.StartAsync();
    }

    [RelayCommand]
    private void CancelQueue() => run.CancelAll();

    [RelayCommand]
    private void ClearFinished() => run.ClearFinished();

    [RelayCommand]
    private void RemoveQueued(QueueItem item) => run.Remove(item);

    [RelayCommand]
    private void MoveUp(QueueItem item) => run.Move(item, -1);

    [RelayCommand]
    private void MoveDown(QueueItem item) => run.Move(item, 1);

    [RelayCommand]
    private void Edit(CopyJob job)
    {
        editor.Load(job);
        navigator.Navigate(typeof(Views.Pages.CopyPage));
    }

    [RelayCommand]
    private void EnqueueJob(CopyJob job)
    {
        run.Enqueue(job, simulate: false);
        dialogs.Toast(Loc.T("Copy.Queued"), Loc.F("Copy.QueuedDetail", job.Name), ControlAppearance.Info, SymbolRegular.TaskListLtr24);
    }

    [RelayCommand]
    private Task RunJobAsync(CopyJob job)
    {
        // 载入编辑器后走复制页的启动流程，危险参数与权限确认不会被绕过。
        editor.Load(job);
        return copy.StartCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void Duplicate(CopyJob job)
    {
        var copy = job.Clone(newId: true);
        copy.Name = Loc.F("Jobs.CopyOf", job.Name);
        library.SaveJob(copy);
    }

    [RelayCommand]
    private async Task DeleteJobAsync(CopyJob job)
    {
        var r = await dialogs.ConfirmAsync(Loc.T("Jobs.DeleteTitle"), Loc.F("Jobs.DeleteBody", job.Name), Loc.T("Common.Delete"), danger: true);
        if (r == ConfirmResult.Primary)
        {
            library.DeleteJob(job);
        }
    }

    [RelayCommand]
    private async Task RenameJobAsync(CopyJob job)
    {
        var name = await dialogs.PromptAsync(Loc.T("Jobs.Rename"), Loc.T("Copy.JobNamePlaceholder"), job.Name);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var copy = job.Clone();
            copy.Name = name.Trim();
            library.SaveJob(copy);
        }
    }

    [RelayCommand]
    private void ApplyPreset(Preset preset)
    {
        editor.Job.Options.ReplaceWith(preset.Options);
        navigator.Navigate(typeof(Views.Pages.CopyPage));
    }

    [RelayCommand]
    private void DeletePreset(Preset preset) => library.DeletePreset(preset);
}

/// <summary>历史页。</summary>
public sealed partial class HistoryViewModel(HistoryService history, EditorService editor, DialogService dialogs, INavigator navigator) : ObservableObject
{
    public ObservableCollection<HistoryEntry> Entries => history.Entries;

    public static string Outcome(HistoryEntry e) =>
        e.Cancelled ? Loc.T("History.Cancelled")
        : e.Simulated ? Loc.T("History.Simulated")
        : ExitCodes.IsSuccess(e.ExitCode) ? Loc.T("History.Success")
        : Loc.F("History.FailedCode", e.ExitCode);

    [RelayCommand]
    private void Reload(HistoryEntry entry)
    {
        editor.Load(entry.Job, keepIdentity: false);
        navigator.Navigate(typeof(Views.Pages.CopyPage));
    }

    [RelayCommand]
    private void OpenLog(HistoryEntry entry)
    {
        var log = entry.LogPaths.LastOrDefault(File.Exists);
        if (log is null)
        {
            dialogs.Toast(Loc.T("Common.Error"), Loc.T("History.LogMissing"), ControlAppearance.Caution, SymbolRegular.Warning24);
            return;
        }

        ShellHelper.Open(log);
    }

    [RelayCommand]
    private void CopyCommand(HistoryEntry entry)
    {
        try
        {
            System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, entry.Commands));
            dialogs.Toast(Loc.T("Common.Copied"), Loc.T("Copy.CommandCopied"), ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
        }
    }

    [RelayCommand]
    private void Delete(HistoryEntry entry) => history.Remove(entry);

    [RelayCommand]
    private async Task ClearAsync()
    {
        var r = await dialogs.ConfirmAsync(Loc.T("History.ClearTitle"), Loc.T("History.ClearBody"), Loc.T("Common.Delete"), danger: true);
        if (r == ConfirmResult.Primary)
        {
            history.Clear();
        }
    }
}

public sealed record Choice(string Value, string Label);

/// <summary>设置页。</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly AppThemeService _theme;
    private readonly LocalizationService _loc;
    private readonly EditorService _editor;
    private readonly JobLibrary _library;
    private bool _loading;

    public SettingsViewModel(SettingsService settings, AppThemeService theme, LocalizationService loc, EditorService editor, JobLibrary library)
    {
        _settings = settings;
        _theme = theme;
        _loc = loc;
        _editor = editor;
        _library = library;
        library.UserPresets.CollectionChanged += (_, _) => BuildStartupChoices();
        settings.PresetsChanged += (_, _) =>
        {
            Load();
            BuildPresetChoices();
            BuildStartupChoices();
        };
        Load();
        loc.LanguageChanged += (_, _) =>
        {
            BuildChoices();
            Load();
            BuildPresetChoices();
            BuildStartupChoices();
        };
        BuildChoices();
        BuildPresetChoices();
        BuildStartupChoices();
    }

    public ObservableCollection<Choice> Themes { get; } = [];

    public ObservableCollection<Choice> Languages { get; } = [];

    [ObservableProperty]
    public partial Choice? SelectedTheme { get; set; }

    [ObservableProperty]
    public partial Choice? SelectedLanguage { get; set; }

    [ObservableProperty]
    public partial bool IncludeSourceFolderDefault { get; set; }

    [ObservableProperty]
    public partial bool PreScan { get; set; }

    [ObservableProperty]
    public partial bool ConfirmDangerous { get; set; }

    [ObservableProperty]
    public partial bool NotifyOnComplete { get; set; }

    [ObservableProperty]
    public partial double LogLineLimit { get; set; }

    [ObservableProperty]
    public partial double KeepLogs { get; set; }

    public bool IsElevated => ShellHelper.IsElevated;

    public string Version => Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";

    public string RobocopyPath => RobocopyProcess.ExePath;

    public string RobocopyVersion => System.Diagnostics.FileVersionInfo.GetVersionInfo(RobocopyProcess.ExePath).ProductVersion ?? string.Empty;

    public string DataDirectory => _settings.Store.Paths.DataDirectory;

    public string LogDirectory => _settings.Store.Paths.LogDirectory;

    partial void OnSelectedThemeChanged(Choice? value)
    {
        if (_loading || value is null)
        {
            return;
        }

        _settings.Settings.Theme = value.Value;
        _settings.Save();
        _theme.Apply(value.Value, System.Windows.Application.Current.MainWindow);
    }

    partial void OnSelectedLanguageChanged(Choice? value)
    {
        if (_loading || value is null || _settings.Settings.Language == value.Value)
        {
            return;
        }

        _settings.Settings.Language = value.Value;
        _settings.Save();
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() => _loc.Apply(value.Value));
    }

    partial void OnIncludeSourceFolderDefaultChanged(bool value) => Save(s => s.IncludeSourceFolderDefault = value);

    partial void OnPreScanChanged(bool value) => Save(s => s.PreScan = value);

    partial void OnConfirmDangerousChanged(bool value) => Save(s => s.ConfirmDangerous = value);

    partial void OnNotifyOnCompleteChanged(bool value) => Save(s => s.NotifyOnComplete = value);

    partial void OnLogLineLimitChanged(double value) => Save(s => s.LogLineLimit = (int)Math.Clamp(value, 1000, 1_000_000));

    partial void OnKeepLogsChanged(double value) => Save(s => s.KeepLogs = (int)Math.Clamp(value, 1, 10_000));

    /// <summary>设置页内置预设下拉框：第一项为“全部内置预设”（Value 为空串），其后为各内置预设。</summary>
    public ObservableCollection<Choice> PresetChoices { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestorePresetCommand))]
    public partial Choice? SelectedPresetChoice { get; set; }

    [RelayCommand(CanExecute = nameof(CanRestorePreset))]
    private void RestorePreset()
    {
        if (SelectedPresetChoice is { } choice)
        {
            _settings.RestoreBuiltInPreset(choice.Value.Length == 0 ? null : choice.Value);
        }
    }

    private bool CanRestorePreset() =>
        SelectedPresetChoice is { } choice
        && (choice.Value.Length == 0 ? _settings.Settings.PresetOverrides.Count > 0 : _settings.Settings.PresetOverrides.ContainsKey(choice.Value));

    /// <summary>启动预设下拉框：第一项为“最后使用”（Value 为空串），其后为内置预设和用户预设。</summary>
    public ObservableCollection<Choice> StartupChoices { get; } = [];

    [ObservableProperty]
    public partial Choice? SelectedStartup { get; set; }

    partial void OnSelectedStartupChanged(Choice? value)
    {
        if (_loading || value is null)
        {
            return;
        }

        Save(s => s.StartupPresetId = value.Value.Length == 0 ? null : value.Value);
    }

    private void BuildStartupChoices()
    {
        _loading = true;
        StartupChoices.Clear();
        StartupChoices.Add(new Choice(string.Empty, Loc.T("Settings.StartupLast")));
        foreach (var p in _library.BuiltInPresets)
        {
            StartupChoices.Add(new Choice(p.Id, Loc.T(p.NameKey!)));
        }

        foreach (var p in _library.UserPresets)
        {
            StartupChoices.Add(new Choice(p.Id, p.Name));
        }

        var id = _settings.Settings.StartupPresetId ?? string.Empty;
        SelectedStartup = StartupChoices.FirstOrDefault(c => c.Value == id) ?? StartupChoices[0];
        _loading = false;
    }

    private void BuildPresetChoices()
    {
        var selected = SelectedPresetChoice?.Value ?? string.Empty;
        PresetChoices.Clear();
        PresetChoices.Add(new Choice(string.Empty, Loc.T("Settings.AllPresets")));
        foreach (var p in BuiltInPresets.Create(_settings.Settings.PresetOverrides))
        {
            var name = Loc.T(p.NameKey!);
            PresetChoices.Add(new Choice(p.Id, p.IsModified ? Loc.F("Preset.Modified", name) : name));
        }

        SelectedPresetChoice = PresetChoices.FirstOrDefault(c => c.Value == selected) ?? PresetChoices[0];
        RestorePresetCommand.NotifyCanExecuteChanged();
    }


    [RelayCommand]
    private void OpenLogDirectory()
    {
        Directory.CreateDirectory(LogDirectory);
        ShellHelper.Open(LogDirectory);
    }

    [RelayCommand]
    private void OpenDataDirectory()
    {
        Directory.CreateDirectory(DataDirectory);
        ShellHelper.Open(DataDirectory);
    }

    [RelayCommand]
    private void RestartAsAdmin()
    {
        _editor.SaveDraft();
        if (ShellHelper.RestartElevated())
        {
            System.Windows.Application.Current.Shutdown();
        }
    }

    private void BuildChoices()
    {
        _loading = true;
        Themes.Clear();
        Themes.Add(new Choice("System", Loc.T("Settings.Theme.System")));
        Themes.Add(new Choice("Light", Loc.T("Settings.Theme.Light")));
        Themes.Add(new Choice("Dark", Loc.T("Settings.Theme.Dark")));
        Languages.Clear();
        Languages.Add(new Choice(string.Empty, Loc.T("Settings.Lang.System")));
        Languages.Add(new Choice(LocalizationService.Chinese, "简体中文"));
        Languages.Add(new Choice(LocalizationService.English, "English"));
        SelectedTheme = Themes.FirstOrDefault(t => t.Value == _settings.Settings.Theme) ?? Themes[0];
        SelectedLanguage = Languages.FirstOrDefault(l => l.Value == _settings.Settings.Language) ?? Languages[0];
        _loading = false;
    }

    private void Load()
    {
        _loading = true;
        var s = _settings.Settings;
        IncludeSourceFolderDefault = s.IncludeSourceFolderDefault;
        PreScan = s.PreScan;
        ConfirmDangerous = s.ConfirmDangerous;
        NotifyOnComplete = s.NotifyOnComplete;
        LogLineLimit = s.LogLineLimit;
        KeepLogs = s.KeepLogs;
        _loading = false;
    }

    private void Save(Action<AppSettings> apply)
    {
        if (_loading)
        {
            return;
        }

        apply(_settings.Settings);
        _settings.Save();
    }
}
