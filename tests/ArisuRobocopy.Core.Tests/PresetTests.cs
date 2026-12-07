using ArisuRobocopy.Core.Command;
using ArisuRobocopy.Core.Jobs;
using ArisuRobocopy.Core.Options;

namespace ArisuRobocopy.Core.Tests;

public class PresetTests
{
    private static string Cmd(RobocopyOptions o) => CommandBuilder.Join(CommandBuilder.BuildOptionTokens(o));

    [Theory]
    [InlineData(BuiltInPresets.Copy, "/E")]
    [InlineData(BuiltInPresets.Incremental, "/XO")]
    [InlineData(BuiltInPresets.Mirror, "/MIR")]
    [InlineData(BuiltInPresets.Move, "/MOVE")]
    [InlineData(BuiltInPresets.TreeOnly, "/XF *")]
    public void BuiltIns_UseEightThreadsAndRetry(string id, string expected)
    {
        var cmd = Cmd(BuiltInPresets.Original(id));
        Assert.Contains(expected, cmd);
        Assert.Contains("/MT:8", cmd);
        Assert.Contains("/R:3", cmd);
        Assert.Contains("/W:5", cmd);
    }

    [Fact]
    public void Overrides_ApplyAndMarkModified()
    {
        var custom = BuiltInPresets.Original(BuiltInPresets.Mirror);
        custom.Set("MT", "16");
        var overrides = new Dictionary<string, RobocopyOptions> { [BuiltInPresets.Mirror] = custom };

        var presets = BuiltInPresets.Create(overrides);
        var mirror = presets.Single(p => p.Id == BuiltInPresets.Mirror);
        Assert.True(mirror.IsModified);
        Assert.Contains("/MT:16", Cmd(mirror.Options));
        Assert.All(presets.Where(p => p.Id != BuiltInPresets.Mirror), p => Assert.False(p.IsModified));

        // 返回副本，修改不影响覆盖记录
        mirror.Options.Set("MT", "4");
        Assert.Equal("16", overrides[BuiltInPresets.Mirror].Get("MT"));
    }

    [Fact]
    public void DefaultOptions_FollowCopyPreset()
    {
        var settings = new AppSettings();
        Assert.True(BuiltInPresets.SameAs(settings.CreateDefaultOptions(), BuiltInPresets.Original(BuiltInPresets.Copy)));

        var custom = BuiltInPresets.Original(BuiltInPresets.Copy);
        custom.Set("Z");
        settings.PresetOverrides[BuiltInPresets.Copy] = custom;
        Assert.Contains("/Z", Cmd(settings.CreateDefaultOptions()));
    }

    [Fact]
    public void Overrides_SurviveJsonRoundTrip()
    {
        var root = Path.Combine(Path.GetTempPath(), "ArisuRobocopyTest", "presets-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new DataStore(new AppPaths(root, Path.Combine(root, "logs")));
            var settings = new AppSettings();
            var custom = BuiltInPresets.Original(BuiltInPresets.Incremental);
            custom.Set("MT", "32");
            custom.SetList("XD", ["node_modules"]);
            settings.PresetOverrides[BuiltInPresets.Incremental] = custom;
            store.SaveSettings(settings);

            var loaded = store.LoadSettings();
            Assert.True(BuiltInPresets.SameAs(custom, loaded.PresetOverrides[BuiltInPresets.Incremental]));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
