using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Shell;
using System.Windows.Threading;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.Core.Execution;
using ArisuRobocopy.Core.Parsing;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArisuRobocopy.App.ViewModels;

/// <summary>批量增删、只发一次 Reset 通知的集合，供大日志列表使用。</summary>
public sealed class RangeObservableCollection<T> : ObservableCollection<T>
{
    public void AddRangeAndTrim(IReadOnlyList<T> items, int maxCount)
    {
        if (items.Count == 0)
        {
            return;
        }

        var list = (List<T>)Items;
        list.AddRange(items);
        if (list.Count > maxCount)
        {
            list.RemoveRange(0, list.Count - maxCount);
        }

        OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    public void ReplaceAll(IEnumerable<T> items)
    {
        var list = (List<T>)Items;
        list.Clear();
        list.AddRange(items);
        OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

public sealed record LogEntry(LogKind Kind, FileClass Class, string Text);

public sealed record SummaryRowView(string Label, string Total, string Copied, string Skipped, string Mismatch, string Failed, string Extras);

/// <summary>运行页：定时（100ms）从 <see cref="RunMonitor"/> 取状态和日志，批量更新界面。</summary>
public sealed partial class RunViewModel : ObservableObject
{
    private const int MaxDrainPerTick = 3000;

    private readonly RunService _run;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _timer;
    private readonly List<LogLine> _drain = new(MaxDrainPerTick);
    private readonly List<LogEntry> _all = [];
    private readonly List<RobocopyError> _errorDrain = [];
    private readonly Queue<(DateTime Time, long Bytes)> _samples = new();
    private DateTime _started;
    private TimeSpan _pausedTotal;
    private DateTime? _pausedAt;
    private JobRunner? _runner;
    private long _omitted;

    public RunViewModel(RunService run, SettingsService settings, LocalizationService loc)
    {
        _run = run;
        _settings = settings;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Tick(), Dispatcher.CurrentDispatcher);
        run.RunStarted += (_, item) => OnStarted(item);
        run.RunFinished += (_, item) => OnFinished(item);
        loc.LanguageChanged += (_, _) => Tick();
    }

    public RunService Run => _run;

    public RangeObservableCollection<LogEntry> Log { get; } = [];

    public ObservableCollection<RobocopyError> Errors { get; } = [];

    public ObservableCollection<SummaryRowView> Summary { get; } = [];

    public static IReadOnlyList<int> LogFilters { get; } = [0, 1, 2];

    /// <summary>日志追加后触发，供视图滚动到底部。</summary>
    public event EventHandler? LogAppended;

    [ObservableProperty]
    public partial bool HasRun { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial RunPhase Phase { get; private set; }

    [ObservableProperty]
    public partial string PhaseText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSimulation { get; private set; }

    [ObservableProperty]
    public partial double Percent { get; private set; }

    [ObservableProperty]
    public partial bool IsIndeterminate { get; private set; }

    [ObservableProperty]
    public partial string PercentText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string BytesText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FilesText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string SpeedText { get; private set; } = "—";

    [ObservableProperty]
    public partial string EtaText { get; private set; } = "—";

    [ObservableProperty]
    public partial string ElapsedText { get; private set; } = "00:00";

    [ObservableProperty]
    public partial string CurrentFile { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial double CurrentFilePercent { get; private set; }

    [ObservableProperty]
    public partial string RouteText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string InvocationText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial long DirsCount { get; private set; }

    [ObservableProperty]
    public partial long FilesDone { get; private set; }

    [ObservableProperty]
    public partial long ExtrasCount { get; private set; }

    [ObservableProperty]
    public partial long ErrorCount { get; private set; }

    [ObservableProperty]
    public partial string ResultText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsFinished { get; private set; }

    [ObservableProperty]
    public partial bool Succeeded { get; private set; }

    [ObservableProperty]
    public partial bool AutoScroll { get; set; } = true;

    [ObservableProperty]
    public partial int LogFilter { get; set; }

    [ObservableProperty]
    public partial int PendingLines { get; private set; }

    [ObservableProperty]
    public partial TaskbarItemProgressState TaskbarState { get; private set; }

    [ObservableProperty]
    public partial double TaskbarValue { get; private set; }

    public bool IsActive => Phase is RunPhase.Scanning or RunPhase.Running or RunPhase.Paused;

    public bool IsPaused => Phase == RunPhase.Paused;

    public bool CanPause => Phase is RunPhase.Scanning or RunPhase.Running;

    public string? LastLogPath { get; private set; }

    public string? LastDestination { get; private set; }

    partial void OnPhaseChanged(RunPhase value)
    {
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(CanPause));
    }

    partial void OnAutoScrollChanged(bool value)
    {
        if (value)
        {
            RebuildVisibleLog();
        }
    }

    partial void OnLogFilterChanged(int value) => RebuildVisibleLog();

    [RelayCommand]
    private void Pause()
    {
        if (_runner?.Pause() == true)
        {
            _pausedAt = DateTime.Now;
            Tick();
        }
    }

    [RelayCommand]
    private void Resume()
    {
        if (_runner?.Resume() == true)
        {
            if (_pausedAt is { } at)
            {
                _pausedTotal += DateTime.Now - at;
            }

            _pausedAt = null;
            _samples.Clear();
            Tick();
        }
    }

    [RelayCommand]
    private void Cancel() => _run.CancelCurrent();

    [RelayCommand]
    private void OpenLog()
    {
        if (LastLogPath is { } log && File.Exists(log))
        {
            ShellHelper.Open(log);
        }
    }

    [RelayCommand]
    private void OpenDestination()
    {
        if (LastDestination is not null)
        {
            ShellHelper.OpenFolder(LastDestination);
        }
    }

    [RelayCommand]
    private void CopyLog()
    {
        try
        {
            System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, Log.Select(l => l.Text)));
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
        }
    }

    private void OnStarted(QueueItem item)
    {
        _runner = _run.Runner;
        _all.Clear();
        Log.ReplaceAll([]);
        Errors.Clear();
        Summary.Clear();
        _samples.Clear();
        _pausedTotal = TimeSpan.Zero;
        _pausedAt = null;
        _omitted = 0;
        _started = DateTime.Now;
        PendingLines = 0;
        HasRun = true;
        IsFinished = false;
        Succeeded = false;
        ResultText = string.Empty;
        Title = item.Name;
        IsSimulation = item.Simulate;
        LastLogPath = null;
        LastDestination = item.Job.Sources.Count == 1 ? Core.Command.JobPlanner.ResolveDestination(item.Job, item.Job.Sources[0], Core.Command.FileSystemProbe.Instance) : item.Job.Destination;
        _timer.Start();
        Tick();
    }

    private void OnFinished(QueueItem item)
    {
        Tick();
        _timer.Stop();
        IsFinished = true;
        var result = item.Result;
        Succeeded = item.Status == QueueStatus.Succeeded;
        LastLogPath = result?.Invocations.LastOrDefault()?.LogPath;
        ResultText = item.Status switch
        {
            QueueStatus.Succeeded => Loc.F(IsSimulation ? "Run.DoneSimulated" : "Run.Done", item.ResultText),
            QueueStatus.Cancelled => Loc.T("Run.Cancelled"),
            _ => Loc.F("Run.Failed", item.ResultText, result?.ExitCode ?? -1),
        };

        if (result is not null && result.Invocations.Any(i => i.Summary is not null))
        {
            Summary.Clear();
            Summary.Add(Row(Loc.T("Run.Sum.Dirs"), result.TotalDirs, false));
            Summary.Add(Row(Loc.T("Run.Sum.Files"), result.TotalFiles, false));
            Summary.Add(Row(Loc.T("Run.Sum.Bytes"), result.TotalBytes, true));
        }

        OnPropertyChanged(nameof(LastLogPath));
        TaskbarState = Succeeded ? TaskbarItemProgressState.None : TaskbarItemProgressState.Error;
        TaskbarValue = 1;
    }

    private static SummaryRowView Row(string label, SummaryRow r, bool bytes)
    {
        string F(long v) => bytes ? Loc.Bytes(v) : v.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
        return new SummaryRowView(label, F(r.Total), F(r.Copied), F(r.Skipped), F(r.Mismatch), F(r.Failed), F(r.Extras));
    }

    private void Tick()
    {
        var runner = _runner;
        if (runner is null)
        {
            return;
        }

        var snap = runner.Monitor.Snapshot();
        Phase = snap.Phase;
        PhaseText = Loc.T("Phase." + snap.Phase);

        var now = DateTime.Now;
        var paused = _pausedTotal + (_pausedAt is { } at ? now - at : TimeSpan.Zero);
        var elapsed = now - _started - paused;
        ElapsedText = Loc.Duration(elapsed);

        // 速度：最近 3 秒的滑动窗口。
        if (snap.Phase == RunPhase.Running)
        {
            _samples.Enqueue((now, snap.BytesDone));
            while (_samples.Count > 2 && (now - _samples.Peek().Time).TotalSeconds > 3)
            {
                _samples.Dequeue();
            }
        }

        double speed = 0;
        if (_samples.Count >= 2)
        {
            var first = _samples.Peek();
            var dt = (now - first.Time).TotalSeconds;
            if (dt > 0.2)
            {
                speed = Math.Max(0, (snap.BytesDone - first.Bytes) / dt);
            }
        }

        SpeedText = snap.Phase == RunPhase.Running && speed > 0 ? Loc.Bytes((long)speed) + "/s" : "—";

        var overall = snap.OverallPercent;
        IsIndeterminate = overall is null && snap.Phase is RunPhase.Running or RunPhase.Scanning;
        Percent = overall ?? 0;
        PercentText = snap.Phase == RunPhase.Scanning ? Loc.T("Run.Scanning") : overall is { } p ? $"{p:0.0}%" : string.Empty;

        BytesText = snap.TotalBytes >= 0
            ? Loc.F("Run.BytesOf", Loc.Bytes(snap.BytesDone), Loc.Bytes(snap.TotalBytes))
            : Loc.Bytes(snap.BytesDone);
        FilesText = snap.TotalFiles >= 0
            ? Loc.F("Run.FilesOf", snap.FilesDone.ToString("N0"), snap.TotalFiles.ToString("N0"))
            : Loc.F("Run.Files", snap.FilesDone.ToString("N0"));

        EtaText = snap.TotalBytes > 0 && speed > 0 && snap.Phase == RunPhase.Running
            ? Loc.Duration(TimeSpan.FromSeconds(Math.Max(0, snap.TotalBytes - snap.BytesDone) / speed))
            : "—";

        CurrentFile = snap.CurrentFile ?? string.Empty;
        CurrentFilePercent = snap.CurrentFilePercent;
        RouteText = snap.CurrentSource is null ? string.Empty : $"{snap.CurrentSource}  →  {snap.CurrentDestination}";
        InvocationText = snap.InvocationCount > 1 ? Loc.F("Run.Invocation", snap.InvocationIndex + 1, snap.InvocationCount) : string.Empty;
        DirsCount = snap.DirsSeen;
        FilesDone = snap.FilesDone;
        ExtrasCount = snap.Extras;
        ErrorCount = snap.Errors;

        if (_run.Current is { } item && overall is { } pct)
        {
            item.Progress = pct;
        }

        TaskbarState = snap.Phase switch
        {
            RunPhase.Paused => TaskbarItemProgressState.Paused,
            RunPhase.Scanning => TaskbarItemProgressState.Indeterminate,
            RunPhase.Running => overall is null ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.Normal,
            _ => TaskbarState,
        };
        TaskbarValue = (overall ?? 0) / 100d;

        DrainLog(runner);

        _errorDrain.Clear();
        runner.Monitor.DrainErrors(_errorDrain);
        foreach (var e in _errorDrain)
        {
            Errors.Add(e);
        }
    }

    private void DrainLog(JobRunner runner)
    {
        _drain.Clear();
        var n = runner.Monitor.DrainLines(_drain, int.MaxValue);
        if (n == 0)
        {
            return;
        }

        // 输出过快时只保留最新的一批，完整内容见日志文件。
        var start = 0;
        if (n > MaxDrainPerTick)
        {
            start = n - MaxDrainPerTick;
            _omitted += start;
            _all.Add(new LogEntry(LogKind.Info, FileClass.Unknown, Loc.F("Run.Omitted", start)));
        }

        var limit = Math.Max(1000, _settings.Settings.LogLineLimit);
        var added = new List<LogEntry>(n - start);
        for (var i = start; i < n; i++)
        {
            var l = _drain[i];
            var entry = new LogEntry(l.Kind, l.Class, l.Text);
            _all.Add(entry);
            if (PassesFilter(entry))
            {
                added.Add(entry);
            }
        }

        if (_all.Count > limit)
        {
            _all.RemoveRange(0, _all.Count - limit);
        }

        if (AutoScroll)
        {
            Log.AddRangeAndTrim(added, limit);
            LogAppended?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            PendingLines += added.Count;
        }
    }

    private void RebuildVisibleLog()
    {
        PendingLines = 0;
        Log.ReplaceAll(_all.Where(PassesFilter));
        LogAppended?.Invoke(this, EventArgs.Empty);
    }

    private bool PassesFilter(LogEntry e) => LogFilter switch
    {
        1 => e.Kind is LogKind.File or LogKind.Dir,
        2 => e.Kind is LogKind.Error or LogKind.ErrorDetail,
        _ => true,
    };
}
