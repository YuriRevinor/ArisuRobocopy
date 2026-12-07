using ArisuRobocopy.Core.Command;
using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Tests;

public class PathUtilTests
{
    [Theory]
    [InlineData(@"D:\Photos\", @"D:\Photos")]
    [InlineData(@"""D:\Photos""", @"D:\Photos")]
    [InlineData(@"d:", @"D:\")]
    [InlineData(@"d:\", @"D:\")]
    [InlineData(@"D:/a/b/", @"D:\a\b")]
    [InlineData(@"\\NAS\share\", @"\\NAS\share")]
    public void Normalize(string input, string expected) => Assert.Equal(expected, PathUtil.Normalize(input));

    [Theory]
    [InlineData(@"D:\", @"""D:\.""")]
    [InlineData(@"D:\Photos\", @"D:\Photos")]
    [InlineData(@"D:\My Photos\", @"""D:\My Photos""")]
    [InlineData(@"\\NAS\share\a b", @"""\\NAS\share\a b""")]
    public void QuotePath(string input, string expected) => Assert.Equal(expected, PathUtil.QuotePath(input));

    [Fact]
    public void Quote_doubles_trailing_backslash_inside_quotes() =>
        Assert.Equal(@"""a b\\""", PathUtil.Quote(@"a b\"));

    [Theory]
    [InlineData(@"D:\Photos", "Photos")]
    [InlineData(@"D:\Photos\", "Photos")]
    [InlineData(@"\\NAS\share", "share")]
    [InlineData(@"\\NAS\share\docs", "docs")]
    [InlineData(@"D:\", "Data")]
    [InlineData(@"E:\", "E")]
    public void DefaultFolderName(string source, string expected) =>
        Assert.Equal(expected, PathUtil.GetDefaultFolderName(source, root => root.StartsWith('D') ? "Data" : null));

    [Fact]
    public void DefaultFolderName_sanitizes_label() =>
        Assert.Equal("a_b", PathUtil.GetDefaultFolderName(@"F:\", _ => "a:b"));

    [Theory]
    [InlineData(@"D:\A\B", @"D:\A", true)]
    [InlineData(@"D:\A", @"D:\A\", true)]
    [InlineData(@"D:\AB", @"D:\A", false)]
    [InlineData(@"D:\a\b", @"d:\A", true)]
    [InlineData(@"E:\A", @"D:\A", false)]
    [InlineData(@"D:\X", @"D:\", true)]
    public void IsSameOrInside(string child, string parent, bool expected) =>
        Assert.Equal(expected, PathUtil.IsSameOrInside(child, parent));
}

public class OptionRulesTests
{
    [Fact]
    public void Exclusive_group_clears_peers()
    {
        var o = new RobocopyOptions();
        o.Set("S");
        o.Set("E");
        Assert.False(o.IsSet("S"));
        Assert.True(o.IsSet("E"));

        o.Set("Z");
        o.Set("ZB");
        Assert.False(o.IsSet("Z"));
        Assert.True(o.IsSet("ZB"));
    }

    [Fact]
    public void Mir_implies_E_and_Purge()
    {
        var o = new RobocopyOptions();
        o.Set("MIR");
        Assert.Equal(OptionAvailability.Implied, OptionRules.GetState(o, "E").Availability);
        Assert.Equal(OptionAvailability.Implied, OptionRules.GetState(o, "PURGE").Availability);
        Assert.Equal(OptionAvailability.Conflicted, OptionRules.GetState(o, "S").Availability);
        Assert.True(OptionRules.IsEffective(o, "PURGE"));
    }

    [Fact]
    public void Mt_conflicts_with_ipg()
    {
        var o = new RobocopyOptions();
        o.Set("MT", "16");
        var state = OptionRules.GetState(o, "IPG");
        Assert.Equal(OptionAvailability.Conflicted, state.Availability);
        Assert.Equal("MT", state.Cause);

        o.Set("IPG", "10");
        var issues = OptionRules.Validate(o);
        Assert.Single(issues, i => i.Code == "Val.Conflict");
    }

    [Theory]
    [InlineData("MT", "", null)]
    [InlineData("MT", "128", null)]
    [InlineData("MT", "129", "Val.OutOfRange")]
    [InlineData("MT", "abc", "Val.InvalidInt")]
    [InlineData("LEV", "", "Val.InvalidInt")]
    [InlineData("IoRate", "10M", null)]
    [InlineData("IoRate", "10X", "Val.InvalidSize")]
    [InlineData("LFSM", "", null)]
    [InlineData("MAXAGE", "30", null)]
    [InlineData("MAXAGE", "20240131", null)]
    [InlineData("MAXAGE", "20241331", "Val.InvalidAgeDate")]
    [InlineData("COPY", "dat", null)]
    [InlineData("COPY", "DATZ", "Val.InvalidLetters")]
    [InlineData("A+", "RH", null)]
    [InlineData("A+", "O", "Val.InvalidLetters")]
    [InlineData("RH", "2200-0600", null)]
    [InlineData("RH", "2200-2200", "Val.InvalidTimeRange")]
    [InlineData("RH", "22-06", "Val.InvalidTimeRange")]
    [InlineData("SPARSE", "Y", null)]
    [InlineData("SPARSE", "X", "Val.InvalidYesNo")]
    [InlineData("LOG", "", "Val.EmptyPath")]
    public void Value_validation(string key, string value, string? expected) =>
        Assert.Equal(expected, OptionRules.ValidateValue(OptionCatalog.Get(key), value));

    [Fact]
    public void Catalog_keys_are_unique_and_complete()
    {
        var keys = OptionCatalog.All.Select(o => o.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.True(keys.Count >= 85, $"参数数量 {keys.Count}");
        foreach (var def in OptionCatalog.All)
        {
            foreach (var k in def.Conflicts.Concat(def.Implies))
            {
                Assert.NotNull(OptionCatalog.Find(k));
            }
        }
    }
}

public class CommandBuilderTests
{
    [Fact]
    public void Builds_in_catalog_order_and_skips_implied()
    {
        var o = new RobocopyOptions();
        o.Set("R", "3");
        o.Set("MT", "8");
        o.Set("MIR");
        o.Set("E");
        o.SetList("XF", ["*.tmp", "a b.txt"]);
        var cmd = CommandBuilder.Join(CommandBuilder.BuildTokens(@"D:\src", @"E:\dst dir\", ["*.jpg"], o));
        Assert.Equal(@"D:\src ""E:\dst dir"" *.jpg /MIR /MT:8 /XF *.tmp ""a b.txt"" /R:3", cmd);
    }

    [Fact]
    public void Formats_values()
    {
        var o = new RobocopyOptions();
        o.Set("COPY", "dats");
        o.Set("MT");
        o.Set("IoRate", "10m");
        o.Set("LOG+", @"C:\log dir\a.log");
        o.Set("SPARSE", "y");
        var cmd = CommandBuilder.Join(CommandBuilder.BuildOptionTokens(o));
        Assert.Equal(@"/COPY:DATS /MT /SPARSE:Y /IoRate:10M /LOG+:""C:\log dir\a.log""", cmd);
    }

    [Fact]
    public void Drive_root_source()
    {
        var cmd = CommandBuilder.Join(CommandBuilder.BuildTokens(@"D:\", @"E:\Backup\D", [], new RobocopyOptions()));
        Assert.Equal(@"""D:\."" E:\Backup\D", cmd);
    }
}

public class CommandParserTests
{
    [Fact]
    public void Tokenize_follows_windows_rules()
    {
        Assert.Equal(["a", "b c", @"D:\x\", "q\"q"], CommandParser.Tokenize(@"a ""b c"" D:\x\ q\""q"));
        Assert.Equal(["/XF", "a b", "c"], CommandParser.Tokenize(@"/XF ""a b"" c"));
    }

    [Fact]
    public void Parses_full_command()
    {
        var r = CommandParser.Parse(@"robocopy.exe ""D:\My Docs"" \\nas\backup *.docx *.xlsx /e /mt:16 /xd node_modules "".git"" /r:2 /w:1 /LOG+:""C:\l og.txt"" /FOO");
        var job = r.Job;
        Assert.Equal([@"D:\My Docs"], job.Sources);
        Assert.Equal(@"\\nas\backup", job.Destination);
        Assert.Equal(["*.docx", "*.xlsx"], job.FileFilters);
        Assert.False(job.IncludeSourceFolder);
        Assert.True(job.Options.IsSet("E"));
        Assert.Equal("16", job.Options.Get("MT"));
        Assert.Equal(["node_modules", ".git"], job.Options.GetList("XD"));
        Assert.Equal(@"C:\l og.txt", job.Options.Get("LOG+"));
        Assert.Equal("/FOO", job.ExtraArgs);
    }

    [Theory]
    [InlineData(@"D:\src E:\dst /E /XO /MT:8 /R:3 /W:5")]
    [InlineData(@"""D:\."" ""E:\Backup Root\D"" /MIR /XJ /COPY:DATSOU /DCOPY:DAT")]
    [InlineData(@"D:\src E:\dst *.txt ""a b.doc"" /S /LEV:2 /XF *.tmp ""x y.bak"" /XD ""System Volume Information"" /IoRate:10M /RH:2200-0600 /A-:H /SPARSE:N /UNILOG:C:\x.log")]
    public void Round_trip(string command)
    {
        var job = CommandParser.Parse(command).Job;
        var rebuilt = CommandBuilder.Join(CommandBuilder.BuildTokens(job.Sources[0], job.Destination, job.FileFilters, job.Options), job.ExtraArgs);
        var again = CommandParser.Parse(rebuilt).Job;
        Assert.Equal(job.Sources, again.Sources);
        Assert.Equal(job.Destination, again.Destination);
        Assert.Equal(job.FileFilters, again.FileFilters);
        Assert.Equal(job.Options.Values, again.Options.Values);
        Assert.Equal(job.Options.Lists.Keys, again.Options.Lists.Keys);
        Assert.Equal(rebuilt, CommandBuilder.Join(CommandBuilder.BuildTokens(again.Sources[0], again.Destination, again.FileFilters, again.Options), again.ExtraArgs));
    }

    [Fact]
    public void Invalid_value_goes_to_extra_args()
    {
        var r = CommandParser.Parse(@"a b /MT:999");
        Assert.False(r.Job.Options.IsSet("MT"));
        Assert.Equal("/MT:999", r.Job.ExtraArgs);
    }
}

public class JobPlannerTests
{
    private sealed class FakeProbe(params string[] dirs) : IFileSystemProbe
    {
        public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool DirectoryExists(string path) => dirs.Contains(path, StringComparer.OrdinalIgnoreCase);

        public bool FileExists(string path) => Files.Contains(path);

        public string? GetVolumeLabel(string driveRoot) => driveRoot.StartsWith('D') ? "DataDisk" : null;
    }

    private static CopyJob Job(params string[] sources) => new()
    {
        Sources = [.. sources],
        Destination = @"E:\Backup\",
        Options = BuiltInPresets.Defaults(3, 5),
    };

    [Fact]
    public void Include_source_folder_appends_name()
    {
        var plan = JobPlanner.Plan(Job(@"D:\Photos"), new FakeProbe(@"D:\Photos"));
        Assert.False(plan.HasErrors);
        Assert.Equal(@"E:\Backup\Photos", plan.Invocations.Single().Destination);
        Assert.Equal(@"robocopy D:\Photos E:\Backup\Photos /E /R:3 /W:5", plan.Invocations[0].CommandLine);
    }

    [Fact]
    public void Without_include_copies_contents()
    {
        var job = Job(@"D:\Photos");
        job.IncludeSourceFolder = false;
        var plan = JobPlanner.Plan(job, new FakeProbe(@"D:\Photos"));
        Assert.Equal(@"E:\Backup", plan.Invocations.Single().Destination);
    }

    [Fact]
    public void Custom_target_name_for_single_source()
    {
        var job = Job(@"D:\Photos");
        job.TargetFolderName = "相册 2026";
        var plan = JobPlanner.Plan(job, new FakeProbe(@"D:\Photos"));
        Assert.Equal(@"E:\Backup\相册 2026", plan.Invocations.Single().Destination);
    }

    [Fact]
    public void Drive_root_uses_volume_label()
    {
        var plan = JobPlanner.Plan(Job(@"D:\"), new FakeProbe(@"D:\"));
        Assert.Equal(@"E:\Backup\DataDisk", plan.Invocations.Single().Destination);
        Assert.StartsWith(@"robocopy ""D:\."" E:\Backup\DataDisk", plan.Invocations[0].CommandLine, StringComparison.Ordinal);
    }

    [Fact]
    public void Multiple_sources_each_get_own_folder_and_duplicates_warn()
    {
        var plan = JobPlanner.Plan(Job(@"D:\a\docs", @"D:\b\docs", @"D:\music"), new FakeProbe(@"D:\a\docs", @"D:\b\docs", @"D:\music"));
        Assert.Equal(3, plan.Invocations.Count);
        Assert.Equal(@"E:\Backup\music", plan.Invocations[2].Destination);
        Assert.Contains(plan.Issues, i => i.Code == "Val.DuplicateTarget");
    }

    [Fact]
    public void Destination_inside_source_is_error()
    {
        var job = Job(@"E:\Backup");
        job.Destination = @"E:\";
        // 目标 E:\Backup（包含源文件夹 → E:\Backup）与源相同。
        var plan = JobPlanner.Plan(job, new FakeProbe(@"E:\Backup"));
        Assert.True(plan.HasErrors);

        var job2 = Job(@"D:\A");
        job2.Destination = @"D:\A\Sub";
        var plan2 = JobPlanner.Plan(job2, new FakeProbe(@"D:\A"));
        Assert.Contains(plan2.Issues, i => i.Code == "Val.DestInsideSource");
    }

    [Fact]
    public void File_source_splits_into_parent_and_filter()
    {
        var probe = new FakeProbe();
        probe.Files.Add(@"D:\docs\report.pdf");
        var plan = JobPlanner.Plan(Job(@"D:\docs\report.pdf"), probe);
        var inv = plan.Invocations.Single();
        Assert.True(inv.IsSingleFile);
        Assert.Equal(@"D:\docs", inv.Source);
        Assert.Equal(@"E:\Backup", inv.Destination);
        Assert.Equal(["report.pdf"], inv.FileFilters);
    }

    [Fact]
    public void Missing_source_and_empty_destination()
    {
        var job = Job(@"D:\nope");
        job.Destination = " ";
        var plan = JobPlanner.Plan(job, new FakeProbe());
        Assert.Contains(plan.Issues, i => i.Code == "Val.NoDestination");

        var plan2 = JobPlanner.Plan(Job(@"D:\nope"), new FakeProbe());
        Assert.Contains(plan2.Issues, i => i.Code == "Val.SourceMissing");
    }

    [Fact]
    public void Purge_without_include_warns_about_whole_destination()
    {
        var job = Job(@"D:\Photos");
        job.IncludeSourceFolder = false;
        job.Options.Set("MIR");
        var plan = JobPlanner.Plan(job, new FakeProbe(@"D:\Photos"));
        Assert.Contains(plan.Issues, i => i.Code == "Warn.PurgeWholeDestination");
        Assert.True(plan.HasDangerous);
    }
}

public class RcjSerializerTests
{
    // robocopy /SAVE 实际生成的内容（制表符缩进）。
    private const string Sample =
        "::\r\n:: Robocopy Job X\r\n::\r\n" +
        "\t/SD:C:\\Temp\\src dir\\\t:: Source Directory.\r\n\r\n" +
        "\t/DD:C:\\Temp\\dst\\\t:: Destination Directory.\r\n\r\n" +
        "\t/IF\t\t:: Include Files matching these names\r\n\t\t*.txt\r\n\t\t*.doc\r\n\r\n" +
        "\t/XD\t\t:: eXclude Directories matching these names\r\n\t\tnode_modules\r\n\r\n" +
        "\t/XF\t\t:: eXclude Files matching these names\r\n\t\ta.tmp\r\n\t\tb c.tmp\r\n" +
        "::\r\n:: Copy options :\r\n::\r\n" +
        "\t/S\t\t:: copy Subdirectories, but not empty ones.\r\n" +
        "\t/E\t\t:: copy subdirectories, including Empty ones.\r\n" +
        "\t/RH:2200-600\t:: Run Hours.\r\n" +
        "\t/COPY:DAT\t:: what to COPY for files.\r\n" +
        "\t/R:3\t\t:: retries\r\n" +
        "\t/LOG+:C:\\Temp\\x y.log\t:: log\r\n";

    [Fact]
    public void Parses_robocopy_saved_job()
    {
        var job = RcjSerializer.Parse(Sample).Job;
        Assert.Equal([@"C:\Temp\src dir"], job.Sources);
        Assert.Equal(@"C:\Temp\dst", job.Destination);
        Assert.Equal(["*.txt", "*.doc"], job.FileFilters);
        Assert.Equal(["node_modules"], job.Options.GetList("XD"));
        Assert.Equal(["a.tmp", "b c.tmp"], job.Options.GetList("XF"));
        Assert.True(job.Options.IsSet("E"));
        Assert.False(job.Options.IsSet("S"));
        Assert.Equal("2200-0600", job.Options.Get("RH"));
        Assert.Equal(@"C:\Temp\x y.log", job.Options.Get("LOG+"));
        Assert.Empty(job.ExtraArgs);
    }

    [Fact]
    public void Round_trip()
    {
        var job = RcjSerializer.Parse(Sample).Job;
        var inv = new RobocopyInvocation(job.Sources[0], job.Destination, job.FileFilters, job.Options, string.Empty);
        var again = RcjSerializer.Parse(RcjSerializer.Serialize(inv)).Job;
        Assert.Equal(job.Sources, again.Sources);
        Assert.Equal(job.FileFilters, again.FileFilters);
        Assert.Equal(job.Options.Values, again.Options.Values);
        Assert.Equal(job.Options.GetList("XF"), again.Options.GetList("XF"));
    }
}
