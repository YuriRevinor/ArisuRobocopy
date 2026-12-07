using System.Globalization;
using System.Text.RegularExpressions;

namespace ArisuRobocopy.Core.Options;

public enum OptionAvailability
{
    /// <summary>可自由设置。</summary>
    Available,
    /// <summary>已被另一个启用的参数包含（如 /MIR 包含 /E）。</summary>
    Implied,
    /// <summary>与另一个已启用的参数冲突。</summary>
    Conflicted,
}

/// <param name="Cause">导致该状态的参数键。</param>
public readonly record struct OptionState(OptionAvailability Availability, string? Cause = null);

public enum IssueSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>校验问题。<see cref="Code"/> 由 UI 映射为本地化文本，<see cref="Args"/> 为格式化参数。</summary>
public sealed record ValidationIssue(IssueSeverity Severity, string Code, string? Key = null, params string[] Args);

public static partial class OptionRules
{
    public static OptionState GetState(RobocopyOptions options, string key)
    {
        foreach (var enabled in options.EnabledKeys())
        {
            var def = OptionCatalog.Get(enabled);
            if (def.Implies.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                return new OptionState(OptionAvailability.Implied, def.Key);
            }
        }

        var self = OptionCatalog.Get(key);
        foreach (var enabled in options.EnabledKeys())
        {
            if (string.Equals(enabled, key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var other = OptionCatalog.Get(enabled);
            if (self.Conflicts.Contains(other.Key, StringComparer.OrdinalIgnoreCase)
                || other.Conflicts.Contains(self.Key, StringComparer.OrdinalIgnoreCase))
            {
                return new OptionState(OptionAvailability.Conflicted, other.Key);
            }
        }

        return new OptionState(OptionAvailability.Available);
    }

    /// <summary>参数是否实际生效（自身启用或被其他参数包含）。</summary>
    public static bool IsEffective(RobocopyOptions options, string key) =>
        options.IsSet(key) || GetState(options, key).Availability == OptionAvailability.Implied;

    public static List<ValidationIssue> Validate(RobocopyOptions options)
    {
        var issues = new List<ValidationIssue>();
        var reported = new HashSet<(string, string)>();

        foreach (var key in options.EnabledKeys())
        {
            var def = OptionCatalog.Get(key);

            if (def.Kind == OptionKind.List)
            {
                continue;
            }

            var value = options.Get(key) ?? string.Empty;
            if (ValidateValue(def, value) is { } code)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Error, code, def.Key, def.Switch, value));
            }

            foreach (var other in options.EnabledKeys())
            {
                if (string.Equals(other, key, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var o = OptionCatalog.Get(other);
                var pair = string.CompareOrdinal(def.Key, o.Key) < 0 ? (def.Key, o.Key) : (o.Key, def.Key);
                if ((def.Conflicts.Contains(o.Key, StringComparer.OrdinalIgnoreCase)
                     || o.Conflicts.Contains(def.Key, StringComparer.OrdinalIgnoreCase))
                    && reported.Add(pair))
                {
                    issues.Add(new ValidationIssue(IssueSeverity.Error, "Val.Conflict", def.Key, def.Switch, o.Switch));
                }
            }

            if (def.Dangerous)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, "Warn.Dangerous", def.Key, def.Switch));
            }

            if (def.RequiresAdmin)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Info, "Warn.RequiresAdmin", def.Key, def.Switch));
            }

            if (def.LongRunning)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Info, "Warn.LongRunning", def.Key, def.Switch));
            }

            if (def.AffectsProgress)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Info, "Warn.AffectsProgress", def.Key, def.Switch));
            }

            if (def.ModifiesSystem)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, "Warn.ModifiesSystem", def.Key, def.Switch));
            }
        }

        if (options.Get("COPY") is { } copy && (copy.Contains('O', StringComparison.OrdinalIgnoreCase) || copy.Contains('U', StringComparison.OrdinalIgnoreCase)))
        {
            issues.Add(new ValidationIssue(IssueSeverity.Info, "Warn.RequiresAdmin", "COPY", "/COPY:" + copy));
        }

        return issues;
    }

    /// <summary>校验单个值，合法时返回 null，否则返回错误代码。</summary>
    public static string? ValidateValue(OptionDef def, string value)
    {
        value = value.Trim();
        switch (def.Kind)
        {
            case OptionKind.Flag:
                return null;

            case OptionKind.Int:
                return ValidateInt(def, value, required: true);

            case OptionKind.OptionalInt:
                return ValidateInt(def, value, required: false);

            case OptionKind.Size:
                return SizeRegex().IsMatch(value) ? null : "Val.InvalidSize";

            case OptionKind.OptionalSize:
                return value.Length == 0 || SizeRegex().IsMatch(value) ? null : "Val.InvalidSize";

            case OptionKind.AgeOrDate:
                return IsValidAgeOrDate(value) ? null : "Val.InvalidAgeDate";

            case OptionKind.Letters:
                if (value.Length == 0)
                {
                    // /A+: 与 /A-: 等允许为空没有意义；/COPY: 为空时 robocopy 会报错。
                    return "Val.InvalidLetters";
                }

                return value.All(c => def.AllowedChars!.Contains(char.ToUpperInvariant(c))) ? null : "Val.InvalidLetters";

            case OptionKind.TimeRange:
                return IsValidTimeRange(value) ? null : "Val.InvalidTimeRange";

            case OptionKind.FilePath:
                return value.Length == 0 ? "Val.EmptyPath" : (value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? "Val.InvalidPath" : null);

            case OptionKind.YesNo:
                return value.Length == 0 || value.Equals("Y", StringComparison.OrdinalIgnoreCase) || value.Equals("N", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : "Val.InvalidYesNo";

            default:
                return null;
        }
    }

    private static string? ValidateInt(OptionDef def, string value, bool required)
    {
        if (value.Length == 0)
        {
            return required ? "Val.InvalidInt" : null;
        }

        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return "Val.InvalidInt";
        }

        return n < def.Min || n > def.Max ? "Val.OutOfRange" : null;
    }

    private static bool IsValidAgeOrDate(string value)
    {
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return false;
        }

        if (n < 1900)
        {
            return true;
        }

        return value.Length == 8 && DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static bool IsValidTimeRange(string value)
    {
        var m = TimeRangeRegex().Match(value);
        if (!m.Success)
        {
            return false;
        }

        static bool Ok(string hhmm) => int.Parse(hhmm[..2], CultureInfo.InvariantCulture) <= 24 && int.Parse(hhmm[2..], CultureInfo.InvariantCulture) < 60;
        return Ok(m.Groups[1].Value) && Ok(m.Groups[2].Value) && m.Groups[1].Value != m.Groups[2].Value;
    }

    [GeneratedRegex(@"^\d+[KMGkmg]?$")]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"^(\d{4})-(\d{4})$")]
    private static partial Regex TimeRangeRegex();
}
