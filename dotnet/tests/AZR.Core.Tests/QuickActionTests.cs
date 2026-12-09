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

    private static string Line(string id) => ManifestText().Split('\n').First(l => l.Contains($"Id = '{id}';"));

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
            Assert.Matches($@"Id = '{a.Id}';[^\r\n]*(AppAction|BulkAction) = '{a.Id}'", text);
    }

    [Fact]
    public void Where_the_menu_offers_an_action_the_app_can_run_it_there()
    {
        // Targets in the menu and the scope in the app must agree, or the menu would open an error instead of the action.
        foreach (var a in QuickActions.All)
        {
            var targets = Regex.Match(Line(a.Id), @"Targets = ([^;]+);").Groups[1].Value;
            Assert.Equal(targets.Contains("'Collection'"), a.RunsOnCollections);
            Assert.Equal(targets.Contains("'Device'"), a.RunsOnDevices);
            Assert.Equal(targets.Contains("'User'"), a.RunsOnUsers);
            Assert.Equal(targets.Contains("'DistributionPoint'"), a.RunsOnDistributionPoints);
        }
    }

    [Fact]
    public void Every_collection_menu_item_opens_a_quick_action()
    {
        foreach (var line in ManifestText().Split('\n').Where(l => l.Contains("Id = '") && l.Contains("Targets = ") && Regex.IsMatch(l, @"Targets = [^;]*'Collection'")))
            Assert.Matches(@"(App = 'action'; AppAction|BulkAction) = '|AppOnly = \$true", line);   // a dashboard ignores the collection and opens its own window
    }

    [Fact]
    public void Site_actions_are_flagged_so_the_app_connects_to_the_site_first()
    {
        foreach (var id in new[] { "WakeOnLan", "ShowCollections", "StatusMessages", "AddToCollection", "RemoveFromCollection" })
            Assert.True(QuickActions.Find(id)!.NeedsSite, id);
        Assert.False(QuickActions.Find("Restart")!.NeedsSite);
        Assert.True(LaunchOptions.Parse(["--page", "action", "--computer", "PC01", "--action", "WakeOnLan"]).SiteNeeded);
        Assert.False(LaunchOptions.Parse(["--page", "action", "--computer", "PC01", "--action", "Restart"]).SiteNeeded);
        Assert.True(LaunchOptions.Parse(["--page", "action", "--collection", "ABC00012", "--action", "Restart"]).SiteNeeded);
    }

    [Fact]
    public void User_and_distribution_point_actions_parse_and_stay_in_their_scope()
    {
        var u = LaunchOptions.Parse(["--page", "action", "--user", @"ADWHMC\ringa (Ring, Austin)", "--action", "UnlockUser"]);
        Assert.Equal(@"ADWHMC\ringa", u.User);
        var d = LaunchOptions.Parse(["--page", "action", "--dp", "DP01.contoso.com", "--server", "SITE01", "--action", "RedistributeFailed"]);
        Assert.Equal("DP01.contoso.com", d.DistributionPointName);
        Assert.True(d.SiteNeeded);
        Assert.False(u.SiteNeeded);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--user", "ADWHMC\\ringa", "--action", "Restart"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--computer", "PC01", "--action", "UnlockUser"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--dp", "DP01", "--action", "UnlockUser"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--user", "a", "--dp", "DP01", "--action", "UnlockUser"]));
    }

    [Fact]
    public void Destructive_user_actions_confirm_like_every_other()
    {
        Assert.Equal(Risk.Destructive, QuickActions.Find("DisableUser")!.Risk);
        foreach (var id in new[] { "UnlockUser", "EnableUser", "DisableUser", "ExpireUserPassword", "RedistributeFailed" }) Assert.True(QuickActions.Find(id)!.Confirm, id);
    }

    [Fact]
    public void Quick_actions_start_known_cycles_only()
    {
        foreach (var a in QuickActions.All.Where(a => a.Kind == QuickKind.Cycles))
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

    [Fact]
    public void Action_page_runs_on_a_collection_when_the_action_allows_it()
    {
        var o = LaunchOptions.Parse(["--page", "action", "--collection", "abc00012", "--action", "HardwareInventory", "--server", "SITE01", "--namespace", @"root\sms\site_ABC"]);
        Assert.Equal("ABC00012", o.Collection);
        Assert.Null(o.Computer);
        Assert.Equal("ABC", o.SiteCode);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--collection", "ABC00012", "--computer", "PC01", "--action", "HardwareInventory"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--collection", "ABC00012", "--action", "Rdp"]));          // one device only
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--computer", "PC01", "--action", "ExportMembers"]));      // collections only
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--collection", "##SUB:CollectionID##", "--action", "Ping"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "action", "--collection", "not an id", "--action", "Ping"]));
    }
}

