using ArisuRobocopy.Core.Command;
using ArisuRobocopy.Core.Options;
using ArisuRobocopy.Core.Parsing;

namespace ArisuRobocopy.Core.Execution;

public sealed record RunSettings
{
    /// <summary>正式复制前用 /L 统计总量，以显示总进度。</summary>
    public bool PreScan { get; init; } = true;

    /// <summary>模拟运行：追加 /L，不做任何更改。</summary>
    public bool Simulate { get; init; }

    /// <summary>GUI 内部日志目录。</summary>
    public required string LogDirectory { get; init; }
}

public sealed record InvocationResult(
    RobocopyInvocation Invocation,
    string CommandLine,
    int ExitCode,
    RobocopySummary? Summary,
    string StdOut,
    string LogPath,
    DateTime StartedAt,
    DateTime EndedAt);

public sealed record JobRunResult(IReadOnlyList<InvocationResult> Invocations, bool Cancelled, DateTime StartedAt, DateTime EndedAt)
{
    /// <summary>各调用退出码按位合并（被取消时为 -1）。</summary>
    public int ExitCode => Cancelled ? -1 : Invocations.Aggregate(0, (acc, r) => acc | Math.Max(0, r.ExitCode));

    public bool Success => !Cancelled && Invocations.All(r => ExitCodes.IsSuccess(r.ExitCode));

    public SummaryRow TotalFiles => Sum(s => s.Files);

    public SummaryRow TotalBytes => Sum(s => s.Bytes);

    public SummaryRow TotalDirs => Sum(s => s.Dirs);

    private SummaryRow Sum(Func<RobocopySummary, SummaryRow> pick)
    {
        long t = 0, c = 0, s = 0, m = 0, f = 0, e = 0;
        foreach (var r in Invocations)
        {
            if (r.Summary is null)
            {
                continue;
            }

            var row = pick(r.Summary);
            t += row.Total;
            c += row.Copied;
            s += row.Skipped;
            m += row.Mismatch;
            f += row.Failed;
            e += row.Extras;
        }

        return new SummaryRow(t, c, s, m, f, e);
    }
}

/// <summary>执行一个任务计划：可选预扫描 → 逐个源运行 robocopy，并汇总进度到 <see cref="Monitor"/>。</summary>
public sealed class JobRunner(RunSettings settings)
{
    /// <summary>预扫描与内部日志使用时需从参数中去掉的项。</summary>
    private static readonly string[] PreScanStrip = ["LOG", "LOG+", "UNILOG", "UNILOG+", "TEE", "MON", "MOT", "RH", "PF", "NFL", "NDL", "NP", "V", "X", "REG"];

    private readonly RobocopyProcess _process = new();
    private readonly Lock _gate = new();
    private RunPhase _phaseBeforePause;

    public RunMonitor Monitor { get; } = new();

    public bool IsPaused => _process.IsSuspended;

    public bool Pause()
    {
        lock (_gate)
        {
            var phase = Monitor.Phase;
            if (phase is not (RunPhase.Running or RunPhase.Scanning) || !_process.Suspend())
            {
                return false;
            }

            _phaseBeforePause = phase;
            Monitor.SetPhase(RunPhase.Paused);
            return true;
        }
    }

    public bool Resume()
    {
        lock (_gate)
        {
            if (!_process.Resume())
            {
                return false;
            }

            Monitor.SetPhase(_phaseBeforePause);
            return true;
        }
    }

    public async Task<JobRunResult> RunAsync(IReadOnlyList<RobocopyInvocation> invocations, CancellationToken ct)
    {
        Directory.CreateDirectory(settings.LogDirectory);
        var started = DateTime.Now;
        var results = new List<InvocationResult>();
        var stamp = started.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);

