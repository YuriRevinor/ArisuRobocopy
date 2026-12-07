using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Options;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ArisuRobocopy.App.Services;

public sealed class SettingsService(DataStore store)
{
    public AppSettings Settings { get; } = store.LoadSettings();

    public DataStore Store => store;

    public event EventHandler? Saved;

    /// <summary>内置预设的参数被保存或还原。</summary>
    public event EventHandler? PresetsChanged;

    public void Save()
    {
        store.SaveSettings(Settings);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>把参数保存到内置预设；与内置定义相同时视为还原。</summary>
    public void SaveBuiltInPreset(string id, RobocopyOptions options)
    {
        if (BuiltInPresets.SameAs(options, BuiltInPresets.Original(id)))
        {
            Settings.PresetOverrides.Remove(id);
        }
        else
        {
            Settings.PresetOverrides[id] = options.Clone();
        }

        Save();
        PresetsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>还原内置预设；<paramref name="id"/> 为 null 时还原全部。</summary>
    public void RestoreBuiltInPreset(string? id)
    {
        if (id is null)
        {
            Settings.PresetOverrides.Clear();
        }
        else
        {
            Settings.PresetOverrides.Remove(id);
        }

        Save();
        PresetsChanged?.Invoke(this, EventArgs.Empty);
    }
}

public sealed class AppThemeService
{
    private Window? _watched;

    public void Apply(string theme, Window? window)
    {
        if (_watched is not null)
        {
            SystemThemeWatcher.UnWatch(_watched);
            _watched = null;
        }

        switch (theme)
        {
            case "Light":
                ApplicationThemeManager.Apply(ApplicationTheme.Light, WindowBackdropType.Mica, true);
                break;
            case "Dark":
                ApplicationThemeManager.Apply(ApplicationTheme.Dark, WindowBackdropType.Mica, true);
                break;
            default:
                ApplicationThemeManager.Apply(
                    ApplicationThemeManager.GetSystemTheme() == SystemTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
                    WindowBackdropType.Mica,
                    true);
                if (window is not null)
                {
                    SystemThemeWatcher.Watch(window, WindowBackdropType.Mica, true);
                    _watched = window;
                }

                break;
        }
    }
}

/// <summary>已保存任务与预设。</summary>
public sealed class JobLibrary
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;

    public JobLibrary(DataStore store, SettingsService settings)
    {
        _store = store;
        _settings = settings;
        Jobs = new ObservableCollection<CopyJob>(store.LoadJobs().OrderByDescending(j => j.ModifiedAt));
        UserPresets = new ObservableCollection<Preset>(store.LoadPresets());
    }

    public ObservableCollection<CopyJob> Jobs { get; }

    public ObservableCollection<Preset> UserPresets { get; }

    public IReadOnlyList<Preset> BuiltInPresets => Core.Jobs.BuiltInPresets.Create(_settings.Settings.PresetOverrides);

    public void SaveJob(CopyJob job)
    {
        job.ModifiedAt = DateTime.Now;
        var existing = Jobs.FirstOrDefault(j => j.Id == job.Id);
        if (existing is not null)
        {
            Jobs.Remove(existing);
        }

        Jobs.Insert(0, job.Clone());
        _store.SaveJobs([.. Jobs]);
    }

    public void DeleteJob(CopyJob job)
    {
        Jobs.Remove(job);
        _store.SaveJobs([.. Jobs]);
    }

    public void SavePreset(Preset preset)
    {
        UserPresets.Add(preset);
        _store.SavePresets([.. UserPresets]);
    }

    /// <summary>用新参数覆盖用户预设。</summary>
    public void UpdatePreset(Preset preset, RobocopyOptions options)
    {
        var index = UserPresets.IndexOf(preset);
        if (index < 0)
        {
            return;
        }

        UserPresets[index] = new Preset { Id = preset.Id, Name = preset.Name, Options = options.Clone() };
        _store.SavePresets([.. UserPresets]);
    }

    public void DeletePreset(Preset preset)
    {
        UserPresets.Remove(preset);
        _store.SavePresets([.. UserPresets]);
    }
}

public sealed class HistoryService
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;

    public HistoryService(DataStore store, SettingsService settings)
    {
        _store = store;
        _settings = settings;
        Entries = new ObservableCollection<HistoryEntry>(store.LoadHistory().OrderByDescending(h => h.StartedAt));
    }

    public ObservableCollection<HistoryEntry> Entries { get; }

    public void Add(HistoryEntry entry)
    {
        Entries.Insert(0, entry);
        while (Entries.Count > Math.Max(1, _settings.Settings.HistoryLimit))
        {
            Entries.RemoveAt(Entries.Count - 1);
        }

        Save();
    }

    public void Remove(HistoryEntry entry)
    {
        Entries.Remove(entry);
        Save();
    }

    public void Clear()
    {
        Entries.Clear();
        Save();
    }

    private void Save() => _store.SaveHistory([.. Entries]);
}

public static class ShellHelper
{
    public static void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // 打不开时忽略。
        }
    }

    public static void OpenFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Open(path);
        }
        else if (File.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
    }

    public static bool IsElevated => Environment.IsPrivilegedProcess;

    public static bool RestartElevated()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // 用户在 UAC 中取消。
            return false;
        }
    }
}
