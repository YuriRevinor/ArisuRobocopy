using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Jobs;

public sealed class AppSettings
{
    /// <summary>界面语言：空串跟随系统，或 <c>zh-CN</c>、<c>en-US</c>。</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>主题：System、Light、Dark。</summary>
    public string Theme { get; set; } = "System";

    public bool IncludeSourceFolderDefault { get; set; } = true;

    /// <summary>用户保存到内置预设的参数：内置预设 Id → 参数。没有记录的预设使用内置定义。</summary>
    public Dictionary<string, RobocopyOptions> PresetOverrides { get; set; } = [];

    /// <summary>复制页上次选中的预设 Id（内置或用户预设）；null 表示未选。</summary>
    public string? SelectedPresetId { get; set; }

    /// <summary>启动时使用的预设 Id；null 表示“最后使用”（载入上次退出时的参数）。</summary>
    public string? StartupPresetId { get; set; }

    /// <summary>新任务使用的参数副本，即“复制”预设当前的参数。</summary>
    public RobocopyOptions CreateDefaultOptions() => BuiltInPresets.Effective(BuiltInPresets.Copy, PresetOverrides);

    public bool PreScan { get; set; } = true;

    /// <summary>界面日志面板保留的最大行数（完整日志保存在文件中）。</summary>
    public int LogLineLimit { get; set; } = 50_000;

    public bool ConfirmDangerous { get; set; } = true;

    public bool NotifyOnComplete { get; set; } = true;

    /// <summary>保留的内部日志文件个数。</summary>
    public int KeepLogs { get; set; } = 100;

    public int HistoryLimit { get; set; } = 200;

    /// <summary>上次关闭时正在编辑的任务。</summary>
    public CopyJob? Draft { get; set; }

    public double WindowWidth { get; set; } = 1180;

    public double WindowHeight { get; set; } = 900;
}

public sealed class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    /// <summary>内置预设的本地化文本键；用户预设为 null。</summary>
    public string? NameKey { get; set; }

    public bool BuiltIn { get; set; }

    public RobocopyOptions Options { get; set; } = new();

    /// <summary>内置预设的参数已被用户覆盖（不写入文件）。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsModified { get; set; }
}

public static class BuiltInPresets
{
    public const string Copy = "builtin.copy";
    public const string Incremental = "builtin.incremental";
    public const string Mirror = "builtin.mirror";
    public const string Move = "builtin.move";
    public const string TreeOnly = "builtin.tree";

    /// <summary>内置预设共用的线程数（/MT:n）。</summary>
    public const int Threads = 8;

    /// <summary>内置预设共用的重试次数（robocopy 自身默认 100 万次，过大）。</summary>
    public const int Retries = 3;

    /// <summary>内置预设共用的重试间隔秒数（robocopy 自身默认 30 秒）。</summary>
    public const int Wait = 5;

    private static readonly (string Id, string Key, Action<RobocopyOptions> Setup)[] Definitions =
    [
        (Copy, "Preset.Copy", o => o.Set("E")),
        (Incremental, "Preset.Incremental", o =>
        {
            o.Set("E");
            o.Set("XO");
        }),
        (Mirror, "Preset.Mirror", o => o.Set("MIR")),
        (Move, "Preset.Move", o =>
        {
            o.Set("E");
            o.Set("MOVE");
        }),
        (TreeOnly, "Preset.TreeOnly", o =>
        {
            o.Set("E");
            o.SetList("XF", ["*"]);
        }),
    ];

    public static bool IsBuiltIn(string id) => Definitions.Any(d => d.Id == id);

    /// <summary>生效的内置预设：有覆盖记录的用覆盖参数，否则用内置定义。</summary>
    public static IReadOnlyList<Preset> Create(IReadOnlyDictionary<string, RobocopyOptions>? overrides = null) =>
        [.. Definitions.Select(d =>
        {
            var modified = overrides is not null && overrides.ContainsKey(d.Id);
            return new Preset
            {
                Id = d.Id,
                NameKey = d.Key,
                BuiltIn = true,
                IsModified = modified,
                Options = modified ? overrides![d.Id].Clone() : Original(d.Id),
            };
        })];

    /// <summary>内置预设的原始定义（用于还原）。</summary>
    public static RobocopyOptions Original(string id)
    {
        var def = Definitions.First(d => d.Id == id);
        var o = Defaults(Retries, Wait);
        o.Unset("E");
        def.Setup(o);
        o.Set("MT", Threads.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return o;
    }

    /// <summary>某个内置预设当前生效的参数副本。</summary>
    public static RobocopyOptions Effective(string id, IReadOnlyDictionary<string, RobocopyOptions>? overrides) =>
        overrides is not null && overrides.TryGetValue(id, out var o) ? o.Clone() : Original(id);

    /// <summary>两组参数生成的命令行是否相同。</summary>
    public static bool SameAs(RobocopyOptions a, RobocopyOptions b) =>
        Command.CommandBuilder.BuildOptionTokens(a).SequenceEqual(Command.CommandBuilder.BuildOptionTokens(b), StringComparer.OrdinalIgnoreCase);

    /// <summary>基础参数：/E 与指定的重试设置，不含多线程。</summary>
    public static RobocopyOptions Defaults(int retries, int wait)
    {
        var o = new RobocopyOptions();
        o.Set("E");
        o.Set("R", retries.ToString(System.Globalization.CultureInfo.InvariantCulture));
        o.Set("W", wait.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return o;
    }
}

public sealed class HistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string JobName { get; set; } = string.Empty;

    public CopyJob Job { get; set; } = new();

    public DateTime StartedAt { get; set; }

    public DateTime EndedAt { get; set; }

    /// <summary>合并后的退出码，取消时为 -1。</summary>
    public int ExitCode { get; set; }

    public bool Cancelled { get; set; }

    public bool Simulated { get; set; }

    public long FilesCopied { get; set; }

    public long FilesSkipped { get; set; }

    public long FilesFailed { get; set; }

    public long Extras { get; set; }

    public long BytesCopied { get; set; }

    public List<string> Commands { get; set; } = [];

    public List<string> LogPaths { get; set; } = [];
}
