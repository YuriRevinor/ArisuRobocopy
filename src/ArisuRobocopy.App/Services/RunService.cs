using System.Collections.ObjectModel;
using System.Media;
using System.Windows;
using System.Windows.Interop;
using ArisuRobocopy.Core.Command;
using ArisuRobocopy.Core.Execution;
using ArisuRobocopy.Core.Jobs;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ArisuRobocopy.App.Services;

public enum QueueStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
    Cancelled,
}

public sealed partial class QueueItem : ObservableObject
{
    public QueueItem(CopyJob job, bool simulate)
    {
        Job = job;
        Simulate = simulate;
    }

    public CopyJob Job { get; }

    public bool Simulate { get; }

    public string Name => string.IsNullOrWhiteSpace(Job.Name) ? string.Join(", ", Job.Sources.Select(Path.GetFileName)) : Job.Name;

    public string Route => $"{string.Join("; ", Job.Sources)}  →  {Job.Destination}";

    [ObservableProperty]
    public partial QueueStatus Status { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string ResultText { get; set; } = string.Empty;

    public JobRunResult? Result { get; set; }

    internal CancellationTokenSource? Cancellation { get; set; }
}

/// <summary>任务队列与当前运行。任务按顺序执行。</summary>
public sealed partial class RunService : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly HistoryService _history;

    public RunService(SettingsService settings, HistoryService history)
    {
        _settings = settings;
        _history = history;
    }

    public ObservableCollection<QueueItem> Queue { get; } = [];

    [ObservableProperty]
    public partial bool IsRunning { get; private set; }

    [ObservableProperty]
    public partial QueueItem? Current { get; private set; }

    public JobRunner? Runner { get; private set; }

    public event EventHandler<QueueItem>? RunStarted;

    public event EventHandler<QueueItem>? RunFinished;

    public QueueItem Enqueue(CopyJob job, bool simulate, bool front = false)
    {
        var item = new QueueItem(job.Clone(), simulate);
        if (front)
        {
            var index = Queue.TakeWhile(q => q.Status != QueueStatus.Pending).Count();
            Queue.Insert(index, item);
        }
        else
        {
            Queue.Add(item);
        }

        return item;
    }

    /// <summary>立即运行（插到队列最前面并启动队列）。</summary>
    public async Task RunNowAsync(CopyJob job, bool simulate)
    {
        Enqueue(job, simulate, front: true);
        await StartAsync();
    }

    public async Task StartAsync()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        try
        {
            while (Queue.FirstOrDefault(q => q.Status == QueueStatus.Pending) is { } item)
            {
                await RunItemAsync(item);
            }
        }
        finally
        {
            IsRunning = false;
            Current = null;
        }
    }

    public void Pause() => Runner?.Pause();

    public void Resume() => Runner?.Resume();

    public void CancelCurrent() => Current?.Cancellation?.Cancel();

    public void CancelAll()
    {
        foreach (var item in Queue.Where(q => q.Status == QueueStatus.Pending).ToList())
        {
            item.Status = QueueStatus.Cancelled;
        }

        CancelCurrent();
    }

    public void Remove(QueueItem item)
    {
        if (item.Status == QueueStatus.Running)
        {
            return;
        }

        Queue.Remove(item);
    }

    public void ClearFinished()
    {
        foreach (var item in Queue.Where(q => q.Status is not (QueueStatus.Pending or QueueStatus.Running)).ToList())
        {
            Queue.Remove(item);
        }
    }

    public void Move(QueueItem item, int delta)
    {
        var i = Queue.IndexOf(item);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= Queue.Count || Queue[j].Status != QueueStatus.Pending || item.Status != QueueStatus.Pending)
        {
            return;
        }

        Queue.Move(i, j);
    }

    private async Task RunItemAsync(QueueItem item)
    {
        var plan = await Task.Run(() => JobPlanner.Plan(item.Job));
        if (plan.HasErrors)
        {
            item.Status = QueueStatus.Failed;
            item.ResultText = string.Join("; ", plan.Issues.Where(i => i.Severity == Core.Options.IssueSeverity.Error).Select(i => Loc.F(i.Code, i.Args)));
            return;
        }

        var s = _settings.Settings;
        var runner = new JobRunner(new RunSettings
        {
            PreScan = s.PreScan,
            Simulate = item.Simulate,
            LogDirectory = _settings.Store.Paths.LogDirectory,
        });

        using var cts = new CancellationTokenSource();
        item.Cancellation = cts;
        item.Status = QueueStatus.Running;
        Runner = runner;
        Current = item;
        RunStarted?.Invoke(this, item);

        JobRunResult result;
        try
        {
            result = await Task.Run(() => runner.RunAsync(plan.Invocations, cts.Token));
        }
        catch (Exception ex)
        {
            runner.Monitor.AddInfo(ex.Message);
            runner.Monitor.SetPhase(RunPhase.Failed);
            result = new JobRunResult([], false, DateTime.Now, DateTime.Now);
            item.ResultText = ex.Message;
        }

        item.Result = result;
        item.Cancellation = null;
        item.Status = result.Cancelled ? QueueStatus.Cancelled : result.Success ? QueueStatus.Succeeded : QueueStatus.Failed;
        item.Progress = result.Success ? 100 : item.Progress;
        if (item.ResultText.Length == 0)
        {
            item.ResultText = Loc.F("Run.ResultShort", result.TotalFiles.Copied, Loc.Bytes(result.TotalBytes.Copied), result.TotalFiles.Failed);
        }

        AddHistory(item, result);
        _settings.Store.PruneLogs(s.KeepLogs);
        RunFinished?.Invoke(this, item);
        Notify(item);
    }

    private void AddHistory(QueueItem item, JobRunResult result)
    {
        _history.Add(new HistoryEntry
        {
            JobName = item.Name,
            Job = item.Job.Clone(),
            StartedAt = result.StartedAt,
            EndedAt = result.EndedAt,
            ExitCode = result.ExitCode,
            Cancelled = result.Cancelled,
            Simulated = item.Simulate,
            FilesCopied = result.TotalFiles.Copied,
            FilesSkipped = result.TotalFiles.Skipped,
            FilesFailed = result.TotalFiles.Failed,
            Extras = result.TotalFiles.Extras + result.TotalDirs.Extras,
            BytesCopied = result.TotalBytes.Copied,
            Commands = [.. result.Invocations.Select(i => i.Invocation.CommandLine)],
            LogPaths = [.. result.Invocations.Select(i => i.LogPath)],
        });
    }

    private void Notify(QueueItem item)
    {
        if (!_settings.Settings.NotifyOnComplete)
        {
            return;
        }

        var window = Application.Current.MainWindow;
        if (window is null || window.IsActive)
        {
            return;
        }

        (item.Status == QueueStatus.Succeeded ? SystemSounds.Asterisk : SystemSounds.Exclamation).Play();
        FlashWindow(new WindowInteropHelper(window).Handle);
    }

    private static void FlashWindow(IntPtr hwnd)
    {
        var info = new FlashInfo
        {
            Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<FlashInfo>(),
            Hwnd = hwnd,
            Flags = 0x3 | 0xC, // FLASHW_ALL | FLASHW_TIMERNOFG
            Count = 5,
        };
        FlashWindowEx(ref info);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Hwnd;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }
}