public class QuickActionManifestTests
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

    private static string Line(string id) =>
        ManifestText().Split('\n').First(l => l.Contains($"Id = '{id}';"));

    [Fact]
    public void Risk_in_the_menu_matches_the_risk_the_app_audits()
    {
        foreach (var a in QuickActions.All)
            Assert.Contains($"Risk = '{a.Risk}'", Line(a.Id));
    }

    [Fact]
    public void An_action_asks_first_exactly_when_the_menu_says_it_should()
    {
        foreach (var a in QuickActions.All.Where(a => a.Risk != Risk.Read))
        {
            var menuSaysNone = Line(a.Id).Contains("Confirm = 'None'");
            Assert.True(menuSaysNone != a.PromptsBeforeRun, $"{a.Id}: menu Confirm=None is {menuSaysNone} but the app prompts: {a.PromptsBeforeRun}");
        }
    }

    [Fact]
    public void Destructive_actions_always_confirm()
    {
        foreach (var a in QuickActions.All.Where(a => a.Risk == Risk.Destructive)) Assert.True(a.Confirm, a.Id);
    }

    [Fact]
    public void Every_manifest_action_that_sends_a_page_to_the_app_is_covered()
    {
        // An App page that is a window, a secret viewer or a quick action; anything else would open nothing.
        var windows = new[] { "rsc", "laps", "sysinfo", "client", "security", "bitlocker-key", "laps-password", "files", "registry", "events", "user", "app", "dp", "kiosk", "workflows", "action", "bitlocker", "updates", "adcleanup", "content", "hardware", "home" };
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(ManifestText(), @"[ ;]App = '([a-z\-]+)'"))
            Assert.Contains(m.Groups[1].Value, windows);
    }
}

public class RemoteCommandTests
{
    private const string Win = @"C:\Windows";

    [Fact]
    public void Builds_the_same_fixed_command_lines_as_the_PowerShell_module()
    {
        Assert.Equal("\"C:\\Windows\\System32\\gpupdate.exe\" /force", RemoteCommands.Command("GpUpdate", Win));
        Assert.Equal("\"C:\\Windows\\System32\\shutdown.exe\" /a", RemoteCommands.Command("AbortShutdown", Win + "\\"));
        Assert.Equal("\"C:\\Windows\\ccmsetup\\ccmsetup.exe\" /uninstall", RemoteCommands.Command("UninstallClient", Win));
        Assert.Equal("\"C:\\Windows\\CCM\\ccmrepair.exe\"", RemoteCommands.Command("RepairClient", Win));
        Assert.Equal("\"C:\\Windows\\System32\\schtasks.exe\" /Run /TN \"\\Microsoft\\Configuration Manager\\Configuration Manager Health Evaluation\"", RemoteCommands.Command("ClientHealthCheck", Win));
        Assert.Equal("\"C:\\Windows\\System32\\shutdown.exe\" /r /t 60 /c \"This computer will restart for maintenance\" /d p:4:1", RemoteCommands.Command("Restart", Win));
        Assert.Equal("\"C:\\Windows\\System32\\shutdown.exe\" /s /t 60 /c \"This computer will shut down for maintenance\" /d p:4:1", RemoteCommands.Command("Shutdown", Win));
        Assert.Equal("\"C:\\Windows\\System32\\msg.exe\" * /TIME:300 \"Please save your work!\"", RemoteCommands.Command("SendNotification", Win, "Please save your work!"));
    }

