using System.Globalization;
using System.Windows;

namespace ArisuRobocopy.App.Services;

/// <summary>代码中取本地化文本。文本定义在 Resources/Strings.*.xaml。</summary>
public static class Loc
{
    public static string T(string key) => Application.Current?.TryFindResource(key) as string ?? key;

    public static string F(string key, params object?[] args)
    {
        var format = T(key);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, format, args);
        }
        catch (FormatException)
        {
            return format;
        }
    }

    public static string Bytes(long bytes)
    {
        if (bytes < 0)
        {
            return "—";
        }

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1)
        {
            v /= 1024;
            u++;
        }

        return u == 0 ? $"{bytes:N0} B" : $"{v:0.##} {units[u]}";
    }

    public static string Duration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
}

/// <summary>界面语言切换：替换合并字典中的字符串表。</summary>
public sealed class LocalizationService
{
    public const string Chinese = "zh-CN";
    public const string English = "en-US";

    public event EventHandler? LanguageChanged;

    public string Current { get; private set; } = Chinese;

    public static string Resolve(string? preference)
    {
        if (preference is Chinese or English)
        {
            return preference;
        }

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase) ? Chinese : English;
    }

    public void Apply(string? preference)
    {
        var lang = Resolve(preference);
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var replacement = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/ArisuRobocopy;component/Resources/Strings.{lang}.xaml", UriKind.Absolute),
        };

        var existing = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("/Resources/Strings.", StringComparison.OrdinalIgnoreCase) == true);
        if (existing is null)
        {
            dictionaries.Add(replacement);
        }
        else
        {
            dictionaries[dictionaries.IndexOf(existing)] = replacement;
        }

        var culture = new CultureInfo(lang);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Current = lang;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }
}
