namespace ArisuRobocopy.Core.Execution;

/// <summary>robocopy 退出码（按位组合）。≥8 表示有失败。</summary>
[Flags]
public enum RobocopyExitCode
{
    NoChange = 0,
    /// <summary>有文件被复制。</summary>
    Copied = 1,
    /// <summary>目标中有多余文件/目录。</summary>
    Extras = 2,
    /// <summary>有不匹配的文件/目录。</summary>
    Mismatch = 4,
    /// <summary>有文件复制失败。</summary>
    Failed = 8,
    /// <summary>致命错误（参数错误、源不可访问等）。</summary>
    Fatal = 16,
}

public static class ExitCodes
{
    public static bool IsSuccess(int code) => code is >= 0 and < 8;

    public static RobocopyExitCode ToFlags(int code) => code < 0 ? RobocopyExitCode.Fatal : (RobocopyExitCode)code;
}
