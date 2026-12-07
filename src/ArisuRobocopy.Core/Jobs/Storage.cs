using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArisuRobocopy.Core.Jobs;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(List<CopyJob>))]
[JsonSerializable(typeof(List<Preset>))]
[JsonSerializable(typeof(List<HistoryEntry>))]
[JsonSerializable(typeof(CopyJob))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;

/// <summary>
/// 数据文件位置。程序是便携的：默认全部放在程序目录下的 <c>Data</c>（日志在 <c>Data/logs</c>），不写入其他目录。
/// </summary>
public sealed class AppPaths
{
    public AppPaths(string? dataRoot = null, string? logRoot = null)
    {
        DataDirectory = dataRoot ?? Path.Combine(AppContext.BaseDirectory, "Data");
        LogDirectory = logRoot ?? Path.Combine(DataDirectory, "logs");
    }

    /// <summary>检查数据目录能否写入（程序放在只读位置时会失败）。</summary>
    public bool CanWrite()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var probe = Path.Combine(DataDirectory, $".write-test-{Environment.ProcessId}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public string DataDirectory { get; }

    public string LogDirectory { get; }

    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public string JobsFile => Path.Combine(DataDirectory, "jobs.json");

    public string PresetsFile => Path.Combine(DataDirectory, "presets.json");

    public string HistoryFile => Path.Combine(DataDirectory, "history.json");
}

/// <summary>读写 JSON 数据文件。写入先写临时文件再替换，避免中途崩溃损坏数据。</summary>
public sealed class DataStore(AppPaths paths)
{
    private readonly Lock _gate = new();

    public AppPaths Paths => paths;

    public AppSettings LoadSettings() => Load(paths.SettingsFile, CoreJsonContext.Default.AppSettings) ?? new AppSettings();

    public void SaveSettings(AppSettings settings) => Save(paths.SettingsFile, settings, CoreJsonContext.Default.AppSettings);

    public List<CopyJob> LoadJobs() => Load(paths.JobsFile, CoreJsonContext.Default.ListCopyJob) ?? [];

    public void SaveJobs(List<CopyJob> jobs) => Save(paths.JobsFile, jobs, CoreJsonContext.Default.ListCopyJob);

    public List<Preset> LoadPresets() => Load(paths.PresetsFile, CoreJsonContext.Default.ListPreset) ?? [];

    public void SavePresets(List<Preset> presets) => Save(paths.PresetsFile, presets, CoreJsonContext.Default.ListPreset);

    public List<HistoryEntry> LoadHistory() => Load(paths.HistoryFile, CoreJsonContext.Default.ListHistoryEntry) ?? [];

    public void SaveHistory(List<HistoryEntry> history) => Save(paths.HistoryFile, history, CoreJsonContext.Default.ListHistoryEntry);

    public static string SerializeJob(CopyJob job) => JsonSerializer.Serialize(job, CoreJsonContext.Default.CopyJob);

    public static CopyJob? DeserializeJob(string json) => JsonSerializer.Deserialize(json, CoreJsonContext.Default.CopyJob);

    /// <summary>删除最旧的内部日志，只保留 <paramref name="keep"/> 个。</summary>
    public void PruneLogs(int keep)
    {
        try
        {
            if (!Directory.Exists(paths.LogDirectory))
            {
                return;
            }

            var old = new DirectoryInfo(paths.LogDirectory).GetFiles("*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(Math.Max(0, keep));
            foreach (var f in old)
            {
                f.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理失败不影响使用。
        }
    }

    private T? Load<T>(string file, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
        where T : class
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(file))
                {
                    return null;
                }

                using var fs = File.OpenRead(file);
                return JsonSerializer.Deserialize(fs, info);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // 文件损坏时保留副本，使用默认值。
                TryBackup(file);
                return null;
            }
        }
    }

    private void Save<T>(string file, T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var tmp = file + ".tmp";
            using (var fs = File.Create(tmp))
            {
                JsonSerializer.Serialize(fs, value, info);
            }

            File.Move(tmp, file, overwrite: true);
        }
    }

    private static void TryBackup(string file)
    {
        try
        {
            File.Copy(file, file + ".corrupt", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 忽略。
        }
    }
}
