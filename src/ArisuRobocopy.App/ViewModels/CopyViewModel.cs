using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.Core.Command;
using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Options;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace ArisuRobocopy.App.ViewModels;

public sealed record IssueViewModel(InfoBarSeverity Severity, string Message);

/// <summary>预设下拉框的一项。<see cref="Preset"/> 为 null 时表示“临时预设*”（不保存）。</summary>
public sealed record PresetChoice(Preset? Preset, string Name)
{
    public bool IsTemporary => Preset is null;
}

/// <summary>复制页：编辑源、目标、常用选项，预览命令并启动。</summary>
public sealed partial class CopyViewModel : ObservableObject
{
    private static readonly char[] ListSeparators = [';', '\n', '\r'];

    private readonly EditorService _editor;
    private readonly RunService _run;
    private readonly JobLibrary _library;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly INavigator _navigator;
    private readonly DispatcherTimer _planTimer;
    private int _planVersion;
    private bool _syncing;

    public CopyViewModel(EditorService editor, RunService run, JobLibrary library, SettingsService settings, DialogService dialogs, INavigator navigator, LocalizationService loc)
    {
        _editor = editor;
        _run = run;
        _library = library;
        _settings = settings;
        _dialogs = dialogs;
        _navigator = navigator;

        Sources.CollectionChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            _editor.Job.Sources = [.. Sources];
            OnSourcesChanged();
            _editor.NotifyChanged();
        };

