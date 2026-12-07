using System.Text.RegularExpressions;
using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class QuickActionTests
{
    private static string ManifestText()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "src", "Actions.psd1");
            if (File.Exists(file)) return File.ReadAllText(file);
        }
        throw new FileNotFoundException("src\\Actions.psd1 was not found above the test folder.");
    }

    [Fact]
    public void Every_AppAction_in_the_manifest_is_a_quick_action()
    {
        var ids = Regex.Matches(ManifestText(), @"AppAction = '([A-Za-z]+)'").Select(m => m.Groups[1].Value).ToList();
        Assert.True(ids.Count >= 13, "the manifest should send the client cycles to AZR.exe");
        foreach (var id in ids) Assert.NotNull(QuickActions.Find(id));
    }

    [Fact]
    public void Every_quick_action_is_used_by_the_manifest_with_the_same_id()
    {
        var text = ManifestText();
        foreach (var a in QuickActions.All)
            Assert.Matches($@"Id = '{a.Id}';[^\r\n]*AppAction = '{a.Id}'", text);
    }

    [Fact]
    public void Quick_actions_start_known_cycles_only()
    {
        foreach (var a in QuickActions.All)
        {
            var ids = a.ScheduleIds.ToList();
            Assert.NotEmpty(ids);
            foreach (var id in ids) Assert.Equal(id, ClientSchedules.Validate(id));
        }
    }

    [Fact]
    public void Ids_are_unique() => Assert.Equal(QuickActions.All.Count, QuickActions.All.Select(a => a.Id).Distinct().Count());

    [Fact]
    public void Update_compliance_refresh_runs_scan_evaluation_then_state_messages()
    {
        var ids = QuickActions.Find("RefreshUpdateCompliance")!.ScheduleIds.ToList();
        Assert.Equal(["{00000000-0000-0000-0000-000000000113}", "{00000000-0000-0000-0000-000000000108}", "{00000000-0000-0000-0000-000000000111}"], ids);
    }

    [Fact]
    public void Action_page_parses_and_refuses_unknown_actions()
    {
        var o = LaunchOptions.Parse(["--page", "action", "--computer", "PC01", "--action", "hardwareinventory"]);
        Assert.Equal(AzrPage.Action, o.Page);
        Assert.Equal("HardwareInventory", o.Action);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--computer", "PC01", "--action", "FormatDisk"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--computer", "PC01"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--action", "HardwareInventory"]));
    }
}
