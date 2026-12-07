using System.Collections.Concurrent;
using ArisuRobocopy.Core.Parsing;

namespace ArisuRobocopy.Core.Execution;

public enum RunPhase
{
    Pending,
    Scanning,
    Running,
    Paused,
    Completed,
    Failed,
    Cancelled,
}

/// <summary>某一时刻的运行状态（供 UI 定时读取）。</summary>
public readonly record struct RunSnapshot
{
    public RunPhase Phase { get; init; }

    public int InvocationIndex { get; init; }

    public int InvocationCount { get; init; }

    public string? CurrentSource { get; init; }

    public string? CurrentDestination { get; init; }

    /// <summary>预扫描得到的待复制总字节，未知时为 -1。</summary>
    public long TotalBytes { get; init; }

    public long TotalFiles { get; init; }

    /// <summary>已完成字节（含当前文件已复制部分）。</summary>
    public long BytesDone { get; init; }

    public long FilesDone { get; init; }

    public long DirsSeen { get; init; }

    public long Extras { get; init; }

    public long Errors { get; init; }

    public string? CurrentFile { get; init; }

    public long CurrentFileSize { get; init; }

    public double CurrentFilePercent { get; init; }

    /// <summary>总进度百分比（0～100），未知时为 null。</summary>
    public double? OverallPercent => TotalBytes > 0
        ? Math.Min(100d, BytesDone * 100d / TotalBytes)
        : TotalBytes == 0 && TotalFiles >= 0 ? (Phase is RunPhase.Completed ? 100d : 0d) : null;
}

/// <summary>
/// 运行状态汇总，线程安全。作为 <see cref="IOutputSink"/> 接收解析事件，
/// 日志行与错误进入队列，由 UI 定时批量取走。
/// </summary>
public sealed class RunMonitor : IOutputSink
{
    private const int MaxPendingLines = 200_000;
    private const int MaxErrors = 10_000;

    private readonly Lock _gate = new();
    private readonly ConcurrentQueue<LogLine> _lines = new();
    private readonly ConcurrentQueue<RobocopyError> _newErrors = new();
    private readonly List<RobocopyError> _errors = [];
    private int _pendingLines;
    private long _droppedLines;

    private RunPhase _phase = RunPhase.Pending;
    private int _invIndex;
    private int _invCount;
    private string? _source;
    private string? _dest;
    private long _totalBytes = -1;
    private long _totalFiles = -1;
    private long _bytesDone;
    private long _filesDone;
    private long _dirs;
    private long _extras;
    private long _errorCount;

    // 当前文件
    private string? _curFile;
    private long _curSize = -1;
    private double _curPercent;
    private bool _curCounted;
    private bool _curFailed;
    private bool _curHadPercent;
    private bool _progressExpected;
    private bool _active;

    public long DroppedLines => Interlocked.Read(ref _droppedLines);

    public RunSnapshot Snapshot()
    {
        lock (_gate)
        {
            var partial = !_curCounted && _curSize > 0 ? (long)(_curSize * _curPercent / 100d) : 0;
            return new RunSnapshot
            {
                Phase = _phase,
                InvocationIndex = _invIndex,
                InvocationCount = _invCount,
                CurrentSource = _source,
                CurrentDestination = _dest,
                TotalBytes = _totalBytes,
                TotalFiles = _totalFiles,
                BytesDone = _bytesDone + partial,
                FilesDone = _filesDone,
                DirsSeen = _dirs,
                Extras = _extras,
                Errors = _errorCount,
                CurrentFile = _curFile,
                CurrentFileSize = _curSize,
                CurrentFilePercent = _curPercent,
            };
        }
    }

    public IReadOnlyList<RobocopyError> AllErrors()
    {
        lock (_gate)
        {
            return [.. _errors];
        }
    }

    /// <summary>取出待显示的日志行，最多 <paramref name="max"/> 条。</summary>
    public int DrainLines(List<LogLine> target, int max = int.MaxValue)
    {
        var n = 0;
        while (n < max && _lines.TryDequeue(out var line))
        {
            target.Add(line);
            n++;
        }

        Interlocked.Add(ref _pendingLines, -n);
        return n;
    }

