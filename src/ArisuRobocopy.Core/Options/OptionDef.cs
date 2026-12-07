namespace ArisuRobocopy.Core.Options;

/// <summary>参数值的形态，决定 UI 控件、命令格式与校验方式。</summary>
public enum OptionKind
{
    /// <summary>开关，如 <c>/S</c>。</summary>
    Flag,
    /// <summary>必填整数，如 <c>/LEV:n</c>。</summary>
    Int,
    /// <summary>可选整数，如 <c>/MT[:n]</c>；值为空表示只写开关。</summary>
    OptionalInt,
    /// <summary>带 K/M/G 后缀的大小，如 <c>/IoRate:n[KMG]</c>。</summary>
    Size,
    /// <summary>可选的大小，如 <c>/LFSM[:n[KMG]]</c>。</summary>
    OptionalSize,
    /// <summary>天数（&lt;1900）或 YYYYMMDD 日期，如 <c>/MAXAGE:n</c>。</summary>
    AgeOrDate,
    /// <summary>字母集合，如 <c>/IA:RASH</c>、<c>/COPY:DAT</c>，允许的字母见 <see cref="OptionDef.AllowedChars"/>。</summary>
    Letters,
    /// <summary>时间段 hhmm-hhmm，如 <c>/RH:2200-0600</c>。</summary>
    TimeRange,
    /// <summary>多个名称/通配符，如 <c>/XF a b</c>。</summary>
    List,
    /// <summary>文件路径，如 <c>/LOG:file</c>。</summary>
    FilePath,
    /// <summary>Y/N 可选值，如 <c>/SPARSE[:Y/N]</c>。</summary>
    YesNo,
}

public enum OptionCategory
{
    Copy,
    Throttle,
    Selection,
    Retry,
    Logging,
}

/// <summary>一个 robocopy 参数的元数据。所有参数只在 <see cref="OptionCatalog"/> 声明一次。</summary>
public sealed record OptionDef
{
    public OptionDef(string key, OptionKind kind, OptionCategory category, string syntax)
    {
        Key = key;
        Kind = kind;
        Category = category;
        Syntax = syntax;
    }

    /// <summary>唯一键，同时也是开关名（不含斜杠），如 <c>MT</c>、<c>A+</c>、<c>LOG+</c>。</summary>
    public string Key { get; }

    public OptionKind Kind { get; }

    public OptionCategory Category { get; }

    /// <summary>robocopy 帮助中的语法，如 <c>/MT[:n]</c>。</summary>
    public string Syntax { get; }

    /// <summary>写入命令行的开关，如 <c>/MT</c>。</summary>
    public string Switch => "/" + Key;

    /// <summary>同组参数互斥，设置其中一个会自动清除其余。</summary>
    public string? ExclusiveGroup { get; init; }

    /// <summary>不能与之同时使用的参数键。</summary>
    public IReadOnlyList<string> Conflicts { get; init; } = [];

    /// <summary>启用本参数即包含的参数键（如 /MIR 包含 /E 与 /PURGE）。</summary>
    public IReadOnlyList<string> Implies { get; init; } = [];

    /// <summary>会删除或移动文件，执行前需要确认。</summary>
    public bool Dangerous { get; init; }

    /// <summary>通常需要管理员权限。</summary>
    public bool RequiresAdmin { get; init; }

    /// <summary><see cref="OptionKind.Letters"/> 允许的字母。</summary>
    public string? AllowedChars { get; init; }

    public long Min { get; init; }

    public long Max { get; init; } = long.MaxValue;

    /// <summary>robocopy 自身的默认值说明（仅展示用）。</summary>
    public string? RobocopyDefault { get; init; }

    /// <summary>启用后会影响 GUI 的实时进度显示。</summary>
    public bool AffectsProgress { get; init; }

    /// <summary>会让 robocopy 长时间不退出或等待（/MON、/MOT、/RH）。</summary>
    public bool LongRunning { get; init; }

    /// <summary>修改系统设置（/REG）。</summary>
    public bool ModifiesSystem { get; init; }
}