        try
        {
            var simulate = settings.Simulate || invocations.Any(i => i.Options.IsSet("L"));
            var monitorMode = invocations.Any(i => i.Options.IsSet("MON") || i.Options.IsSet("MOT"));
            if (settings.PreScan && !simulate && !monitorMode)
            {
                Monitor.SetPhase(RunPhase.Scanning);
                long bytes = 0, files = 0;
                var ok = true;
                for (var i = 0; i < invocations.Count && !ct.IsCancellationRequested; i++)
                {
                    var inv = invocations[i];
                    Monitor.BeginInvocation(i, invocations.Count, inv.Source, inv.Destination, progressExpected: false);
                    var summary = await PreScanAsync(inv, Path.Combine(settings.LogDirectory, $"{stamp}-scan{i + 1}.log"), ct).ConfigureAwait(false);
                    if (summary is null)
                    {
                        ok = false;
                        continue;
                    }

                    bytes += summary.Bytes.Copied;
                    files += summary.Files.Copied;
                }

                Monitor.EndInvocation();
                if (ok)
                {
                    Monitor.SetTotals(bytes, files);
                }
            }

            for (var i = 0; i < invocations.Count; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                var inv = invocations[i];
                var opts = inv.Options.Clone();
                if (settings.Simulate)
                {
                    opts.Set("L");
                }

                var progressExpected = !opts.IsSet("NP") && !opts.IsSet("L");
                var (args, logPath, offset) = BuildRunArguments(inv with { Options = opts }, Path.Combine(settings.LogDirectory, $"{stamp}-run{i + 1}.log"));

                Monitor.SetPhase(RunPhase.Running);
                Monitor.BeginInvocation(i, invocations.Count, inv.Source, inv.Destination, progressExpected);
                var invStart = DateTime.Now;
                var outcome = await _process.RunAsync(args, logPath, offset, Monitor, ct).ConfigureAwait(false);
                Monitor.EndInvocation();

                if (!string.IsNullOrWhiteSpace(outcome.StdOut) && !File.Exists(logPath))
                {
                    // 参数错误等情况 robocopy 不会写日志，把 stdout 显示出来。
                    foreach (var line in outcome.StdOut.Split('\n'))
                    {
                        Monitor.AddInfo(line.TrimEnd('\r'));
                    }
                }

                results.Add(new InvocationResult(inv with { Options = opts }, "robocopy " + args, outcome.Cancelled ? -1 : outcome.ExitCode, outcome.Summary, outcome.StdOut, logPath, invStart, DateTime.Now));
                if (outcome.Cancelled)
                {
                    break;
                }
            }
        }
        finally
        {
            if (Monitor.Phase == RunPhase.Paused)
            {
                _process.Resume();
            }
        }

        var cancelled = ct.IsCancellationRequested;
        var result = new JobRunResult(results, cancelled, started, DateTime.Now);
        Monitor.SetPhase(cancelled ? RunPhase.Cancelled : result.Success ? RunPhase.Completed : RunPhase.Failed);
        return result;
    }

    /// <summary>
    /// 生成实际执行的参数：在用户参数后追加 /BYTES 与内部 UTF-16 日志。
    /// 用户自己指定了 /UNILOG 或 /UNILOG+ 时直接读取用户的日志，不再追加。
    /// </summary>
    public static (string Args, string LogPath, long Offset) BuildRunArguments(RobocopyInvocation inv, string internalLog)
    {
        var tokens = CommandBuilder.BuildTokens(inv.Source, inv.Destination, inv.FileFilters, inv.Options);
        if (!inv.Options.IsSet("BYTES"))
        {
            tokens.Add("/BYTES");
        }

        string logPath;
        long offset = 0;
        if (inv.Options.Get("UNILOG") is { Length: > 0 } uni)
        {
            logPath = PathUtil.Normalize(uni);
            TryDelete(logPath);
        }
        else if (inv.Options.Get("UNILOG+") is { Length: > 0 } uniAppend)
        {
            logPath = PathUtil.Normalize(uniAppend);
            offset = File.Exists(logPath) ? new FileInfo(logPath).Length : 0;
        }
        else
        {
            logPath = internalLog;
            tokens.Add("/UNILOG:" + PathUtil.Quote(logPath));
        }

        return (CommandBuilder.Join(tokens, inv.ExtraArgs), logPath, offset);
    }

    private async Task<RobocopySummary?> PreScanAsync(RobocopyInvocation inv, string logPath, CancellationToken ct)
    {
        var opts = inv.Options.Clone();
        foreach (var key in PreScanStrip)
        {
            opts.Unset(key);
        }

        foreach (var key in new[] { "L", "NP", "NFL", "NDL", "NJH", "BYTES" })
        {
            opts.Set(key);
        }

        var tokens = CommandBuilder.BuildTokens(inv.Source, inv.Destination, inv.FileFilters, opts);
        tokens.Add("/UNILOG:" + PathUtil.Quote(logPath));
        var outcome = await _process.RunAsync(CommandBuilder.Join(tokens, inv.ExtraArgs), logPath, 0, NullSink.Instance, ct).ConfigureAwait(false);
        TryDelete(logPath);
        return outcome.Cancelled || outcome.ExitCode >= 16 ? null : outcome.Summary;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 忽略。
        }
    }

    private sealed class NullSink : IOutputSink
    {
        public static NullSink Instance { get; } = new();

        public void OnLine(in LogLine line)
        {
        }

        public void OnDirectory(string path, FileClass cls)
        {
        }

        public void OnFile(string name, FileClass cls, long size)
        {
        }

        public void OnFileProgress(double percent)
        {
        }

        public void OnError(RobocopyError error)
        {
        }

        public void OnSummary(RobocopySummary summary)
        {
        }
    }
}