    public int DrainErrors(List<RobocopyError> target)
    {
        var n = 0;
        while (_newErrors.TryDequeue(out var e))
        {
            target.Add(e);
            n++;
        }

        return n;
    }

    public void SetPhase(RunPhase phase)
    {
        lock (_gate)
        {
            _phase = phase;
        }
    }

    public RunPhase Phase
    {
        get
        {
            lock (_gate)
            {
                return _phase;
            }
        }
    }

    public void SetTotals(long totalBytes, long totalFiles)
    {
        lock (_gate)
        {
            _totalBytes = totalBytes;
            _totalFiles = totalFiles;
        }
    }

    public void BeginInvocation(int index, int count, string source, string destination, bool progressExpected)
    {
        lock (_gate)
        {
            FinishCurrentFileLocked();
            _invIndex = index;
            _invCount = count;
            _source = source;
            _dest = destination;
            _progressExpected = progressExpected;
            _active = true;
            _curFile = null;
            _curSize = -1;
            _curPercent = 0;
        }
    }

    public void EndInvocation()
    {
        lock (_gate)
        {
            FinishCurrentFileLocked();
            _active = false;
            _curFile = null;
            _curSize = -1;
            _curPercent = 0;
        }
    }

    /// <summary>写入一条 GUI 自身的信息行（如“开始第 2 个源”）。</summary>
    public void AddInfo(string text) => Enqueue(new LogLine(LogKind.Info, text));

    void IOutputSink.OnLine(in LogLine line) => Enqueue(line);

    void IOutputSink.OnDirectory(string path, FileClass cls)
    {
        lock (_gate)
        {
            if (cls == FileClass.ExtraDir)
            {
                _extras++;
            }
            else
            {
                _dirs++;
            }
        }
    }

    void IOutputSink.OnFile(string name, FileClass cls, long size)
    {
        lock (_gate)
        {
            if (!_active)
            {
                return;
            }

            if (cls is FileClass.ExtraFile or FileClass.Mismatch)
            {
                _extras++;
                return;
            }

            FinishCurrentFileLocked();
            _curFile = name;
            _curSize = size;
            _curPercent = 0;
            _curCounted = false;
            _curFailed = false;
            _curHadPercent = false;

            // 带 /V 时会列出跳过的相同文件，不计入进度。
            if (cls == FileClass.Same)
            {
                _curCounted = true;
            }
        }
    }

    void IOutputSink.OnFileProgress(double percent)
    {
        lock (_gate)
        {
            if (_curFile is null)
            {
                return;
            }

            _curHadPercent = true;
            _curPercent = percent;
            if (percent >= 100d && !_curCounted)
            {
                _curCounted = true;
                _filesDone++;
                _bytesDone += Math.Max(0, _curSize);
            }
        }
    }

    void IOutputSink.OnError(RobocopyError error)
    {
        lock (_gate)
        {
            _errorCount++;
            if (_curFile is not null && error.Path.EndsWith(_curFile, StringComparison.OrdinalIgnoreCase))
            {
                _curFailed = true;
            }

            if (_errors.Count < MaxErrors)
            {
                _errors.Add(error);
                _newErrors.Enqueue(error);
            }
        }
    }

    void IOutputSink.OnSummary(RobocopySummary summary)
    {
        // 摘要由 RobocopyProcess 单独捕获；这里无需处理。
    }

    private void FinishCurrentFileLocked()
    {
        if (_curFile is null || _curCounted || _curFailed)
        {
            return;
        }

        // 没有百分比输出时（/NP、/L 或 0 字节文件），视为已处理。
        if (!_progressExpected || _curSize == 0 || (!_curHadPercent && _curSize < 0))
        {
            _curCounted = true;
            _filesDone++;
            _bytesDone += Math.Max(0, _curSize);
        }
    }

    private void Enqueue(LogLine line)
    {
        if (Interlocked.Increment(ref _pendingLines) > MaxPendingLines)
        {
            Interlocked.Decrement(ref _pendingLines);
            Interlocked.Increment(ref _droppedLines);
            return;
        }

        _lines.Enqueue(line);
    }
}