        _planTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, async (_, _) => await RefreshPlanAsync(), Dispatcher.CurrentDispatcher);
        editor.Changed += (_, _) =>
        {
            SyncFromOptions();
            UpdateTemporaryPreset();
            _planTimer.Stop();
            _planTimer.Start();
        };
        editor.Replaced += (_, _) => LoadFromEditor();
        loc.LanguageChanged += (_, _) =>
        {
            RebuildPresets();
            _ = RefreshPlanAsync();
        };
        library.UserPresets.CollectionChanged += (_, _) => RebuildPresets();
        settings.PresetsChanged += (_, _) => RebuildPresets();

        RebuildPresets();
        LoadFromEditor();
    }

    public CopyJob Job => _editor.Job;

    public ObservableCollection<string> Sources { get; } = [];

    public ObservableCollection<IssueViewModel> Issues { get; } = [];

    public ObservableCollection<PresetChoice> Presets { get; } = [];

    // ── 基本 ─────────────────────────────────────────

    [ObservableProperty]
    public partial string JobName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Destination { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IncludeSourceFolder { get; set; }

    [ObservableProperty]
    public partial string TargetFolderName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FileFiltersText { get; set; } = string.Empty;

    public bool HasSources => Sources.Count > 0;

    public bool IsSingleSource => Sources.Count == 1;

    /// <summary>单个文件夹源时才可自定义子文件夹名。</summary>
    public bool CanRenameTarget => IncludeSourceFolder && Sources.Count == 1 && !File.Exists(Sources[0]);

    public string DefaultFolderName => Sources.Count == 1 ? PathUtil.GetDefaultFolderName(Sources[0], FileSystemProbe.Instance.GetVolumeLabel) : string.Empty;

    // ── 常用选项 ─────────────────────────────────────

    /// <summary>0 = 不含子目录，1 = /S，2 = /E。</summary>
    [ObservableProperty]
    public partial int SubdirMode { get; set; }

    /// <summary>0 = 复制，1 = /MIR，2 = /MOV，3 = /MOVE。</summary>
    [ObservableProperty]
    public partial int CopyMode { get; set; }

    [ObservableProperty]
    public partial bool UseMultithread { get; set; }

    [ObservableProperty]
    public partial double Threads { get; set; } = 8;

    [ObservableProperty]
    public partial double? Retries { get; set; }

    [ObservableProperty]
    public partial double? WaitSeconds { get; set; }

    [ObservableProperty]
    public partial bool SkipOlder { get; set; }

    [ObservableProperty]
    public partial bool Restartable { get; set; }

    [ObservableProperty]
    public partial bool UnbufferedIo { get; set; }

    [ObservableProperty]
    public partial string ExcludeFilesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExcludeDirsText { get; set; } = string.Empty;

    public bool IsSubdirEditable => CopyMode != 1;

    public bool IsDangerousMode => CopyMode != 0;

    // ── 预览 ─────────────────────────────────────────

    [ObservableProperty]
    public partial string CommandPreview { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string TargetPreview { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasErrors { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveToPresetCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestorePresetCommand))]
    public partial PresetChoice? SelectedPreset { get; set; }

    public bool IsRunning => _run.IsRunning;

    partial void OnJobNameChanged(string value) => Write(() => Job.Name = value);

    partial void OnDestinationChanged(string value) => Write(() => Job.Destination = value);

    partial void OnIncludeSourceFolderChanged(bool value)
    {
        Write(() => Job.IncludeSourceFolder = value);
        OnPropertyChanged(nameof(CanRenameTarget));
    }

    partial void OnTargetFolderNameChanged(string value) => Write(() => Job.TargetFolderName = string.IsNullOrWhiteSpace(value) ? null : value.Trim());

    partial void OnFileFiltersTextChanged(string value) => Write(() => Job.FileFilters = [.. SplitList(value)]);

    partial void OnSubdirModeChanged(int value) => WriteOptions(o =>
    {
        switch (value)
        {
            case 1:
                o.Set("S");
                break;
            case 2:
                o.Set("E");
                break;
            default:
                o.Unset("S");
                o.Unset("E");
                break;
        }
    });

    partial void OnCopyModeChanged(int value)
    {
        WriteOptions(o =>
        {
            o.Unset("MIR");
            o.Unset("MOV");
            o.Unset("MOVE");
            switch (value)
            {
                case 1:
                    o.Unset("S");
                    o.Set("MIR");
                    break;
                case 2:
                    o.Set("MOV");
                    break;
                case 3:
                    o.Set("MOVE");
                    break;
            }
        });
        OnPropertyChanged(nameof(IsSubdirEditable));
        OnPropertyChanged(nameof(IsDangerousMode));
    }

    partial void OnUseMultithreadChanged(bool value) => WriteOptions(o =>
    {
        if (value)
        {
            o.Set("MT", ((int)Threads).ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            o.Unset("MT");
        }
    });

    partial void OnThreadsChanged(double value)
    {
        if (UseMultithread)
        {
            WriteOptions(o => o.Set("MT", ((int)Math.Clamp(value, 1, 128)).ToString(CultureInfo.InvariantCulture)));
        }
    }

    partial void OnRetriesChanged(double? value) => WriteOptions(o => SetNumber(o, "R", value));

    partial void OnWaitSecondsChanged(double? value) => WriteOptions(o => SetNumber(o, "W", value));

    partial void OnSkipOlderChanged(bool value) => WriteOptions(o => Toggle(o, "XO", value));

    partial void OnRestartableChanged(bool value) => WriteOptions(o => Toggle(o, "Z", value));

    partial void OnUnbufferedIoChanged(bool value) => WriteOptions(o => Toggle(o, "J", value));

    partial void OnExcludeFilesTextChanged(string value) => WriteOptions(o => o.SetList("XF", SplitList(value)));

    partial void OnExcludeDirsTextChanged(string value) => WriteOptions(o => o.SetList("XD", SplitList(value)));

    partial void OnSelectedPresetChanged(PresetChoice? value)
    {
        if (_syncing || value is null || value.Preset is null)
        {
            return;
        }

        _settings.Settings.SelectedPresetId = value.Preset.Id;
        _settings.Save();

        _syncing = true;
        try
        {
            RemoveTemporaryPreset();
            SelectedPreset = value;
        }
        finally
        {
            _syncing = false;
        }

        Job.Options.ReplaceWith(value.Preset.Options);
    }

    // ── 命令 ─────────────────────────────────────────

    [RelayCommand]
    private void AddFolders() => AddSources(DialogService.PickFolders(multiple: true));

    [RelayCommand]
    private void AddFiles() => AddSources(DialogService.PickFiles());

    [RelayCommand]
    private void RemoveSource(string source) => Sources.Remove(source);

    [RelayCommand]
    private void ClearSources() => Sources.Clear();

    [RelayCommand]
    private void BrowseDestination()
    {
        var picked = DialogService.PickFolders(multiple: false);
        if (picked.Length == 1)
        {
            Destination = picked[0];
        }
    }

    public void AddSources(IEnumerable<string> paths)
    {
        foreach (var p in paths.Select(PathUtil.Normalize).Where(p => p.Length > 0))
        {
            if (!Sources.Contains(p, StringComparer.OrdinalIgnoreCase))
            {
                Sources.Add(p);
            }
        }
    }

    [RelayCommand]
    private void NewJob()
    {
        _editor.Reset();

        // 新任务用的是“复制”预设的参数，下拉框随之选中“复制”（不重新应用）
        _syncing = true;
        RemoveTemporaryPreset();
        SelectedPreset = Presets.FirstOrDefault(c => c.Preset?.Id == BuiltInPresets.Copy);
        _syncing = false;
        _settings.Settings.SelectedPresetId = SelectedPreset?.Preset?.Id;
        _settings.Save();
        UpdateTemporaryPreset();
        _dialogs.Toast(Loc.T("Copy.NewJob"), Loc.T("Copy.NewJobDone"));
    }

    [RelayCommand]
    private void CopyCommand()
    {
        if (CommandPreview.Length == 0)
        {
            return;
        }

        try
        {
            Clipboard.SetText(CommandPreview);
            _dialogs.Toast(Loc.T("Common.Copied"), Loc.T("Copy.CommandCopied"), ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // 剪贴板被占用。
        }
    }

    [RelayCommand]
    private void Export(string format)
    {
        var plan = JobPlanner.Plan(Job);
        if (plan.Invocations.Count == 0)
        {
            _dialogs.Toast(Loc.T("Common.Error"), Loc.T("Copy.NothingToExport"), ControlAppearance.Caution, SymbolRegular.Warning24);
            return;
        }

        var baseName = string.IsNullOrWhiteSpace(JobName) ? "robocopy" : PathUtil.SanitizeFolderName(JobName);
        switch (format)
        {
            case "rcj":
                {
                    var path = DialogService.PickSave(Loc.T("Filter.Rcj"), baseName + ".rcj");
                    if (path is null)
                    {
                        return;
                    }

                    for (var i = 0; i < plan.Invocations.Count; i++)
                    {
                        var file = plan.Invocations.Count == 1 ? path : Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)}-{i + 1}.rcj");
                        if (!RcjSerializer.TryWrite(file, plan.Invocations[i]))
                        {
                            _dialogs.Toast(Loc.T("Common.Error"), Loc.T("Copy.RcjEncodingError"), ControlAppearance.Danger, SymbolRegular.ErrorCircle24);
                            return;
                        }
                    }

                    break;
                }

            default:
                {
                    var filter = format == "ps1" ? Loc.T("Filter.Ps1") : Loc.T("Filter.Bat");
                    var path = DialogService.PickSave(filter, baseName + "." + format);
                    if (path is null)
                    {
                        return;
                    }

                    ScriptExporter.Write(path, plan.Invocations);
                    break;
                }
        }

        _dialogs.Toast(Loc.T("Copy.Exported"), Loc.T("Copy.ExportedDetail"), ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
    }

    [RelayCommand]
    private async Task ImportCommandAsync()
    {
        var text = await _dialogs.PromptAsync(Loc.T("Copy.ImportCommand"), "robocopy D:\\Source E:\\Backup /E /MT:8", multiline: true);
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var result = CommandParser.Parse(text.ReplaceLineEndings(" "));
        ApplyImport(result);
    }

    [RelayCommand]
    private void ImportRcj()
    {
        var files = DialogService.PickFiles(Loc.T("Filter.Rcj"), multiple: false);
        if (files.Length == 1)
        {
            ApplyImport(RcjSerializer.Read(files[0]));
        }
    }

    private void ApplyImport(ParseResult result)
    {
        _editor.Load(result.Job, keepIdentity: false);
        var unknown = result.Issues.FirstOrDefault(i => i.Code == "Import.UnknownTokens");
        _dialogs.Toast(
            Loc.T("Copy.Imported"),
            unknown is null ? Loc.T("Copy.ImportedDetail") : Loc.F("Import.UnknownTokens", unknown.Args),
            unknown is null ? ControlAppearance.Success : ControlAppearance.Caution,
            SymbolRegular.ArrowImport24);
    }

    [RelayCommand]
    private async Task SaveJobAsync()
    {
        var name = await _dialogs.PromptAsync(Loc.T("Copy.SaveJob"), Loc.T("Copy.JobNamePlaceholder"), string.IsNullOrWhiteSpace(JobName) ? DefaultJobName() : JobName);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        JobName = name.Trim();
        _library.SaveJob(Job);
        _dialogs.Toast(Loc.T("Copy.Saved"), Loc.F("Copy.SavedDetail", JobName), ControlAppearance.Success, SymbolRegular.Save24);
    }

    /// <summary>用当前参数覆盖所选预设（内置预设可还原）。</summary>
    [RelayCommand(CanExecute = nameof(CanSaveToPreset))]
    private void SaveToPreset()
    {
        if (SelectedPreset is not { Preset: { } preset })
        {
            return;
        }

        var name = preset.BuiltIn ? Loc.T(preset.NameKey!) : preset.Name;
        if (preset.BuiltIn)
        {
            _settings.SaveBuiltInPreset(preset.Id, Job.Options);
        }
        else
        {
            _library.UpdatePreset(preset, Job.Options);
        }

        _dialogs.Toast(Loc.T("Copy.Saved"), Loc.F("Copy.SaveToPresetDone", name), ControlAppearance.Success, SymbolRegular.Save24);
    }

    private bool CanSaveToPreset() => SelectedPreset is { Preset: not null };

    /// <summary>把所选内置预设还原为内置定义，并应用到当前任务。</summary>
    [RelayCommand(CanExecute = nameof(CanRestorePreset))]
    private void RestorePreset()
    {
        if (SelectedPreset is not { Preset: { BuiltIn: true } preset })
        {
            return;
        }

        _settings.RestoreBuiltInPreset(preset.Id);
        Job.Options.ReplaceWith(BuiltInPresets.Original(preset.Id));
        _dialogs.Toast(Loc.T("Copy.PresetRestored"), Loc.F("Copy.PresetRestoredDetail", Loc.T(preset.NameKey!)), ControlAppearance.Success, SymbolRegular.ArrowReset24);
    }

    private bool CanRestorePreset() => SelectedPreset is { Preset: { BuiltIn: true, IsModified: true } };

    [RelayCommand]
    private async Task SavePresetAsync()
    {
        var name = await _dialogs.PromptAsync(Loc.T("Copy.SavePreset"), Loc.T("Copy.PresetNamePlaceholder"));
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var preset = new Preset { Name = name.Trim(), Options = Job.Options.Clone() };
        _settings.Settings.SelectedPresetId = preset.Id;
        _settings.Save();
        _library.SavePreset(preset);
        _syncing = true;
        RemoveTemporaryPreset();
        SelectedPreset = Presets.FirstOrDefault(c => c.Preset?.Id == preset.Id);
        _syncing = false;
        UpdateTemporaryPreset();
        _dialogs.Toast(Loc.T("Copy.Saved"), Loc.F("Copy.SavedDetail", preset.Name), ControlAppearance.Success, SymbolRegular.Save24);
    }

    [RelayCommand]
    private Task StartAsync() => LaunchAsync(simulate: false, queueOnly: false);

    [RelayCommand]
    private Task SimulateAsync() => LaunchAsync(simulate: true, queueOnly: false);

    [RelayCommand]
    private Task EnqueueAsync() => LaunchAsync(simulate: false, queueOnly: true);

    private async Task LaunchAsync(bool simulate, bool queueOnly)
    {
        var plan = await Task.Run(() => JobPlanner.Plan(Job));
        if (plan.HasErrors)
        {
            ApplyPlan(plan);
            _dialogs.Toast(Loc.T("Common.Error"), Loc.T("Copy.FixErrors"), ControlAppearance.Danger, SymbolRegular.ErrorCircle24);
            return;
        }

        if (!simulate && !await ConfirmRisksAsync(plan))
        {
            return;
        }

        var job = Job.Clone();
        if (string.IsNullOrWhiteSpace(job.Name))
        {
            job.Name = DefaultJobName();
        }

        if (queueOnly)
        {
            _run.Enqueue(job, simulate);
            _dialogs.Toast(Loc.T("Copy.Queued"), Loc.F("Copy.QueuedDetail", job.Name), ControlAppearance.Info, SymbolRegular.TaskListLtr24);
            return;
        }

        _navigator.Navigate(typeof(Views.Pages.RunPage));
        await _run.RunNowAsync(job, simulate);
    }

    /// <summary>危险参数与管理员权限确认。返回 false 表示取消。</summary>
    private async Task<bool> ConfirmRisksAsync(JobPlan plan)
    {
        var options = Job.Options;
        var needsAdmin = plan.Issues.Any(i => i.Code == "Warn.RequiresAdmin") && !ShellHelper.IsElevated;
        if (needsAdmin)
        {
            var r = await _dialogs.ConfirmAsync(Loc.T("Confirm.AdminTitle"), Loc.T("Confirm.AdminBody"), Loc.T("Confirm.ContinueAnyway"), Loc.T("Confirm.RestartAdmin"));
            if (r == ConfirmResult.Cancel)
            {
                return false;
            }

            if (r == ConfirmResult.Secondary)
            {
                _editor.SaveDraft();
                if (ShellHelper.RestartElevated())
                {
                    Application.Current.Shutdown();
                }

                return false;
            }
        }

        if (!_settings.Settings.ConfirmDangerous || !plan.HasDangerous)
        {
            return true;
        }

        var switches = string.Join(" ", OptionCatalog.All.Where(d => d.Dangerous && OptionRules.IsEffective(options, d.Key) && options.IsSet(d.Key)).Select(d => d.Switch));
        var lines = new List<string> { Loc.F("Confirm.DangerBody", switches) };
        if (OptionRules.IsEffective(options, "PURGE"))
        {
            lines.Add(string.Empty);
            lines.Add(Loc.T("Confirm.PurgeTargets"));
            lines.AddRange(plan.Invocations.Select(i => "  • " + i.Destination));
        }

        if (options.IsSet("MOV") || options.IsSet("MOVE"))
        {
            lines.Add(string.Empty);
            lines.Add(Loc.T("Confirm.MoveSources"));
            lines.AddRange(plan.Invocations.Select(i => "  • " + i.Source));
        }

        var result = await _dialogs.ConfirmAsync(Loc.T("Confirm.DangerTitle"), string.Join(Environment.NewLine, lines), Loc.T("Confirm.Continue"), Loc.T("Confirm.SimulateFirst"), danger: true);
        if (result == ConfirmResult.Secondary)
        {
            _navigator.Navigate(typeof(Views.Pages.RunPage));
            await _run.RunNowAsync(Job.Clone(), simulate: true);
            return false;
        }

        return result == ConfirmResult.Primary;
    }

    // ── 同步 ─────────────────────────────────────────

    private void LoadFromEditor()
    {
        _syncing = true;
        try
        {
            Sources.Clear();
            foreach (var s in Job.Sources)
            {
                Sources.Add(s);
            }

            JobName = Job.Name;
            Destination = Job.Destination;
            IncludeSourceFolder = Job.IncludeSourceFolder;
            TargetFolderName = Job.TargetFolderName ?? string.Empty;
            FileFiltersText = string.Join("; ", Job.FileFilters);
        }
        finally
        {
            _syncing = false;
        }

        OnSourcesChanged();
        SyncFromOptions();
        UpdateTemporaryPreset();
        _ = RefreshPlanAsync();
    }

    /// <summary>参数被高级页或预设修改后，刷新常用选项的显示。</summary>
    private void SyncFromOptions()
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        try
        {
            var o = Job.Options;
            CopyMode = o.IsSet("MIR") ? 1 : o.IsSet("MOVE") ? 3 : o.IsSet("MOV") ? 2 : 0;
            SubdirMode = OptionRules.IsEffective(o, "E") ? 2 : o.IsSet("S") ? 1 : 0;
            UseMultithread = o.IsSet("MT");
            if (o.Get("MT") is { Length: > 0 } mt && double.TryParse(mt, CultureInfo.InvariantCulture, out var t))
            {
                Threads = t;
            }

            Retries = ParseNumber(o.Get("R"));
            WaitSeconds = ParseNumber(o.Get("W"));
            SkipOlder = o.IsSet("XO");
            Restartable = o.IsSet("Z");
            UnbufferedIo = o.IsSet("J");
            SyncListText(o.GetList("XF"), ExcludeFilesText, v => ExcludeFilesText = v);
            SyncListText(o.GetList("XD"), ExcludeDirsText, v => ExcludeDirsText = v);
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(IsSubdirEditable));
        OnPropertyChanged(nameof(IsDangerousMode));
    }

    private static void SyncListText(IReadOnlyList<string> list, string current, Action<string> set)
    {
        if (!SplitList(current).SequenceEqual(list, StringComparer.OrdinalIgnoreCase))
        {
            set(string.Join("; ", list));
        }
    }

    private void OnSourcesChanged()
    {
        OnPropertyChanged(nameof(HasSources));
        OnPropertyChanged(nameof(IsSingleSource));
        OnPropertyChanged(nameof(CanRenameTarget));
        OnPropertyChanged(nameof(DefaultFolderName));
    }

    private async Task RefreshPlanAsync()
    {
        _planTimer.Stop();
        var version = ++_planVersion;
        var snapshot = Job.Clone();
        var plan = await Task.Run(() => JobPlanner.Plan(snapshot));
        if (version != _planVersion)
        {
            return;
        }

        ApplyPlan(plan);
    }

    private void ApplyPlan(JobPlan plan)
    {
        CommandPreview = plan.Invocations.Count > 0
            ? string.Join(Environment.NewLine, plan.Invocations.Select(i => i.CommandLine))
            : Loc.T("Copy.PreviewEmpty");
        TargetPreview = string.Join(Environment.NewLine, plan.Invocations.Select(i => i.IsSingleFile ? Path.Combine(i.Destination, i.FileFilters[0]) : i.Destination));

        Issues.Clear();
        foreach (var issue in plan.Issues.OrderByDescending(i => i.Severity))
        {
            if (Sources.Count == 0 && issue.Code is "Val.NoSource" or "Val.NoDestination")
            {
                continue;
            }

            Issues.Add(new IssueViewModel(
                issue.Severity switch
                {
                    IssueSeverity.Error => InfoBarSeverity.Error,
                    IssueSeverity.Warning => InfoBarSeverity.Warning,
                    _ => InfoBarSeverity.Informational,
                },
                Loc.F(issue.Code, issue.Args)));
        }

        HasErrors = plan.HasErrors;
    }

    /// <summary>重新生成预设列表，保留原来的选中项（不重新应用参数）。</summary>
    private void RebuildPresets()
    {
        var selectedId = SelectedPreset?.Preset?.Id ?? _settings.Settings.SelectedPresetId;
        _syncing = true;
        try
        {
            Presets.Clear();
            foreach (var p in _library.BuiltInPresets)
            {
                Presets.Add(new PresetChoice(p, p.IsModified ? Loc.F("Preset.Modified", Loc.T(p.NameKey!)) : Loc.T(p.NameKey!)));
            }

            foreach (var p in _library.UserPresets)
            {
                Presets.Add(new PresetChoice(p, p.Name));
            }

            SelectedPreset = selectedId is null ? null : Presets.FirstOrDefault(c => c.Preset?.Id == selectedId);
        }
        finally
        {
            _syncing = false;
        }

        UpdateTemporaryPreset();
    }

    /// <summary>当前参数与所选预设不同时，在列表顶部插入并选中“临时预设*”；一致时移除它并恢复选中原预设。</summary>
    private void UpdateTemporaryPreset()
    {
        var baseline = SelectedPreset?.Preset is not null
            ? SelectedPreset
            : _settings.Settings.SelectedPresetId is { } id
                ? Presets.FirstOrDefault(c => c.Preset?.Id == id)
                : null;

        var isSame = baseline?.Preset is not null && BuiltInPresets.SameAs(Job.Options, baseline.Preset.Options);

        _syncing = true;
        try
        {
            if (isSame)
            {
                RemoveTemporaryPreset();
                if (!ReferenceEquals(SelectedPreset, baseline))
                {
                    SelectedPreset = baseline;
                }
            }
            else
            {
                var temp = Presets.FirstOrDefault(c => c.IsTemporary);
                if (temp is null)
                {
                    temp = new PresetChoice(null, Loc.T("Preset.Temporary"));
                    Presets.Insert(0, temp);
                }

                if (!ReferenceEquals(SelectedPreset, temp))
                {
                    SelectedPreset = temp;
                }
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void RemoveTemporaryPreset()
    {
        for (var i = Presets.Count - 1; i >= 0; i--)
        {
            if (Presets[i].IsTemporary)
            {
                Presets.RemoveAt(i);
            }
        }
    }

    private string DefaultJobName() =>
        Sources.Count > 0
            ? string.Join(", ", Sources.Take(2).Select(s => PathUtil.GetDefaultFolderName(s))) + (Sources.Count > 2 ? "…" : string.Empty)
            : Loc.T("Copy.Untitled");

    private void Write(Action action)
    {
        if (_syncing)
        {
            return;
        }

        action();
        _editor.NotifyChanged();
    }

    private void WriteOptions(Action<RobocopyOptions> action)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        try
        {
            action(Job.Options);
        }
        finally
        {
            _syncing = false;
        }

        SyncFromOptions();
    }

    private static void Toggle(RobocopyOptions o, string key, bool on)
    {
        if (on)
        {
            o.Set(key);
        }
        else
        {
            o.Unset(key);
        }
    }

    private static void SetNumber(RobocopyOptions o, string key, double? value)
    {
        if (value is null or < 0)
        {
            o.Unset(key);
        }
        else
        {
            o.Set(key, ((long)value.Value).ToString(CultureInfo.InvariantCulture));
        }
    }

    private static double? ParseNumber(string? value) =>
        value is not null && double.TryParse(value, CultureInfo.InvariantCulture, out var d) ? d : null;

    private static IEnumerable<string> SplitList(string text) =>
        text.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
