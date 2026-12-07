using System.Collections.Frozen;

namespace ArisuRobocopy.Core.Options;

/// <summary>
/// robocopy 参数元数据表（依据 Windows 11 自带 robocopy 的 <c>/?</c>）。
/// 顺序即命令行中的输出顺序。<c>/JOB /SAVE /QUIT /NOSD /NODD /IF</c> 由 GUI 的任务与 .RCJ 导入导出功能代替，不在此表中。
/// </summary>
public static class OptionCatalog
{
    private const string AttrNoO = "RASHCNET";
    private const string Attr = "RASHCNETO";

    public static IReadOnlyList<OptionDef> All { get; } =
    [
        // ── 复制 ─────────────────────────────────────────
        new("S", OptionKind.Flag, OptionCategory.Copy, "/S") { ExclusiveGroup = "subdirs", Conflicts = ["MIR"] },
        new("E", OptionKind.Flag, OptionCategory.Copy, "/E") { ExclusiveGroup = "subdirs" },
        new("LEV", OptionKind.Int, OptionCategory.Copy, "/LEV:n") { Min = 1 },
        new("Z", OptionKind.Flag, OptionCategory.Copy, "/Z") { ExclusiveGroup = "restart" },
        new("B", OptionKind.Flag, OptionCategory.Copy, "/B") { ExclusiveGroup = "restart", RequiresAdmin = true },
        new("ZB", OptionKind.Flag, OptionCategory.Copy, "/ZB") { ExclusiveGroup = "restart", RequiresAdmin = true },
        new("J", OptionKind.Flag, OptionCategory.Copy, "/J"),
        new("EFSRAW", OptionKind.Flag, OptionCategory.Copy, "/EFSRAW") { RequiresAdmin = true },
        new("COPY", OptionKind.Letters, OptionCategory.Copy, "/COPY:copyflag[s]") { ExclusiveGroup = "copyinfo", AllowedChars = "DATSOUX", RobocopyDefault = "DAT" },
        new("SEC", OptionKind.Flag, OptionCategory.Copy, "/SEC") { ExclusiveGroup = "copyinfo" },
        new("COPYALL", OptionKind.Flag, OptionCategory.Copy, "/COPYALL") { ExclusiveGroup = "copyinfo", RequiresAdmin = true },
        new("NOCOPY", OptionKind.Flag, OptionCategory.Copy, "/NOCOPY") { ExclusiveGroup = "copyinfo" },
        new("SECFIX", OptionKind.Flag, OptionCategory.Copy, "/SECFIX") { RequiresAdmin = true },
        new("TIMFIX", OptionKind.Flag, OptionCategory.Copy, "/TIMFIX"),
        new("PURGE", OptionKind.Flag, OptionCategory.Copy, "/PURGE") { Dangerous = true },
        new("MIR", OptionKind.Flag, OptionCategory.Copy, "/MIR") { Dangerous = true, Implies = ["E", "PURGE"], Conflicts = ["S"] },
        new("MOV", OptionKind.Flag, OptionCategory.Copy, "/MOV") { ExclusiveGroup = "move", Dangerous = true },
        new("MOVE", OptionKind.Flag, OptionCategory.Copy, "/MOVE") { ExclusiveGroup = "move", Dangerous = true },
        new("A+", OptionKind.Letters, OptionCategory.Copy, "/A+:[RASHCNET]") { AllowedChars = AttrNoO },
        new("A-", OptionKind.Letters, OptionCategory.Copy, "/A-:[RASHCNETO]") { AllowedChars = Attr },
        new("CREATE", OptionKind.Flag, OptionCategory.Copy, "/CREATE"),
        new("FAT", OptionKind.Flag, OptionCategory.Copy, "/FAT"),
        new("256", OptionKind.Flag, OptionCategory.Copy, "/256"),
        new("MON", OptionKind.Int, OptionCategory.Copy, "/MON:n") { Min = 1, LongRunning = true },
        new("MOT", OptionKind.Int, OptionCategory.Copy, "/MOT:m") { Min = 1, LongRunning = true },
        new("RH", OptionKind.TimeRange, OptionCategory.Copy, "/RH:hhmm-hhmm") { LongRunning = true },
        new("PF", OptionKind.Flag, OptionCategory.Copy, "/PF"),
        new("IPG", OptionKind.Int, OptionCategory.Copy, "/IPG:n") { Min = 0, Conflicts = ["MT"] },
        new("SJ", OptionKind.Flag, OptionCategory.Copy, "/SJ"),
        new("SL", OptionKind.Flag, OptionCategory.Copy, "/SL"),
        new("MT", OptionKind.OptionalInt, OptionCategory.Copy, "/MT[:n]") { Min = 1, Max = 128, RobocopyDefault = "8", Conflicts = ["IPG", "EFSRAW", "LFSM"] },
        new("DCOPY", OptionKind.Letters, OptionCategory.Copy, "/DCOPY:copyflag[s]") { ExclusiveGroup = "dcopy", AllowedChars = "DATEX", RobocopyDefault = "DA" },
        new("NODCOPY", OptionKind.Flag, OptionCategory.Copy, "/NODCOPY") { ExclusiveGroup = "dcopy" },
        new("NOOFFLOAD", OptionKind.Flag, OptionCategory.Copy, "/NOOFFLOAD"),
        new("COMPRESS", OptionKind.Flag, OptionCategory.Copy, "/COMPRESS"),
        new("SPARSE", OptionKind.YesNo, OptionCategory.Copy, "/SPARSE[:Y/N]"),
        new("NOCLONE", OptionKind.Flag, OptionCategory.Copy, "/NOCLONE"),

        // ── 节流 ─────────────────────────────────────────
        new("IoMaxSize", OptionKind.Size, OptionCategory.Throttle, "/IoMaxSize:n[KMG]"),
        new("IoRate", OptionKind.Size, OptionCategory.Throttle, "/IoRate:n[KMG]"),
        new("Threshold", OptionKind.Size, OptionCategory.Throttle, "/Threshold:n[KMG]"),

        // ── 文件选择 ─────────────────────────────────────
        new("A", OptionKind.Flag, OptionCategory.Selection, "/A") { ExclusiveGroup = "archive" },
        new("M", OptionKind.Flag, OptionCategory.Selection, "/M") { ExclusiveGroup = "archive" },
        new("IA", OptionKind.Letters, OptionCategory.Selection, "/IA:[RASHCNETO]") { AllowedChars = Attr },
        new("XA", OptionKind.Letters, OptionCategory.Selection, "/XA:[RASHCNETO]") { AllowedChars = Attr },
        new("XF", OptionKind.List, OptionCategory.Selection, "/XF file [file]..."),
        new("XD", OptionKind.List, OptionCategory.Selection, "/XD dirs [dirs]..."),
        new("XC", OptionKind.Flag, OptionCategory.Selection, "/XC"),
        new("XN", OptionKind.Flag, OptionCategory.Selection, "/XN"),
        new("XO", OptionKind.Flag, OptionCategory.Selection, "/XO"),
        new("XX", OptionKind.Flag, OptionCategory.Selection, "/XX"),
        new("XL", OptionKind.Flag, OptionCategory.Selection, "/XL"),
        new("IS", OptionKind.Flag, OptionCategory.Selection, "/IS"),
        new("IT", OptionKind.Flag, OptionCategory.Selection, "/IT"),
        new("MAX", OptionKind.Int, OptionCategory.Selection, "/MAX:n") { Min = 0 },
        new("MIN", OptionKind.Int, OptionCategory.Selection, "/MIN:n") { Min = 0 },
        new("MAXAGE", OptionKind.AgeOrDate, OptionCategory.Selection, "/MAXAGE:n"),
        new("MINAGE", OptionKind.AgeOrDate, OptionCategory.Selection, "/MINAGE:n"),
        new("MAXLAD", OptionKind.AgeOrDate, OptionCategory.Selection, "/MAXLAD:n"),
        new("MINLAD", OptionKind.AgeOrDate, OptionCategory.Selection, "/MINLAD:n"),
        new("FFT", OptionKind.Flag, OptionCategory.Selection, "/FFT"),
        new("DST", OptionKind.Flag, OptionCategory.Selection, "/DST"),
        new("XJ", OptionKind.Flag, OptionCategory.Selection, "/XJ") { Implies = ["XJD", "XJF"] },
        new("XJD", OptionKind.Flag, OptionCategory.Selection, "/XJD"),
        new("XJF", OptionKind.Flag, OptionCategory.Selection, "/XJF"),
        new("IM", OptionKind.Flag, OptionCategory.Selection, "/IM"),

        // ── 重试 ─────────────────────────────────────────
        new("R", OptionKind.Int, OptionCategory.Retry, "/R:n") { Min = 0, RobocopyDefault = "1000000" },
        new("W", OptionKind.Int, OptionCategory.Retry, "/W:n") { Min = 0, RobocopyDefault = "30" },
        new("REG", OptionKind.Flag, OptionCategory.Retry, "/REG") { ModifiesSystem = true },
        new("TBD", OptionKind.Flag, OptionCategory.Retry, "/TBD"),
        new("LFSM", OptionKind.OptionalSize, OptionCategory.Retry, "/LFSM[:n[KMG]]") { Conflicts = ["MT", "EFSRAW"] },

        // ── 日志 ─────────────────────────────────────────
        new("L", OptionKind.Flag, OptionCategory.Logging, "/L"),
        new("X", OptionKind.Flag, OptionCategory.Logging, "/X"),
        new("V", OptionKind.Flag, OptionCategory.Logging, "/V"),
        new("TS", OptionKind.Flag, OptionCategory.Logging, "/TS"),
        new("FP", OptionKind.Flag, OptionCategory.Logging, "/FP"),
        new("BYTES", OptionKind.Flag, OptionCategory.Logging, "/BYTES"),
        new("NS", OptionKind.Flag, OptionCategory.Logging, "/NS") { AffectsProgress = true },
        new("NC", OptionKind.Flag, OptionCategory.Logging, "/NC"),
        new("NFL", OptionKind.Flag, OptionCategory.Logging, "/NFL") { AffectsProgress = true },
        new("NDL", OptionKind.Flag, OptionCategory.Logging, "/NDL"),
        new("NP", OptionKind.Flag, OptionCategory.Logging, "/NP") { AffectsProgress = true },
        new("ETA", OptionKind.Flag, OptionCategory.Logging, "/ETA"),
        new("LOG", OptionKind.FilePath, OptionCategory.Logging, "/LOG:file") { ExclusiveGroup = "log" },
        new("LOG+", OptionKind.FilePath, OptionCategory.Logging, "/LOG+:file") { ExclusiveGroup = "log" },
        new("UNILOG", OptionKind.FilePath, OptionCategory.Logging, "/UNILOG:file") { ExclusiveGroup = "log" },
        new("UNILOG+", OptionKind.FilePath, OptionCategory.Logging, "/UNILOG+:file") { ExclusiveGroup = "log" },
        new("TEE", OptionKind.Flag, OptionCategory.Logging, "/TEE"),
        new("NJH", OptionKind.Flag, OptionCategory.Logging, "/NJH"),
        new("NJS", OptionKind.Flag, OptionCategory.Logging, "/NJS"),
        new("UNICODE", OptionKind.Flag, OptionCategory.Logging, "/UNICODE"),
    ];

