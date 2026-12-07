using System.Globalization;
using System.Text;
using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Command;

/// <summary>
/// robocopy 作业文件（.RCJ）读写。实测 robocopy 只按 ANSI 代码页读取作业文件（UTF-16/UTF-8 BOM 都不识别），
/// 因此写出时使用系统 ANSI 编码；无法表示的字符会通过 <see cref="TryWrite"/> 报告。
/// </summary>
public static class RcjSerializer
{
    static RcjSerializer() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static Encoding AnsiEncoding(bool throwOnLoss = false) =>
        Encoding.GetEncoding(
            CultureInfo.CurrentCulture.TextInfo.ANSICodePage,
            throwOnLoss ? EncoderFallback.ExceptionFallback : EncoderFallback.ReplacementFallback,
            DecoderFallback.ReplacementFallback);

    public static ParseResult Read(string path) => Parse(File.ReadAllText(path, AnsiEncoding()));

    public static ParseResult Parse(string content)
    {
        var job = new CopyJob { IncludeSourceFolder = false };
        var unknown = new List<string>();
        var issues = new List<ValidationIssue>();
        string? listKey = null;
        var listItems = new List<string>();

        void FlushList()
        {
            if (listKey is null)
            {
                return;
            }

            if (listKey == "IF")
            {
                job.FileFilters.AddRange(listItems);
            }
            else
            {
                job.Options.SetList(listKey, job.Options.GetList(listKey).Concat(listItems));
            }

            listKey = null;
            listItems.Clear();
        }

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var trimmed = line.TrimStart(' ', '\t');
            if (trimmed.Length == 0 || trimmed.StartsWith("::", StringComparison.Ordinal))
            {
                continue;
            }

            // 去掉行尾注释：开关与注释之间以制表符分隔。
            var tab = trimmed.IndexOf('\t');
            var token = (tab >= 0 ? trimmed[..tab] : trimmed).Trim();

            if (!token.StartsWith('/'))
            {
                if (listKey is not null)
                {
                    listItems.Add(token);
                }

                continue;
            }

            FlushList();

            if (token.StartsWith("/SD:", StringComparison.OrdinalIgnoreCase))
            {
                job.Sources.Add(PathUtil.Normalize(token[4..]));
                continue;
            }

            if (token.StartsWith("/DD:", StringComparison.OrdinalIgnoreCase))
            {
                job.Destination = PathUtil.Normalize(token[4..]);
                continue;
            }

            if (token.Equals("/IF", StringComparison.OrdinalIgnoreCase))
            {
                listKey = "IF";
                continue;
            }

            if (token.Equals("/NOSD", StringComparison.OrdinalIgnoreCase) || token.Equals("/NODD", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var def = OptionCatalog.MatchSwitch(token, out var value);
            if (def is null)
            {
                unknown.Add(token);
                continue;
            }

            if (def.Kind == OptionKind.List)
            {
                listKey = def.Key;
                if (!string.IsNullOrEmpty(value))
                {
                    listItems.Add(value);
                }

                continue;
            }

            if (def.Kind == OptionKind.Flag)
            {
                job.Options.Set(def.Key);
                continue;
            }

            var v = value ?? string.Empty;
            if (def.Kind == OptionKind.TimeRange)
            {
                v = NormalizeTimeRange(v);
            }

            if (OptionRules.ValidateValue(def, v) is { } code)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, code, def.Key, def.Switch, v));
                unknown.Add(token);
            }
            else
            {
                job.Options.Set(def.Key, v);
            }
        }

        FlushList();

        // robocopy 保存 /E 时会同时写出 /S；/E 已经覆盖 /S（互斥组中后者生效），这里无需处理。
        job.ExtraArgs = string.Join(' ', unknown);
        if (unknown.Count > 0)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Info, "Import.UnknownTokens", null, job.ExtraArgs));
        }

        return new ParseResult(job, unknown, issues);
    }

    public static string Serialize(RobocopyInvocation inv)
    {
        var sb = new StringBuilder();
        sb.Append("::\r\n:: Robocopy Job - Arisu Robocopy GUI\r\n::\r\n");
        sb.Append("\t/SD:").Append(PathUtil.Normalize(inv.Source)).Append(EnsureSep(inv.Source)).Append("\t:: Source Directory.\r\n");
        sb.Append("\t/DD:").Append(PathUtil.Normalize(inv.Destination)).Append(EnsureSep(inv.Destination)).Append("\t:: Destination Directory.\r\n");

        if (inv.FileFilters.Count > 0)
        {
            sb.Append("\t/IF\t\t:: Include Files matching these names\r\n");
            foreach (var f in inv.FileFilters)
            {
                sb.Append("\t\t").Append(f).Append("\r\n");
            }
        }

        foreach (var key in inv.Options.EnabledKeys())
        {
            if (OptionRules.GetState(inv.Options, key).Availability == OptionAvailability.Implied)
            {
                continue;
            }

            var def = OptionCatalog.Get(key);
            if (def.Kind == OptionKind.List)
            {
                sb.Append('\t').Append(def.Switch).Append("\t\t::\r\n");
                foreach (var item in inv.Options.GetList(key))
                {
                    sb.Append("\t\t").Append(item).Append("\r\n");
                }

                continue;
            }

            var value = inv.Options.Get(key) ?? string.Empty;
            sb.Append('\t').Append(def.Switch);
            if (value.Length > 0)
            {
                // 作业文件中的值不加引号（robocopy /SAVE 的写法）。
                sb.Append(':').Append(def.Kind == OptionKind.FilePath ? PathUtil.Normalize(value) : value.ToUpperInvariant());
            }

            sb.Append("\t\t::\r\n");
        }

        return sb.ToString();
    }

    /// <summary>写出作业文件；若有字符无法用 ANSI 表示则返回 false 且不写文件。</summary>
    public static bool TryWrite(string path, RobocopyInvocation inv)
    {
        var text = Serialize(inv);
        byte[] bytes;
        try
        {
            bytes = AnsiEncoding(throwOnLoss: true).GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            return false;
        }

        File.WriteAllBytes(path, bytes);
        return true;
    }

    private static string EnsureSep(string path) => PathUtil.IsDriveRoot(path) ? string.Empty : "\\";

    private static string NormalizeTimeRange(string v)
    {
        var parts = v.Split('-');
        return parts.Length == 2 && parts.All(p => p.Length is > 0 and <= 4 && p.All(char.IsDigit))
            ? parts[0].PadLeft(4, '0') + "-" + parts[1].PadLeft(4, '0')
            : v;
    }
}
