using ArisuRobocopy.Core.Jobs;

namespace ArisuRobocopy.App.Services;

/// <summary>
/// 当前正在编辑的任务（复制页与高级参数页共享）。<see cref="Job"/> 与其 Options 实例始终不变，
/// 载入其他任务时就地替换内容，绑定无需重建。
/// </summary>
public sealed class EditorService
{
    private readonly SettingsService _settings;

    public EditorService(SettingsService settings, JobLibrary library)
    {
        _settings = settings;
        var s = settings.Settings;
        if (s.Draft is not null)
        {
            CopyInto(s.Draft, Job);
        }
        else
        {
            Reset();
        }

        ApplyStartupPreset(library);
        Job.Options.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 设置了启动预设时，参数换成该预设的参数（路径等仍来自草稿），并让复制页选中它。
    /// 未设置或找不到该预设时保持草稿，即“最后使用”。
    /// </summary>
    private void ApplyStartupPreset(JobLibrary library)
    {
        var s = _settings.Settings;
        if (s.StartupPresetId is not { } id)
        {
            return;
        }

        var preset = library.BuiltInPresets.Concat(library.UserPresets).FirstOrDefault(p => p.Id == id);
        if (preset is null)
        {
            return;
        }

        Job.Options.ReplaceWith(preset.Options);
        Job.ExtraArgs = string.Empty;
        s.SelectedPresetId = id;
    }

    public CopyJob Job { get; } = new();

    /// <summary>任务被整体替换（新建、载入、导入）。</summary>
    public event EventHandler? Replaced;

    /// <summary>任何内容变化（含参数）。</summary>
    public event EventHandler? Changed;

    public void Load(CopyJob source, bool keepIdentity = true)
    {
        CopyInto(source, Job);
        if (!keepIdentity)
        {
            Job.Id = Guid.NewGuid();
        }

        Replaced?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Reset()
    {
        var s = _settings.Settings;
        var fresh = new CopyJob
        {
            IncludeSourceFolder = s.IncludeSourceFolderDefault,
            Options = s.CreateDefaultOptions(),
        };
        Load(fresh, keepIdentity: false);
    }

    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void SaveDraft()
    {
        _settings.Settings.Draft = Job.Clone();
        _settings.Save();
    }

    private static void CopyInto(CopyJob from, CopyJob to)
    {
        to.Id = from.Id;
        to.Name = from.Name;
        to.Sources = [.. from.Sources];
        to.Destination = from.Destination;
        to.IncludeSourceFolder = from.IncludeSourceFolder;
        to.TargetFolderName = from.TargetFolderName;
        to.FileFilters = [.. from.FileFilters];
        to.ExtraArgs = from.ExtraArgs;
        to.CreatedAt = from.CreatedAt;
        to.ModifiedAt = from.ModifiedAt;
        to.Options.ReplaceWith(from.Options);
    }
}