    private static readonly FrozenDictionary<string, OptionDef> ByKey =
        All.ToFrozenDictionary(o => o.Key, StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, int> Order =
        All.Select((o, i) => (o.Key, i)).ToFrozenDictionary(t => t.Key, t => t.i, StringComparer.OrdinalIgnoreCase);

    public static OptionDef? Find(string key) => ByKey.GetValueOrDefault(key);

    public static OptionDef Get(string key) =>
        ByKey.TryGetValue(key, out var def) ? def : throw new KeyNotFoundException($"未知参数：{key}");

    public static int IndexOf(string key) => Order.TryGetValue(key, out var i) ? i : int.MaxValue;

    /// <summary>同一互斥组内的参数键。</summary>
    public static IEnumerable<OptionDef> GroupMembers(string group) =>
        All.Where(o => string.Equals(o.ExclusiveGroup, group, StringComparison.Ordinal));

    /// <summary>
    /// 按开关文本查找参数，如 <c>/MT:8</c> → MT，<c>/LOG+:x</c> → LOG+。返回值部分（冒号后），无冒号时为 null。
    /// </summary>
    public static OptionDef? MatchSwitch(string token, out string? value)
    {
        value = null;
        if (token.Length < 2 || (token[0] != '/' && token[0] != '-'))
        {
            return null;
        }

        var body = token[1..];
        var colon = body.IndexOf(':');
        var name = colon >= 0 ? body[..colon] : body;
        if (colon >= 0)
        {
            value = body[(colon + 1)..];
        }

        return Find(name);
    }
}
