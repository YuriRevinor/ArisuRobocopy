using ArisuRobocopy.Core.Command;
using ArisuRobocopy.Core.Execution;
using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Parsing;

namespace ArisuRobocopy.Core.Tests;

/// <summary>调用真实 robocopy，只在 %TEMP%\ArisuRobocopyTest 下操作。</summary>
public sealed class IntegrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ArisuRobocopyTest", "it-" + Guid.NewGuid().ToString("N")[..8]);

    public IntegrationTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string MakeSource(string name)
    {
        var src = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(src, "子目录"));
        File.WriteAllText(Path.Combine(src, "a.txt"), "hello");
        File.WriteAllText(Path.Combine(src, "テスト😀.txt"), "unicode");
        File.WriteAllBytes(Path.Combine(src, "子目录", "big.bin"), new byte[3 * 1024 * 1024]);
        return src;
    }

    private JobRunner Runner(bool preScan = true, bool simulate = false) =>
        new(new RunSettings { PreScan = preScan, Simulate = simulate, LogDirectory = Path.Combine(_root, "logs") });

    [Fact]
    public async Task Copies_source_folder_itself_with_progress_and_unicode_names()
    {
        var src = MakeSource("源 文件夹");
        var job = new CopyJob { Sources = [src], Destination = Path.Combine(_root, "dst"), Options = BuiltInPresets.Defaults(1, 1) };
        var plan = JobPlanner.Plan(job);
        Assert.False(plan.HasErrors);

        var runner = Runner();
        var result = await runner.RunAsync(plan.Invocations, TestContext.Current.CancellationToken);

        Assert.True(result.Success, string.Join("\n", result.Invocations.Select(i => i.StdOut)));
        Assert.Equal(1, result.ExitCode);
        var target = Path.Combine(_root, "dst", "源 文件夹");
        Assert.True(File.Exists(Path.Combine(target, "a.txt")));
        Assert.True(File.Exists(Path.Combine(target, "テスト😀.txt")));
        Assert.True(File.Exists(Path.Combine(target, "子目录", "big.bin")));

        var snap = runner.Monitor.Snapshot();
        Assert.Equal(RunPhase.Completed, snap.Phase);
        Assert.Equal(3, snap.TotalFiles);
        Assert.Equal(snap.TotalBytes, snap.BytesDone);
        Assert.Equal(100d, snap.OverallPercent);
        Assert.Equal(3, result.TotalFiles.Copied);

        var lines = new List<LogLine>();
        runner.Monitor.DrainLines(lines);
        Assert.Contains(lines, l => l.Kind == LogKind.File && l.Text.Contains("テスト😀.txt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Drive_root_style_quoting_and_simulate_do_not_copy()
    {
        var src = MakeSource("sim");
        var job = new CopyJob { Sources = [src], Destination = Path.Combine(_root, "simdst"), Options = BuiltInPresets.Defaults(0, 0) };
        var result = await Runner(simulate: true).RunAsync(JobPlanner.Plan(job).Invocations, TestContext.Current.CancellationToken);
        Assert.True(result.Success);
        Assert.False(Directory.Exists(Path.Combine(_root, "simdst", "sim")));
        Assert.Contains("/L", result.Invocations[0].CommandLine, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_source_reports_fatal_exit()
    {
        var inv = new RobocopyInvocation(Path.Combine(_root, "nope"), Path.Combine(_root, "x"), [], BuiltInPresets.Defaults(0, 0), string.Empty);
        var runner = Runner(preScan: false);
        var result = await runner.RunAsync([inv], TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        Assert.Equal(16, result.ExitCode);
        Assert.Equal(1, runner.Monitor.Snapshot().Errors);
        Assert.Equal(RunPhase.Failed, runner.Monitor.Phase);
    }

    [Fact]
    public async Task Cancel_stops_process()
    {
        var src = Path.Combine(_root, "slow");
        Directory.CreateDirectory(src);
        for (var i = 0; i < 4; i++)
        {
            File.WriteAllBytes(Path.Combine(src, $"f{i}.bin"), new byte[16 * 1024 * 1024]);
        }

        var options = BuiltInPresets.Defaults(0, 0);
        options.Set("IPG", "50"); // 人为放慢
        var inv = new RobocopyInvocation(src, Path.Combine(_root, "slowdst"), [], options, string.Empty);
        using var cts = new CancellationTokenSource();
        var runner = Runner(preScan: false);
        var task = runner.RunAsync([inv], cts.Token);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.True(runner.Pause());
        Assert.Equal(RunPhase.Paused, runner.Monitor.Phase);
        Assert.True(runner.Resume());
        cts.Cancel();
        var result = await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.True(result.Cancelled);
        Assert.Equal(RunPhase.Cancelled, runner.Monitor.Phase);
    }

    [Fact]
    public async Task Rcj_written_by_gui_is_accepted_by_robocopy()
    {
        var src = MakeSource("rcj src");
        var options = BuiltInPresets.Defaults(0, 0);
        options.SetList("XF", ["*.bin"]);
        var inv = new RobocopyInvocation(src, Path.Combine(_root, "rcj dst"), ["*.txt"], options, string.Empty);
        var rcj = Path.Combine(_root, "job.rcj");
        // 源路径里有 ANSI 代码页无法表示的 emoji，应当拒绝写出。
        Assert.False(RcjSerializer.TryWrite(Path.Combine(_root, "bad.rcj"), inv with { Source = Path.Combine(src, "😀") }));
        Assert.True(RcjSerializer.TryWrite(rcj, inv));

        var log = Path.Combine(_root, "rcj.log");
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(RobocopyProcess.ExePath, $"/JOB:\"{rcj}\" /L /NJH /NJS /UNILOG:\"{log}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        await p.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(ExitCodes.IsSuccess(p.ExitCode), File.ReadAllText(log));
        var text = await File.ReadAllTextAsync(log, TestContext.Current.CancellationToken);
        Assert.Contains("a.txt", text, StringComparison.Ordinal);
        Assert.DoesNotContain("big.bin", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Store_round_trips_job()
    {
        var store = new DataStore(new AppPaths(Path.Combine(_root, "data"), Path.Combine(_root, "logs")));
        var job = new CopyJob { Name = "备份", Sources = [@"D:\a"], Destination = @"E:\b", TargetFolderName = "x" };
        job.Options.Set("MIR");
        job.Options.SetList("XD", ["node_modules"]);
        store.SaveJobs([job]);
        var loaded = Assert.Single(store.LoadJobs());
        Assert.Equal("备份", loaded.Name);
        Assert.True(loaded.Options.IsSet("mir"));
        Assert.Equal(["node_modules"], loaded.Options.GetList("XD"));

        var settings = store.LoadSettings();
        Assert.True(settings.IncludeSourceFolderDefault);
        settings.Draft = job;
        store.SaveSettings(settings);
        Assert.Equal(@"E:\b", store.LoadSettings().Draft!.Destination);
    }
}
