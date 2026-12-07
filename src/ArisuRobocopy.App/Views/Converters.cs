using System.Globalization;
using System.Windows;
using System.Windows.Data;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.App.ViewModels;
using ArisuRobocopy.Core.Jobs;

namespace ArisuRobocopy.App.Views;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var b = value switch
        {
            bool v => v,
            int i => i != 0,
            long l => l != 0,
            string s => s.Length > 0,
            null => false,
            _ => true,
        };
        return b ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility v && (v == Visibility.Visible) ^ Invert;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>以参数为前缀查找本地化文本，如 QueueStatus.Running → "Queue.Running"。</summary>
public sealed class LocKeyConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null ? string.Empty : Loc.T($"{parameter}{value}");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class JobDescriptionConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        CopyJob job when parameter as string == "route" => $"{string.Join("; ", job.Sources)}  →  {job.Destination}" + (job.IncludeSourceFolder ? "\\…" : string.Empty),
        CopyJob job => JobsViewModel.Describe(job),
        HistoryEntry h when parameter as string == "outcome" => HistoryViewModel.Outcome(h),
        HistoryEntry h when parameter as string == "stats" => Loc.F("History.Stats", h.FilesCopied, Loc.Bytes(h.BytesCopied), h.FilesFailed, Loc.Duration(h.EndedAt - h.StartedAt)),
        HistoryEntry h when parameter as string == "ok" => !h.Cancelled && Core.Execution.ExitCodes.IsSuccess(h.ExitCode),
        Core.Options.RobocopyOptions o => Core.Command.CommandBuilder.Join(Core.Command.CommandBuilder.BuildOptionTokens(o)),
        long bytes => Loc.Bytes(bytes),
        _ => string.Empty,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>常用选项下拉框的显示文本：参数为本地化键前缀，值为序号。</summary>
public sealed class IndexLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Loc.T($"{parameter}{value}");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