    [Fact]
    public void The_cache_clear_script_is_fixed_and_takes_no_input()
    {
        var line = RemoteCommands.Command("ClearClientCache", Win);
        Assert.StartsWith("\"C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\" -NoProfile -NonInteractive -EncodedCommand ", line);
        var script = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(line[(line.LastIndexOf(' ') + 1)..]));
        Assert.Contains("DeleteCacheElement", script);
        Assert.DoesNotContain("Win", script);
    }

    [Theory]
    [InlineData("say \"hi\"")]
    [InlineData("a & b")]
    [InlineData("a | b")]
    [InlineData("%PATH%")]
    [InlineData("a`nb")]
    [InlineData("")]
    public void Message_text_cannot_carry_quotes_or_shell_syntax(string text) =>
        Assert.Throws<ArgumentException>(() => RemoteCommands.Command("SendNotification", Win, text));

    [Fact]
    public void Message_length_is_limited() => Assert.Throws<ArgumentException>(() => RemoteCommands.MessageText(new string('a', 251)));

    [Theory]
    [InlineData(@"C:\Win""dows")]
    [InlineData(@"\\server\share")]
    [InlineData("C:\\Windows%")]
    [InlineData("")]
    public void The_windows_directory_the_device_reports_is_checked(string dir) =>
        Assert.Throws<ArgumentException>(() => RemoteCommands.Command("GpUpdate", dir));

    [Fact]
    public void Only_command_actions_build_command_lines() => Assert.Throws<ArgumentException>(() => RemoteCommands.Command("Rdp", Win));

    [Theory]
    [InlineData("1", 1)]
    [InlineData(" 10240 ", 10240)]
    [InlineData("1048576", 1048576)]
    public void Cache_size_accepts_the_valid_range(string text, int mb) => Assert.Equal(mb, RemoteCommands.CacheSizeMb(text));

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1048577")]
    [InlineData("10 GB")]
    [InlineData("")]
    public void Cache_size_refuses_everything_else(string text) => Assert.Throws<ArgumentException>(() => RemoteCommands.CacheSizeMb(text));

    [Fact]
    public void Launchers_open_the_expected_tools()
    {
        Assert.Equal(["/v:PC01"], RemoteCommands.Launch("Rdp", "PC01").Arguments);
        Assert.Equal(["/v:PC01", "/admin"], RemoteCommands.Launch("RdpAdmin", "PC01").Arguments);
        Assert.Equal([@"\\PC01\C$"], RemoteCommands.Launch("BrowseC", "PC01").Arguments);
        Assert.Equal([@"\\PC01\C$\Windows\CCM\Logs"], RemoteCommands.Launch("ClientLogs", "PC01").Arguments);
        var cm = RemoteCommands.Launch("ComputerManagement", "PC01");
        Assert.Equal("compmgmt.msc", cm.File);
        Assert.True(cm.ShellExecute);
        Assert.Equal(["/computer:PC01"], cm.Arguments);
        var shell = RemoteCommands.Launch("RemoteShell", "pc01.corp.local");
        Assert.Equal("powershell.exe", shell.File);
        Assert.Contains("Enter-PSSession -ComputerName 'pc01.corp.local'", shell.Arguments[^1]);
    }

    [Theory]
    [InlineData("PC01 /admin")]
    [InlineData("PC01'; calc; '")]
    [InlineData("PC01\"")]
    [InlineData("")]
    public void Launchers_refuse_a_name_that_is_not_a_plain_hostname(string name) =>
        Assert.Throws<ArgumentException>(() => RemoteCommands.Launch("RemoteShell", name));
}
