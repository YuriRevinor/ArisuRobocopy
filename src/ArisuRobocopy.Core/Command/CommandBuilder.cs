using System.Text;
using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Command;

/// <summary>参数模型 → robocopy 命令行。与 <see cref="CommandParser"/> 互为逆过程。</summary>
public static class CommandBuilder
{
    /// <summary>生成参数记号（已加好引号）：源、目标、文件过滤、参数（按目录表顺序），不含附加参数。</summary>
    public static List<string> BuildTokens(string source, string destination, IEnumerable<string> fileFilters, RobocopyOptions options)
    {
        var tokens = new List<string> { PathUtil.QuotePath(source), PathUtil.QuotePath(destination) };
        tokens.AddRange(fileFilters.Where(f => f.Trim().Length > 0).Select(f => PathUtil.Quote(f.Trim())));
        tokens.AddRange(BuildOptionTokens(options));
        return tokens;
    }

    public static List<string> BuildOptionTokens(RobocopyOptions options)
    {
        var tokens = new List<string>();
        foreach (var key in options.EnabledKeys())
        {
            if (OptionRules.GetState(options, key).Availability == OptionAvailability.Implied)
            {
                // 已被其他参数包含（如 /MIR 下的 /E），不重复输出。
                continue;
            }

            var def = OptionCatalog.Get(key);
            AppendOption(tokens, def, options);
        }

        return tokens;
    }

    public static void AppendOption(List<string> tokens, OptionDef def, RobocopyOptions options)
    {
        switch (def.Kind)
        {
            case OptionKind.List:
                var items = options.GetList(def.Key);
                if (items.Count == 0)
                {
                    return;
                }

                tokens.Add(def.Switch);
                tokens.AddRange(items.Select(i => PathUtil.Quote(TrimDirSeparator(i))));
                return;

            case OptionKind.Flag:
                tokens.Add(def.Switch);
                return;

            case OptionKind.FilePath:
                tokens.Add(def.Switch + ":" + PathUtil.Quote(PathUtil.Normalize(options.Get(def.Key) ?? string.Empty)));
                return;

            case OptionKind.Letters:
            case OptionKind.YesNo:
                {
                    var v = (options.Get(def.Key) ?? string.Empty).Trim().ToUpperInvariant();
                    tokens.Add(v.Length == 0 ? def.Switch : def.Switch + ":" + v);
                    return;
                }

            default:
                {
                    var v = (options.Get(def.Key) ?? string.Empty).Trim();
                    if (def.Kind == OptionKind.Size || def.Kind == OptionKind.OptionalSize)
                    {
                        v = v.ToUpperInvariant();
                    }

                    tokens.Add(v.Length == 0 ? def.Switch : def.Switch + ":" + v);
                    return;
                }
        }
    }

    public static string Join(IEnumerable<string> tokens, string? extraArgs = null)
    {
        var sb = new StringBuilder();
        foreach (var t in tokens)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(t);
        }

        if (!string.IsNullOrWhiteSpace(extraArgs))
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(extraArgs.Trim());
        }

        return sb.ToString();
    }

    private static string TrimDirSeparator(string item)
    {
        var t = item.Trim();
        return PathUtil.IsDriveRoot(t) ? PathUtil.Normalize(t) : t.TrimEnd('\\', '/');
    }
}
