using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Jobs;

/// <summary>一次复制任务：源、目标与全部选项的快照。可保存、导入导出与重复运行。</summary>
public sealed class CopyJob
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>源路径，可为多个文件夹或文件；每个源单独生成一次 robocopy 调用。</summary>
    public List<string> Sources { get; set; } = [];

    public string Destination { get; set; } = string.Empty;

    /// <summary>为 true 时实际目标为 <c>目标\子文件夹名</c>，即把源文件夹本身复制过去。</summary>
    public bool IncludeSourceFolder { get; set; } = true;

    /// <summary>仅单个文件夹源时生效：自定义子文件夹名；为空时使用源文件夹名。</summary>
    public string? TargetFolderName { get; set; }

    /// <summary>文件名过滤（robocopy 的 <c>[file [file]...]</c>），为空表示 <c>*.*</c>。</summary>
    public List<string> FileFilters { get; set; } = [];

    public RobocopyOptions Options { get; set; } = new();

    /// <summary>原样追加到命令末尾的参数文本。</summary>
    public string ExtraArgs { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime ModifiedAt { get; set; } = DateTime.Now;

    public CopyJob Clone(bool newId = false) => new()
    {
        Id = newId ? Guid.NewGuid() : Id,
        Name = Name,
        Sources = [.. Sources],
        Destination = Destination,
        IncludeSourceFolder = IncludeSourceFolder,
        TargetFolderName = TargetFolderName,
        FileFilters = [.. FileFilters],
        Options = Options.Clone(),
        ExtraArgs = ExtraArgs,
        CreatedAt = CreatedAt,
        ModifiedAt = ModifiedAt,
    };
}
