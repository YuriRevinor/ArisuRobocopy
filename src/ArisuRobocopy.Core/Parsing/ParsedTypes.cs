namespace ArisuRobocopy.Core.Parsing;

/// <summary>robocopy 对文件/目录的分类（日志第二列）。</summary>
public enum FileClass
{
    Unknown,
    NewFile,
    Newer,
    Older,
    Changed,
    Same,
    Tweaked,
    Modified,
    Lonely,
    ExtraFile,
    Mismatch,
    NewDir,
    ExtraDir,
    ExistingDir,
}

public enum LogKind
{
    /// <summary>作业头、速度、结束时间等普通文本。</summary>
    Info,
    Dir,
    File,
    Error,
    /// <summary>错误的说明文字（错误行的下一行）。</summary>
    ErrorDetail,
    Summary,
}

public readonly record struct LogLine(LogKind Kind, string Text, FileClass Class = FileClass.Unknown);

public sealed class RobocopyError
{
    public required DateTime Time { get; init; }

    public required int Code { get; init; }

    public required string Action { get; init; }

    public required string Path { get; init; }

    public string Message { get; set; } = string.Empty;

    /// <summary>同一文件因重试而出现的次数。</summary>
    public int Attempts { get; set; } = 1;
}

/// <param name="Total">总数</param>
/// <param name="Copied">复制</param>
/// <param name="Skipped">跳过</param>
/// <param name="Mismatch">不匹配</param>
/// <param name="Failed">失败</param>
/// <param name="Extras">其他（多余）</param>
public readonly record struct SummaryRow(long Total, long Copied, long Skipped, long Mismatch, long Failed, long Extras);

public sealed record RobocopySummary(SummaryRow Dirs, SummaryRow Files, SummaryRow Bytes);

/// <summary>解析结果的接收方。</summary>
public interface IOutputSink
{
    void OnLine(in LogLine line);

    void OnDirectory(string path, FileClass cls);

    /// <summary>遇到一个文件行。<paramref name="size"/> 未知时为 -1。</summary>
    void OnFile(string name, FileClass cls, long size);

    void OnFileProgress(double percent);

    void OnError(RobocopyError error);

    void OnSummary(RobocopySummary summary);
}
