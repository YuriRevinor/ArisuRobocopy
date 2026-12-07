using ArisuRobocopy.Core.Execution;
using ArisuRobocopy.Core.Parsing;

namespace ArisuRobocopy.Core.Tests;

/// <summary>样本取自本机 robocopy 实际输出（&lt;T&gt;=制表符，&lt;CR&gt;=回车）。</summary>
public class OutputParserTests
{
    internal const string ChineseLog = """

        -------------------------------------------------------------------------------
           ROBOCOPY     ::     Windows 的可靠文件复制
        -------------------------------------------------------------------------------

          开始时间: 2026年12月7日 13:56:27
                源 : C:\T\cls\s\
              目标 : C:\T\cls\d\

              文件: *.*
        <T>
              选项: *.* /V /X /S /E /DCOPY:DA /COPY:DAT /R:1 /W:1

        ------------------------------------------------------------------------------

        <T>                   7<T>C:\T\cls\s\
        <T>*多余目录         -1<T>C:\T\cls\d\extradir\
        <T>  *多余文件   <T><T>       7<T>extra.txt
        <T>          相同<T><T>       6<T>same.txt
        <T>  *不匹配     <T><T>      13<T>mismatch
        <T>    已更改的  <T><T>       6<T>changed.txt<CR>100%
        <T>    较新的    <T><T>       6<T>locked.txt
        2026/12/07 13:56:27 错误 32 (0x00000020) 正在复制文件 C:\T\cls\s\locked.txt
        另一个程序正在使用此文件，进程无法访问。<CR>
        正在等待 1 秒... 正在重试...
        <T>    较新的    <T><T>       6<T>locked.txt
        2026/12/07 13:56:28 错误 32 (0x00000020) 正在复制文件 C:\T\cls\s\locked.txt
        另一个程序正在使用此文件，进程无法访问。<CR>

        错误: 超过重试限制。

        <T>    新文件    <T><T>       5<T>new.txt<CR>100%
        <T>    较新的    <T><T>       7<T>newer.txt<CR>100%
        <T>    较旧的    <T><T>       7<T>older.txt<CR>100%
        <T>                   1<T>C:\T\cls\s\sub\
        <T>    新文件    <T><T>31457280<T>x.bin<CR>  3.3%<CR> 50.0%<CR>100%

        ------------------------------------------------------------------------------

                          总数        复制        跳过       不匹配        失败        其他
               目录:         2         0         2         0         0         1
               文件:         8         5         1         1         1         1
               字节:  31457330  31457305         6        13         6         7
               时间:   0:00:01   0:00:00                       0:00:01   0:00:00


               速度:               3,500 字节/秒。
           已结束: 2026年12月7日 13:56:28
        """;

    internal const string EnglishLog = """
        <T>  New Dir         12<T>C:\T\big\
        <T>    New File  <T><T>  64.0 m<T>f1.bin<CR>  0%  <CR>100%
        <T>    New File  <T><T>  1.5 g<T>f2.bin
        <T>  *EXTRA File <T><T>       7<T>extra.txt

        ------------------------------------------------------------------------------

                       Total    Copied   Skipped  Mismatch    FAILED    Extras
            Dirs :         2         0         2         0         0         1
           Files :         8         5         1         1         1         1
           Bytes :   1.20 m    64.0 k         6        13         6         7
           Times :   0:00:01   0:00:00                       0:00:01   0:00:00
        """;

    internal static string Expand(string sample) =>
        sample.Replace("<T>", "\t", StringComparison.Ordinal).Replace("<CR>", "\r", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);

    private sealed class Recorder : IOutputSink
    {
        public List<(string Name, FileClass Cls, long Size)> Files { get; } = [];

        public List<(string Path, FileClass Cls)> Dirs { get; } = [];

        public List<double> Percents { get; } = [];

        public List<RobocopyError> Errors { get; } = [];

        public List<LogLine> Lines { get; } = [];

        public RobocopySummary? Summary { get; private set; }

        public void OnLine(in LogLine line) => Lines.Add(line);

        public void OnDirectory(string path, FileClass cls) => Dirs.Add((path, cls));

        public void OnFile(string name, FileClass cls, long size) => Files.Add((name, cls, size));

        public void OnFileProgress(double percent) => Percents.Add(percent);

        public void OnError(RobocopyError error) => Errors.Add(error);

        public void OnSummary(RobocopySummary summary) => Summary = summary;
    }

