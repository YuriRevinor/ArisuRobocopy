using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Command;

public sealed record JobPlan(IReadOnlyList<RobocopyInvocation> Invocations, IReadOnlyList<ValidationIssue> Issues)
{
    public bool HasErrors => Issues.Any(i => i.Severity == IssueSeverity.Error);

    public bool HasDangerous => Issues.Any(i => i.Code == "Warn.Dangerous");
}

/// <summary>把 <see cref="CopyJob"/> 展开为具体调用，并处理“包含源文件夹本身”。</summary>
public static class JobPlanner
{
    /// <summary>计算某个文件夹源的实际目标路径。</summary>
    public static string ResolveDestination(CopyJob job, string source, IFileSystemProbe probe)
    {
        var dest = PathUtil.Normalize(job.Destination);
        if (!job.IncludeSourceFolder)
        {
            return dest;
        }

        var name = job.Sources.Count == 1 && !string.IsNullOrWhiteSpace(job.TargetFolderName)
            ? PathUtil.SanitizeFolderName(job.TargetFolderName)
            : PathUtil.GetDefaultFolderName(source, probe.GetVolumeLabel);
        return Path.Combine(dest, name);
    }

    public static JobPlan Plan(CopyJob job, IFileSystemProbe? probe = null, bool checkExistence = true)
    {
        probe ??= FileSystemProbe.Instance;
        var issues = new List<ValidationIssue>();
        var invocations = new List<RobocopyInvocation>();

        var sources = job.Sources.Select(PathUtil.Normalize).Where(s => s.Length > 0).ToList();
        if (sources.Count == 0)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Error, "Val.NoSource"));
        }

        var destination = PathUtil.Normalize(job.Destination);
        if (destination.Length == 0)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Error, "Val.NoDestination"));
        }

        issues.AddRange(OptionRules.Validate(job.Options));

        if (destination.Length > 0)
        {
            var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in sources.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var isFile = checkExistence && probe.FileExists(source);
                if (checkExistence && !isFile && !probe.DirectoryExists(source))
                {
                    issues.Add(new ValidationIssue(IssueSeverity.Error, "Val.SourceMissing", null, source));
                    continue;
                }

                RobocopyInvocation inv;
                if (isFile)
                {
                    var dir = Path.GetDirectoryName(source) ?? source;
                    inv = new RobocopyInvocation(dir, destination, [Path.GetFileName(source)], job.Options, job.ExtraArgs) { IsSingleFile = true };
                }
                else
                {
                    var dest = ResolveDestination(job, source, probe);
                    if (PathUtil.AreSame(source, dest))
                    {
                        issues.Add(new ValidationIssue(IssueSeverity.Error, "Val.SameAsSource", null, source));
                        continue;
                    }

                    if (PathUtil.IsSameOrInside(dest, source))
                    {
                        issues.Add(new ValidationIssue(IssueSeverity.Error, "Val.DestInsideSource", null, dest, source));
                        continue;
                    }

                    inv = new RobocopyInvocation(source, dest, job.FileFilters, job.Options, job.ExtraArgs);
                }

                if (!isFile && targets.TryGetValue(inv.Destination, out var previous))
                {
                    issues.Add(new ValidationIssue(IssueSeverity.Warning, "Val.DuplicateTarget", null, inv.Destination, previous, source));
                }

                if (!isFile)
                {
                    targets[inv.Destination] = source;
                }

                invocations.Add(inv);
            }
        }

        if (!job.IncludeSourceFolder && destination.Length > 0
            && (OptionRules.IsEffective(job.Options, "PURGE")))
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, "Warn.PurgeWholeDestination", null, destination));
        }

        return new JobPlan(invocations, issues);
    }
}
