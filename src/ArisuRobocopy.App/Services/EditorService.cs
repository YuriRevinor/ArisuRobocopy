using ArisuRobocopy.Core.Jobs;

namespace ArisuRobocopy.App.Services;

/// <summary>
/// 当前正在编辑的任务（复制页与高级参数页共享）。<see cref="Job"/> 与其 Options 实例始终不变，
/// 载入其他任务时就地替换内容，绑定无需重建。
/// </summary>
public sealed class EditorService
{
    private readonly SettingsService _settings;

    public EditorService(SettingsService settings)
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

        Job.Options.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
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