    private static Recorder Parse(string text, int chunk = int.MaxValue)
    {
        var rec = new Recorder();
        var parser = new OutputParser(rec);
        for (var i = 0; i < text.Length; i += chunk)
        {
            parser.Feed(text.AsSpan(i, Math.Min(chunk, text.Length - i)));
        }

        parser.Complete();
        return rec;
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(7)]
    [InlineData(1)]
    public void Parses_chinese_log(int chunk)
    {
        var rec = Parse(Expand(ChineseLog), chunk);

        Assert.Equal(
            [FileClass.ExtraFile, FileClass.Same, FileClass.Mismatch, FileClass.Changed, FileClass.Newer, FileClass.Newer, FileClass.NewFile, FileClass.Newer, FileClass.Older, FileClass.NewFile],
            rec.Files.Select(f => f.Cls));
        Assert.Equal(31457280, rec.Files[^1].Size);
        Assert.Equal("x.bin", rec.Files[^1].Name);

        Assert.Equal([FileClass.ExistingDir, FileClass.ExtraDir, FileClass.ExistingDir], rec.Dirs.Select(d => d.Cls));

        var err = Assert.Single(rec.Errors);
        Assert.Equal(32, err.Code);
        Assert.Equal(2, err.Attempts);
        Assert.Equal(@"C:\T\cls\s\locked.txt", err.Path);
        Assert.Equal("正在复制文件", err.Action);
        Assert.Equal("另一个程序正在使用此文件，进程无法访问。", err.Message);

        Assert.Equal([100d, 100d, 100d, 100d, 3.3, 50d, 100d], rec.Percents);

        Assert.NotNull(rec.Summary);
        Assert.Equal(new SummaryRow(8, 5, 1, 1, 1, 1), rec.Summary!.Files);
        Assert.Equal(new SummaryRow(2, 0, 2, 0, 0, 1), rec.Summary.Dirs);
        Assert.Equal(31457305, rec.Summary.Bytes.Copied);

        Assert.Contains(rec.Lines, l => l.Kind == LogKind.Error && l.Text.StartsWith("错误: 超过重试限制", StringComparison.Ordinal));
    }

    [Fact]
    public void Parses_english_units()
    {
        var rec = Parse(Expand(EnglishLog));
        Assert.Equal(64L * 1024 * 1024, rec.Files[0].Size);
        Assert.Equal((long)(1.5 * 1024 * 1024 * 1024), rec.Files[1].Size);
        Assert.Equal(FileClass.ExtraFile, rec.Files[2].Cls);
        Assert.Equal(FileClass.NewDir, rec.Dirs[0].Cls);
        Assert.Equal((long)Math.Round(1.2 * 1024 * 1024), rec.Summary!.Bytes.Total);
        Assert.Equal(64L * 1024, rec.Summary.Bytes.Copied);
    }

    [Fact]
    public void Monitor_tracks_progress()
    {
        var monitor = new RunMonitor();
        monitor.BeginInvocation(0, 1, "s", "d", progressExpected: true);
        var parser = new OutputParser(monitor);
        parser.Feed(Expand(ChineseLog));
        parser.Complete();
        monitor.EndInvocation();

        var snap = monitor.Snapshot();
        // 有 100% 的文件：changed 6 + new 5 + newer 7 + older 7 + x.bin 31457280；locked 失败、same 跳过。
        Assert.Equal(5, snap.FilesDone);
        Assert.Equal(6 + 5 + 7 + 7 + 31457280, snap.BytesDone);
        Assert.Equal(1, snap.Errors);
        Assert.Equal(3, snap.Extras); // 多余目录、多余文件、不匹配

        var lines = new List<LogLine>();
        monitor.DrainLines(lines);
        Assert.NotEmpty(lines);
    }

    [Fact]
    public void Monitor_partial_progress_of_current_file()
    {
        var monitor = new RunMonitor();
        monitor.BeginInvocation(0, 1, "s", "d", progressExpected: true);
        monitor.SetTotals(1000, 1);
        var parser = new OutputParser(monitor);
        parser.Feed("\t    New File  \t\t    1000\tbig.bin\r 25.0%\r");
        var snap = monitor.Snapshot();
        Assert.Equal(250, snap.BytesDone);
        Assert.Equal(25d, snap.OverallPercent);
        Assert.Equal("big.bin", snap.CurrentFile);
    }

    [Fact]
    public void No_progress_mode_counts_on_next_line()
    {
        var monitor = new RunMonitor();
        monitor.BeginInvocation(0, 1, "s", "d", progressExpected: false);
        var parser = new OutputParser(monitor);
        parser.Feed("\t    New File  \t\t    10\ta\r\n\t    New File  \t\t    20\tb\r\n");
        parser.Complete();
        monitor.EndInvocation();
        Assert.Equal(30, monitor.Snapshot().BytesDone);
        Assert.Equal(2, monitor.Snapshot().FilesDone);
    }

    [Theory]
    [InlineData("31457280", 31457280)]
    [InlineData("64.0 m", 67108864)]
    [InlineData("7 2026/12/07 04:52:07", 7)]
    [InlineData("0", 0)]
    public void Size_field(string text, long expected)
    {
        Assert.True(OutputParser.TryParseSizeField(text, out var size));
        Assert.Equal(expected, size);
    }
}
