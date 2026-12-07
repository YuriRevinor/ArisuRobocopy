using System.Diagnostics;
using System.Globalization;
using System.Text;
using ArisuRobocopy.Core.Parsing;

namespace ArisuRobocopy.Core.Execution;

public sealed record ProcessOutcome(int ExitCode, bool Cancelled, RobocopySummary? Summary, string StdOut);

/// <summary>
/// 运行一次 robocopy.exe，并实时读取其 /UNILOG 日志（UTF-16）送入 <see cref="OutputParser"/>。
/// stdout 只用于捕获参数错误等不写日志的输出。
/// </summary>
public sealed class RobocopyProcess
{
    private const int StdOutCap = 64 * 1024;

    private readonly Lock _gate = new();
    private Process? _process;
    private bool _suspended;

    static RobocopyProcess() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static string ExePath { get; } = Path.Combine(Environment.SystemDirectory, "robocopy.exe");

    public bool IsSuspended
    {
        get
        {
            lock (_gate)
            {
                return _suspended;
            }
        }
    }

    public bool Suspend()
    {
        lock (_gate)
        {
            if (_process is null || _process.HasExited || _suspended)
            {
                return false;
            }

            _suspended = NativeMethods.NtSuspendProcess(_process.Handle) >= 0;
            return _suspended;
        }
    }

    public bool Resume()
    {
        lock (_gate)
        {
            if (_process is null || !_suspended)
            {
                return false;
            }

            if (!_process.HasExited)
            {
                NativeMethods.NtResumeProcess(_process.Handle);
            }

            _suspended = false;
            return true;
        }
    }

    /// <param name="arguments">完整参数，必须已包含 <c>/UNILOG</c> 或 <c>/UNILOG+</c> 指向 <paramref name="logPath"/>。</param>
    /// <param name="logOffset">从日志的哪个字节开始读取（追加模式时为原文件长度）。</param>
    public async Task<ProcessOutcome> RunAsync(string arguments, string logPath, long logOffset, IOutputSink sink, CancellationToken ct)
    {
        var capture = new SummaryCapture(sink);
        var parser = new OutputParser(capture);
        var stdout = new StringBuilder();

        var oem = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        var psi = new ProcessStartInfo(ExePath, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = oem,
            StandardErrorEncoding = oem,
            WorkingDirectory = Environment.SystemDirectory,
        };

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        DataReceivedEventHandler collect = (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (stdout)
            {
                if (stdout.Length < StdOutCap)
                {
                    stdout.AppendLine(e.Data);
                }
            }
        };
        process.OutputDataReceived += collect;
        process.ErrorDataReceived += collect;

        process.Start();
        try
        {
            ChildProcessGuard.Attach(process.Handle);
        }
        catch (InvalidOperationException)
        {
            // 进程已退出。
        }

        lock (_gate)
        {
            _process = process;
            _suspended = false;
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var cancelled = false;
        await using var reg = ct.Register(() =>
        {
            cancelled = true;
            try
            {
                Resume();
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // 已退出。
            }
        });

        await TailAsync(process, logPath, logOffset, parser).ConfigureAwait(false);
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

        lock (_gate)
        {
            _process = null;
            _suspended = false;
        }

        string output;
        lock (stdout)
        {
            output = stdout.ToString();
        }

        return new ProcessOutcome(process.ExitCode, cancelled, capture.Summary, output);
    }

    private static async Task TailAsync(Process process, string logPath, long offset, OutputParser parser)
    {
        var decoder = Encoding.Unicode.GetDecoder();
        var bytes = new byte[64 * 1024];
        var chars = new char[Encoding.Unicode.GetMaxCharCount(bytes.Length) + 2];
        var bomChecked = offset > 0;
        FileStream? fs = null;

        try
        {
            while (true)
            {
                var exited = process.HasExited;

                if (fs is null && File.Exists(logPath))
                {
                    try
                    {
                        fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
                        fs.Seek(offset, SeekOrigin.Begin);
                    }
                    catch (IOException)
                    {
                        fs = null;
                    }
                }

                var total = 0;
                if (fs is not null)
                {
                    int n;
                    while ((n = fs.Read(bytes, 0, bytes.Length)) > 0)
                    {
                        var start = 0;
                        if (!bomChecked && n >= 2)
                        {
                            bomChecked = true;
                            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                            {
                                start = 2;
                            }
                        }

                        var count = decoder.GetChars(bytes, start, n - start, chars, 0, flush: false);
                        parser.Feed(chars.AsSpan(0, count));
                        total += n;
                    }
                }

                if (exited && total == 0)
                {
                    break;
                }

                if (total == 0)
                {
                    await Task.Delay(60).ConfigureAwait(false);
                }
            }

            var tail = decoder.GetChars([], 0, 0, chars, 0, flush: true);
            parser.Feed(chars.AsSpan(0, tail));
            parser.Complete();
        }
        finally
        {
            if (fs is not null)
            {
                await fs.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>透传事件并记下最后一份摘要。</summary>
    private sealed class SummaryCapture(IOutputSink inner) : IOutputSink
    {
        public RobocopySummary? Summary { get; private set; }

        public void OnLine(in LogLine line) => inner.OnLine(line);

        public void OnDirectory(string path, FileClass cls) => inner.OnDirectory(path, cls);

        public void OnFile(string name, FileClass cls, long size) => inner.OnFile(name, cls, size);

        public void OnFileProgress(double percent) => inner.OnFileProgress(percent);

        public void OnError(RobocopyError error) => inner.OnError(error);

        public void OnSummary(RobocopySummary summary)
        {
            Summary = summary;
            inner.OnSummary(summary);
        }
    }
}
