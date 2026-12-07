using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Command;

/// <summary>一次具体的 robocopy 调用（一个源 → 一个实际目标）。</summary>
public sealed record RobocopyInvocation(
    string Source,
    string Destination,
    IReadOnlyList<string> FileFilters,
    RobocopyOptions Options,
    string ExtraArgs)
{
    /// <summary>当源是单个文件时为 true（源=父目录，过滤=文件名）。</summary>
    public bool IsSingleFile { get; init; }

    /// <summary>传给 robocopy.exe 的参数串（不含 GUI 内部追加的参数）。</summary>
    public string Arguments => CommandBuilder.Join(CommandBuilder.BuildTokens(Source, Destination, FileFilters, Options), ExtraArgs);

    /// <summary>可直接在终端运行的完整命令。</summary>
    public string CommandLine => "robocopy " + Arguments;
}
