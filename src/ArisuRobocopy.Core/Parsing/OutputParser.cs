using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ArisuRobocopy.Core.Parsing;

/// <summary>
/// robocopy 日志的流式解析器。按结构而非文字识别：文件/目录行以制表符分列；
/// 百分比以 <c>\r</c> 分隔；错误行为 “时间 标签 代码 (0x...) 动作 路径”；摘要表的数字列位置固定。
/// 分类文字只用于着色，已内置中英文，未知文字归为 <see cref="FileClass.Unknown"/>。
/// </summary>
public sealed partial class OutputParser(IOutputSink sink)
{
    private static readonly Dictionary<string, FileClass> ClassMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["New File"] = FileClass.NewFile,
        ["Newer"] = FileClass.Newer,
        ["Older"] = FileClass.Older,
        ["Changed"] = FileClass.Changed,
        ["same"] = FileClass.Same,
        ["Tweaked"] = FileClass.Tweaked,
        ["Modified"] = FileClass.Modified,
        ["lonely"] = FileClass.Lonely,
        ["*EXTRA File"] = FileClass.ExtraFile,
        ["*MISMATCH"] = FileClass.Mismatch,
        ["New Dir"] = FileClass.NewDir,
        ["*EXTRA Dir"] = FileClass.ExtraDir,
        ["新文件"] = FileClass.NewFile,
        ["较新的"] = FileClass.Newer,
        ["较旧的"] = FileClass.Older,
        ["已更改的"] = FileClass.Changed,
        ["相同"] = FileClass.Same,
        ["*多余文件"] = FileClass.ExtraFile,
        ["*不匹配"] = FileClass.Mismatch,
        ["新目录"] = FileClass.NewDir,
        ["*多余目录"] = FileClass.ExtraDir,
    };

    private readonly StringBuilder _segment = new();
    private RobocopyError? _lastError;
    private bool _expectErrorDetail;
    private bool _afterDashes;
    private int _summaryRow = -1;
    private SummaryRow _dirs;
    private SummaryRow _files;

    /// <summary>送入一段文本（可在任意位置截断）。</summary>
    public void Feed(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (c is '\r' or '\n')
            {
                FlushSegment();
            }
            else
            {
                _segment.Append(c);
            }
        }
    }

    /// <summary>输入结束，处理残留文本。</summary>
    public void Complete() => FlushSegment();

    private void FlushSegment()
    {
        if (_segment.Length == 0)
        {
            return;
        }

        var seg = _segment.ToString();
        _segment.Clear();
        ParseSegment(seg);
    }

    internal void ParseSegment(string seg)
    {
        if (string.IsNullOrWhiteSpace(seg))
        {
            return;
        }

        // 单文件百分比，如 "  3.3%"、"100%  "。
        var pm = PercentRegex().Match(seg);
        if (pm.Success)
        {
            sink.OnFileProgress(double.Parse(pm.Groups[1].Value, CultureInfo.InvariantCulture));
            return;
        }

        if (seg[0] == '\t')
        {
            _expectErrorDetail = false;
            ParseTabbed(seg);
            return;
        }

        var trimmed = seg.Trim();

        if (DashRegex().IsMatch(trimmed))
        {
            _afterDashes = true;
            _summaryRow = -1;
            sink.OnLine(new LogLine(LogKind.Info, trimmed));
            return;
        }

        var em = ErrorRegex().Match(trimmed);
        if (em.Success)
        {
            var error = new RobocopyError
            {
                Time = DateTime.TryParseExact(em.Groups[1].Value, "yyyy/MM/dd H:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.Now,
                Code = int.Parse(em.Groups[2].Value, CultureInfo.InvariantCulture),
                Action = SplitActionPath(em.Groups[4].Value, out var path),
                Path = path,
            };

            if (_lastError is not null && _lastError.Code == error.Code && _lastError.Path.Equals(error.Path, StringComparison.OrdinalIgnoreCase))
            {
                _lastError.Attempts++;
            }
            else
            {
                _lastError = error;
                sink.OnError(error);
            }

            _expectErrorDetail = true;
            sink.OnLine(new LogLine(LogKind.Error, trimmed));
            return;
        }

        if (_expectErrorDetail && _lastError is not null)
        {
            _expectErrorDetail = false;
            if (_lastError.Message.Length == 0)
            {
                _lastError.Message = trimmed;
            }

            sink.OnLine(new LogLine(LogKind.ErrorDetail, trimmed));
            return;
        }

        if (_afterDashes)
        {
            _afterDashes = false;
            if (!trimmed.Contains(':') && trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 6)
            {
                _summaryRow = 0;
                sink.OnLine(new LogLine(LogKind.Summary, seg.TrimEnd()));
                return;
            }
        }

        if (_summaryRow >= 0)
        {
            ParseSummaryRow(seg);
            return;
        }

        sink.OnLine(new LogLine(LooksLikeError(trimmed) ? LogKind.Error : LogKind.Info, seg.TrimEnd()));
    }

    private void ParseTabbed(string seg)
    {
        var parts = seg.Split('\t');
        var name = parts[^1];

        // 目录行："\t<分类> <文件数>\t<完整路径>\"
        if (parts.Length == 3 && name.EndsWith('\\'))
        {
            var head = parts[1].Trim();
            var cls = ClassifyDir(StripTrailingNumber(head));
            sink.OnDirectory(name, cls);
            sink.OnLine(new LogLine(LogKind.Dir, seg.TrimStart('\t'), cls));
            return;
        }

        if (parts.Length >= 3)
        {
            // 文件行："\t<分类>\t\t<大小>[ 时间戳]\t<名称>"
            var size = -1L;
            string? classText = null;
            for (var i = 1; i < parts.Length - 1; i++)
            {
                var p = parts[i].Trim();
                if (p.Length == 0)
                {
                    continue;
                }

                if (size < 0 && TryParseSizeField(p, out var s))
                {
                    size = s;
                }
                else
                {
                    classText ??= p;
                }
            }

            var cls = Classify(classText);
            sink.OnFile(name, cls, size);
            sink.OnLine(new LogLine(LogKind.File, seg.TrimStart('\t'), cls));
            return;
        }

        sink.OnLine(new LogLine(LogKind.Info, seg.Trim()));
    }

    private void ParseSummaryRow(string seg)
    {
        var colon = seg.IndexOf(':');
        if (colon < 0)
        {
            _summaryRow = -1;
            sink.OnLine(new LogLine(LogKind.Info, seg.TrimEnd()));
            return;
        }

        sink.OnLine(new LogLine(LogKind.Summary, seg.TrimEnd()));
        var values = ParseSizeList(seg[(colon + 1)..]);
        switch (_summaryRow)
        {
            case 0:
                _dirs = ToRow(values);
                break;
            case 1:
                _files = ToRow(values);
                break;
            case 2:
                sink.OnSummary(new RobocopySummary(_dirs, _files, ToRow(values)));
                break;
        }

        _summaryRow = _summaryRow >= 3 ? -1 : _summaryRow + 1;
    }

    private static SummaryRow ToRow(List<long> v) =>
        v.Count >= 6 ? new SummaryRow(v[0], v[1], v[2], v[3], v[4], v[5]) : default;

    /// <summary>解析 "  53  28  6" 或 "1.20 m  0  64.0 k" 这样的数列。</summary>
    internal static List<long> ParseSizeList(string text)
    {
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new List<long>(6);
        for (var i = 0; i < tokens.Length; i++)
        {
            var t = tokens[i];
            if (i + 1 < tokens.Length && tokens[i + 1].Length == 1 && "kmgtKMGT".Contains(tokens[i + 1][0]))
            {
                t += " " + tokens[++i];
            }

            if (TryParseSizeField(t, out var n))
            {
                result.Add(n);
            }
        }

        return result;
    }

    /// <summary>解析大小字段："31457280"、"64.0 m"、"1.5 g"；带时间戳时只取第一部分。</summary>
    internal static bool TryParseSizeField(string field, out long size)
    {
        size = -1;
        var m = SizeRegex().Match(field);
        if (!m.Success)
        {
            return false;
        }

        var number = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var mult = m.Groups[2].Value.ToLowerInvariant() switch
        {
            "k" => 1024d,
            "m" => 1024d * 1024,
            "g" => 1024d * 1024 * 1024,
            "t" => 1024d * 1024 * 1024 * 1024,
            _ => 1d,
        };
        size = (long)Math.Round(number * mult);
        return true;
    }

    private static FileClass Classify(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return FileClass.Unknown;
        }

        if (ClassMap.TryGetValue(text, out var cls))
        {
            return cls;
        }

        return text.StartsWith('*') ? FileClass.ExtraFile : FileClass.Unknown;
    }

    private static FileClass ClassifyDir(string text)
    {
        if (text.Length == 0)
        {
            return FileClass.ExistingDir;
        }

        if (ClassMap.TryGetValue(text, out var cls))
        {
            return cls;
        }

        return text.StartsWith('*') ? FileClass.ExtraDir : FileClass.NewDir;
    }

    private static string StripTrailingNumber(string text)
    {
        var m = TrailingNumberRegex().Match(text);
        return m.Success ? text[..m.Index].Trim() : text;
    }

    /// <summary>错误行的 “动作 路径” 部分：路径从盘符或 UNC 前缀开始。</summary>
    private static string SplitActionPath(string text, out string path)
    {
        var m = PathStartRegex().Match(text);
        if (m.Success)
        {
            path = text[m.Index..].Trim();
            return text[..m.Index].Trim();
        }

        path = string.Empty;
        return text.Trim();
    }

    private static bool LooksLikeError(string text) =>
        text.StartsWith("ERROR", StringComparison.Ordinal) || text.StartsWith("错误", StringComparison.Ordinal);

    [GeneratedRegex(@"^\s*(\d{1,3}(?:\.\d+)?)%\s*$")]
    private static partial Regex PercentRegex();

    [GeneratedRegex(@"^-{20,}$")]
    private static partial Regex DashRegex();

    [GeneratedRegex(@"^(\d{4}/\d{2}/\d{2} \d{1,2}:\d{2}:\d{2}) \S+ (\d+) \((0x[0-9A-Fa-f]+)\) (.*)$")]
    private static partial Regex ErrorRegex();

    [GeneratedRegex(@"^(\d+(?:\.\d+)?)(?: ([kmgtKMGT]))?(?:\s|$)")]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"(?:^|\s+)-?\d+$")]
    private static partial Regex TrailingNumberRegex();

    [GeneratedRegex(@"(?:[A-Za-z]:\\|\\\\)")]
    private static partial Regex PathStartRegex();
}
