namespace ArisuRobocopy.Core.Command;

public static class PathUtil
{
    private const string QuoteTriggers = " \t&()[]{}^=;!'+,`~%";

    /// <summary>去引号、去首尾空白、统一分隔符，并去掉末尾分隔符（根目录除外）。</summary>
    public static string Normalize(string path)
    {
        var p = path.Trim().Trim('"').Trim().Replace('/', '\\');
        if (p.Length == 0)
        {
            return p;
        }

        // 单独的盘符 "D:" 视为 "D:\"。
        if (p.Length == 2 && p[1] == ':' && char.IsLetter(p[0]))
        {
            return char.ToUpperInvariant(p[0]) + ":\\";
        }

        if (IsDriveRoot(p))
        {
            return char.ToUpperInvariant(p[0]) + ":\\";
        }

        var trimmed = p.TrimEnd('\\');
        if (trimmed.Length == 2 && trimmed[1] == ':')
        {
            return char.ToUpperInvariant(trimmed[0]) + ":\\";
        }

        // UNC 前缀 "\\" 不能被裁掉。
        return trimmed.Length == 0 ? p : trimmed;
    }

    /// <summary>形如 <c>D:\</c> 的盘符根目录。</summary>
    public static bool IsDriveRoot(string path)
    {
        var p = path.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
        return p.Length == 2 && p[1] == ':' && char.IsLetter(p[0]);
    }

    /// <summary>形如 <c>\\server\share</c> 的共享根。</summary>
    public static bool IsUncShareRoot(string path)
    {
        var p = Normalize(path);
        if (!p.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = p[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2;
    }

    /// <summary>
    /// “包含源文件夹本身”时的默认子文件夹名：普通目录取末级名；共享根取共享名；
    /// 盘符根取卷标（无卷标时为盘符字母）。
    /// </summary>
    public static string GetDefaultFolderName(string source, Func<string, string?>? volumeLabel = null)
    {
        var p = Normalize(source);
        if (IsDriveRoot(p))
        {
            var label = volumeLabel?.Invoke(p);
            var name = string.IsNullOrWhiteSpace(label) ? p[..1] : label;
            return SanitizeFolderName(name);
        }

        var last = p.TrimEnd('\\');
        var idx = last.LastIndexOf('\\');
        return SanitizeFolderName(idx >= 0 ? last[(idx + 1)..] : last);
    }

    public static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var result = new string(chars).Trim().TrimEnd('.', ' ');
        return result.Length == 0 ? "_" : result;
    }

    /// <summary>
    /// 生成命令行中的路径参数。盘符根写成 <c>"D:\."</c>（避免 <c>\"</c> 被当作转义引号），
    /// 其他路径去掉末尾 <c>\</c>，包含空格或特殊字符时加引号。
    /// </summary>
    public static string QuotePath(string path)
    {
        var p = Normalize(path);
        if (IsDriveRoot(p))
        {
            return "\"" + p + ".\"";
        }

        return Quote(p);
    }

    /// <summary>需要时给参数加引号；值末尾的反斜杠会加倍以免转义闭合引号。</summary>
    public static string Quote(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        if (value.IndexOfAny(QuoteTriggers.ToCharArray()) < 0)
        {
            return value;
        }

        var trailing = value.Length - value.TrimEnd('\\').Length;
        return "\"" + value + new string('\\', trailing) + "\"";
    }

    /// <summary><paramref name="child"/> 是否与 <paramref name="parent"/> 相同或位于其内部。</summary>
    public static bool IsSameOrInside(string child, string parent)
    {
        var c = Full(child);
        var p = Full(parent);
        if (c.Equals(p, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = p.EndsWith('\\') ? p : p + "\\";
        return c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static bool AreSame(string a, string b) => Full(a).Equals(Full(b), StringComparison.OrdinalIgnoreCase);

    private static string Full(string path)
    {
        var n = Normalize(path);
        try
        {
            n = Path.GetFullPath(n);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // 保留原样比较。
        }

        return IsDriveRoot(n) ? n : n.TrimEnd('\\');
    }
}
