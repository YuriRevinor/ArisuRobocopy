namespace ArisuRobocopy.Core.Command;

/// <summary>文件系统查询，便于测试替换。</summary>
public interface IFileSystemProbe
{
    bool DirectoryExists(string path);

    bool FileExists(string path);

    string? GetVolumeLabel(string driveRoot);
}

public sealed class FileSystemProbe : IFileSystemProbe
{
    public static FileSystemProbe Instance { get; } = new();

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool FileExists(string path) => File.Exists(path);

    public string? GetVolumeLabel(string driveRoot)
    {
        try
        {
            var d = new DriveInfo(driveRoot);
            return d.IsReady ? d.VolumeLabel : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
