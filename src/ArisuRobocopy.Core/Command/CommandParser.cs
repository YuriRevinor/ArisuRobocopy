using System.Text;
using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Command;

public sealed record ParseResult(CopyJob Job, IReadOnlyList<string> UnknownTokens, IReadOnlyList<ValidationIssue> Issues);

/// <summary>robocopy 命令行 → 参数模型。导入的命令保持原版语义，即“包含源文件夹本身”为关闭。</summary>
public static class CommandParser
{
    public static ParseResult Parse(string commandLine)
    {
        var tokens = Tokenize(commandLine);
        var issues = new List<ValidationIssue>();
        var unknown = new List<string>();
        var job = new CopyJob { IncludeSourceFolder = false };

        var i = 0;
        if (tokens.Count > 0 && IsRobocopyExe(tokens[0]))
        {
            i = 1;
        }

        var positional = 0;
        for (; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (!IsSwitch(token))
            {
                switch (positional++)
                {
                    case 0:
                        job.Sources.Add(PathUtil.Normalize(token));
                        break;
                    case 1:
                        job.Destination = PathUtil.Normalize(token);
                        break;
                    default:
                        job.FileFilters.Add(token);
                        break;
                }

                continue;
            }

            var def = OptionCatalog.MatchSwitch(token, out var value);
            if (def is null)
            {
                unknown.Add(QuoteIfNeeded(token));
                continue;
            }

            switch (def.Kind)
            {
                case OptionKind.List:
                    var items = new List<string>(job.Options.GetList(def.Key));
                    if (!string.IsNullOrEmpty(value))
                    {
                        items.Add(value);
                    }

                    while (i + 1 < tokens.Count && !IsSwitch(tokens[i + 1]))
                    {
                        items.Add(tokens[++i]);
                    }

                    job.Options.SetList(def.Key, items);
                    break;

                case OptionKind.Flag:
                    if (value is not null)
                    {
                        unknown.Add(QuoteIfNeeded(token));
                    }
                    else
                    {
                        job.Options.Set(def.Key);
                    }

                    break;

                default:
                    var v = value ?? string.Empty;
                    if (OptionRules.ValidateValue(def, v) is { } code)
                    {
                        issues.Add(new ValidationIssue(IssueSeverity.Warning, code, def.Key, def.Switch, v));
                        unknown.Add(QuoteIfNeeded(token));
                    }
                    else
                    {
                        job.Options.Set(def.Key, v);
                    }

                    break;
            }
        }

        if (job.FileFilters.Count == 1 && job.FileFilters[0] == "*.*")
        {
            job.FileFilters.Clear();
        }

        job.ExtraArgs = string.Join(' ', unknown);
        if (unknown.Count > 0)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Info, "Import.UnknownTokens", null, job.ExtraArgs));
        }

        return new ParseResult(job, unknown, issues);
    }

    /// <summary>按 Windows 命令行规则（CommandLineToArgvW）拆分。</summary>
    public static List<string> Tokenize(string commandLine)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        var hasToken = false;
        var s = commandLine.Trim();

        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\\')
            {
                var start = i;
                while (i < s.Length && s[i] == '\\')
                {
                    i++;
                }

                var count = i - start;
                if (i < s.Length && s[i] == '"')
                {
                    sb.Append('\\', count / 2);
                    if (count % 2 == 1)
                    {
                        sb.Append('"');
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else
                {
                    sb.Append('\\', count);
                    i--;
                }

                hasToken = true;
                continue;
            }

            if (c == '"')
            {
                if (inQuotes && i + 1 < s.Length && s[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }

                hasToken = true;
                continue;
            }

            if (!inQuotes && char.IsWhiteSpace(c))
            {
                if (hasToken)
                {
                    result.Add(sb.ToString());
                    sb.Clear();
                    hasToken = false;
                }

                continue;
            }

            sb.Append(c);
            hasToken = true;
        }

        if (hasToken)
        {
            result.Add(sb.ToString());
        }

        return result;
    }

    private static bool IsSwitch(string token) => token.Length > 1 && token[0] == '/';

    private static bool IsRobocopyExe(string token)
    {
        var name = Path.GetFileName(token.Replace('/', '\\'));
        return name.Equals("robocopy", StringComparison.OrdinalIgnoreCase)
               || name.Equals("robocopy.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static string QuoteIfNeeded(string token) =>
        token.Any(char.IsWhiteSpace) ? "\"" + token + "\"" : token;
}
