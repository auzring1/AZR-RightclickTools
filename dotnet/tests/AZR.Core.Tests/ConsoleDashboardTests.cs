using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class BitLockerDashboardTests
{
    private static InventoryVolume Vol(string d, int prot, int conv, int method = 7) => new(d, prot, conv, method);

    [Fact]
    public void Protected_with_key_is_compliant() =>
        Assert.Equal(BitLockerDashboard.Compliant, BitLockerDashboard.Classify("PC", null, [Vol("C:", 1, 1)], true).State);

    [Fact]
    public void Protected_without_key_is_flagged() =>
        Assert.Equal(BitLockerDashboard.NoKey, BitLockerDashboard.Classify("PC", null, [Vol("C:", 1, 1)], false).State);

    [Fact]
    public void Suspended_protection_counts_as_off() =>
        Assert.Equal(BitLockerDashboard.Off, BitLockerDashboard.Classify("PC", null, [Vol("C:", 0, 1)], true).State);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Conversion_in_progress_is_working(int conv) =>
        Assert.Equal(BitLockerDashboard.Working, BitLockerDashboard.Classify("PC", null, [Vol("C:", 1, conv)], true).State);

    [Fact]
    public void No_inventory_is_unknown() =>
        Assert.Equal(BitLockerDashboard.Unknown, BitLockerDashboard.Classify("PC", null, [], false).State);

    [Fact]
    public void OS_volume_is_C_even_when_a_data_drive_is_encrypted()
    {
        var row = BitLockerDashboard.Classify("PC", null, [Vol("D:", 1, 1), Vol("C:", 0, 0)], true);
        Assert.Equal(BitLockerDashboard.Off, row.State);
        Assert.Equal("C:", row.Drive);
    }

    [Fact]
    public void Charts_add_up_to_the_row_count()
    {
        var rows = DemoData.BitLocker();
        Assert.Equal(rows.Count, BitLockerDashboard.Charts(rows)[0].Total);
        Assert.Equal(rows.Count, BitLockerDashboard.Charts(rows)[1].Total);
    }

    [Fact]
    public void Method_text_names_xts() => Assert.Equal("XTS-AES 256", BitLockerDashboard.MethodText(7));
}

public class UpdateStatusTests
{
    [Fact]
    public void Compliance_percent_uses_the_larger_total()
    {
        var d = UpdateStatusDashboard.Deployment("n", "c", 0, 90, 5, 3, 2, null, "id");
        Assert.Equal(100, d.Targeted);
        Assert.Equal(90.0, d.CompliancePercent);
        Assert.Equal(10, d.NotCompliant);
    }

    [Fact]
    public void Empty_deployment_is_zero_percent() => Assert.Equal(0, UpdateStatusDashboard.Deployment("n", "c", 0, 0, 0, 0, 0, null, "id").CompliancePercent);

    [Theory]
    [InlineData(1, "Compliant")]
    [InlineData(2, "In progress")]
    [InlineData(3, "Requirements not met")]
    [InlineData(5, "Error")]
    [InlineData(99, "Unknown")]
    public void Status_text(int type, string expected) => Assert.Equal(expected, UpdateStatusDashboard.StatusText(type));

    [Fact]
    public void Only_problem_states_need_attention()
    {
        Assert.True(UpdateStatusDashboard.NeedsAttention("Error"));
        Assert.False(UpdateStatusDashboard.NeedsAttention("Compliant"));
        Assert.False(UpdateStatusDashboard.NeedsAttention("Requirements not met"));
    }
}

public class AdCleanupTests
{
    private static readonly DateTime Now = new(2026, 12, 4);

    private static AdComputer Ad(string n, bool enabled = true, int daysAgo = 1) => new(n, enabled, Now.AddDays(-daysAgo), Now.AddDays(-daysAgo - 5), $"CN={n},DC=x", null);

    private static CmDevice Cm(string n, int daysAgo = 1) => new(n, 1, true, Now.AddDays(-daysAgo), null);

    private static string State(IEnumerable<AdComputer> ad, IEnumerable<CmDevice> cm) => AdCleanupDashboard.Compare(ad, cm, Now, 90).Single().State;

    [Fact]
    public void Active_in_both() => Assert.Equal(AdCleanupDashboard.Healthy, State([Ad("A")], [Cm("a")]));

    [Fact]
    public void Matches_names_case_insensitively() => Assert.Single(AdCleanupDashboard.Compare([Ad("PC1")], [Cm("pc1")], Now, 90));

    [Fact]
    public void Old_logon_is_stale() => Assert.Equal(AdCleanupDashboard.Stale, State([Ad("A", daysAgo: 200)], [Cm("A", 300)]));

    [Fact]
    public void Only_in_AD() => Assert.Equal(AdCleanupDashboard.OnlyAd, State([Ad("A")], []));

    [Fact]
    public void Only_in_ConfigMgr() => Assert.Equal(AdCleanupDashboard.OnlyCm, State([], [Cm("A")]));

    [Fact]
    public void Disabled_in_AD_but_in_ConfigMgr() => Assert.Equal(AdCleanupDashboard.DisabledAd, State([Ad("A", enabled: false)], [Cm("A")]));

    [Fact]
    public void Active_rows_may_not_be_cleaned()
    {
        var rows = AdCleanupDashboard.Compare([Ad("A"), Ad("B", daysAgo: 400)], [Cm("A"), Cm("B", 400)], Now, 90);
        Assert.False(AdCleanupDashboard.MayClean(rows.Single(r => r.Name == "A")));
        Assert.True(AdCleanupDashboard.MayClean(rows.Single(r => r.Name == "B")));
    }

    [Fact]
    public void Never_seen_computer_is_stale() => Assert.Equal(AdCleanupDashboard.Stale,
        State([new AdComputer("A", true, null, null, "CN=A", null)], [new CmDevice("A", 1, true, null, null)]));
}

public class ContentDashboardTests
{
    [Theory]
    [InlineData(0, "Installed")]
    [InlineData(3, "Install failed")]
    [InlineData(6, "Removal failed")]
    [InlineData(42, "Unknown")]
    public void State_text(int s, string expected) => Assert.Equal(expected, ContentDashboard.StateText(s));

    [Fact]
    public void Failed_and_pending_are_separate()
    {
        Assert.True(ContentDashboard.IsFailed(3));
        Assert.True(ContentDashboard.IsFailed(2));
        Assert.False(ContentDashboard.IsFailed(1));
        Assert.True(ContentDashboard.IsPending(1));
    }

    [Fact]
    public void Server_name_from_nal_path() =>
        Assert.Equal("DP01.contoso.com", ContentDashboard.ServerName("[\"Display=\\\\DP01.contoso.com\\\"]MSWNET:[\"SMS_SiteCode=ABC\"]\\\\DP01.contoso.com\\"));

    [Fact]
    public void Server_name_handles_missing_path() => Assert.Equal("?", ContentDashboard.ServerName(null));

    [Theory]
    [InlineData("ABC00102")]
    [InlineData("abc00102")]
    public void Package_ids_accepted(string id) => Assert.Equal(id.ToUpperInvariant(), ContentDashboard.PackageId(id));

    [Theory]
    [InlineData("ABC001")]
    [InlineData("ABC00102' OR 1=1")]
    [InlineData("")]
    public void Package_ids_rejected(string id) => Assert.Throws<ArgumentException>(() => ContentDashboard.PackageId(id));

    [Fact]
    public void Health_ranks_errors_first()
    {
        Assert.Equal("Errors", ContentDashboard.Health(1, 5, 5));
        Assert.Equal("In progress", ContentDashboard.Health(0, 1, 1));
        Assert.Equal("Healthy", ContentDashboard.Health(0, 0, 0));
    }
}

public class HardwareDashboardTests
{
    private static readonly DateTime Now = new(2026, 12, 4);

    [Theory]
    [InlineData(10, "Laptop")]
    [InlineData(3, "Desktop")]
    [InlineData(35, "All-in-one or mini PC")]
    [InlineData(31, "Tablet or 2-in-1")]
    [InlineData(99, "Unknown")]
    public void Chassis_types(int type, string expected) => Assert.Equal(expected, HardwareDashboard.Chassis([type]));

    [Fact]
    public void First_known_chassis_wins() => Assert.Equal("Laptop", HardwareDashboard.Chassis([99, 9, 3]));

    [Theory]
    [InlineData("Microsoft Corporation", "Microsoft")]
    [InlineData("Dell Inc.", "Dell")]
    [InlineData("VMware, Inc.", "VMware")]
    [InlineData("Lenovo", "Lenovo")]
    public void Vendor_names_are_shortened_for_charts(string input, string expected) => Assert.Equal(expected, HardwareDashboard.ShortVendor(input));

    [Fact]
    public void Placeholder_strings_become_unknown()
    {
        Assert.Equal("Unknown", HardwareDashboard.Cleaned("To Be Filled By O.E.M."));
        Assert.Equal("Unknown", HardwareDashboard.Cleaned("  "));
        Assert.Equal("Dell Inc.", HardwareDashboard.Cleaned(" Dell Inc. "));
    }

    [Fact]
    public void Row_reports_boot_mode_and_tpm()
    {
        var row = HardwareDashboard.Build(new("PC", null, "Dell", "L", [10], "1.2", Now, true, true, "2.0, 0, 1.38"), Now);
        Assert.Equal("UEFI", row.Boot);
        Assert.Equal("On", row.SecureBoot);
        Assert.Equal("2.0", row.Tpm);
        Assert.Equal("Under 2 years", row.BiosAge);
    }

    [Fact]
    public void Missing_firmware_data_is_unknown()
    {
        var row = HardwareDashboard.Build(new("PC", null, null, null, [], null, null, null, null, null), Now);
        Assert.Equal("Unknown", row.Boot);
        Assert.Equal("Unknown", row.SecureBoot);
        Assert.Equal("None or unknown", row.Tpm);
    }

    [Theory]
    [InlineData(300, "Under 2 years")]
    [InlineData(900, "2 to 4 years")]
    [InlineData(1800, "4 to 6 years")]
    [InlineData(3000, "Over 6 years")]
    public void Bios_age(int days, string expected) => Assert.Equal(expected, HardwareDashboard.BiosAge(Now.AddDays(-days), Now));

    [Fact]
    public void Bios_age_unknown_for_missing_or_epoch_dates()
    {
        Assert.Equal("Unknown", HardwareDashboard.BiosAge(null, Now));
        Assert.Equal("Unknown", HardwareDashboard.BiosAge(new DateTime(1980, 1, 1), Now));
    }

    [Fact]
    public void Charts_cover_every_row()
    {
        var rows = DemoData.Hardware(Now);
        var charts = HardwareDashboard.Charts(rows);
        Assert.Equal(rows.Count, charts[0].Total);
        Assert.Equal(rows.Count, charts[1].Total);
        Assert.Equal(rows.Count, charts[2].Total);
    }
}

public class DistinguishedNameTests
{
    [Fact]
    public void Recovery_object_belongs_to_its_parent_computer() =>
        Assert.Equal("WS-0001", DistinguishedNames.ParentComputerName("CN=2026-01-01T00:00:00+00:00{ABC},CN=WS-0001,OU=Workstations,DC=contoso,DC=com"));

    [Fact]
    public void Escaped_commas_stay_in_the_name() =>
        Assert.Equal("A,B", DistinguishedNames.ParentComputerName(@"CN=key,CN=A\,B,DC=x"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CN=only")]
    [InlineData("CN=key,OU=NotAComputer,DC=x")]
    public void Unusable_dns_give_null(string? dn) => Assert.Null(DistinguishedNames.ParentComputerName(dn));
}

public class DashboardLaunchTests
{
    [Theory]
    [InlineData("bitlocker", AzrPage.BitLocker)]
    [InlineData("updates", AzrPage.UpdateStatus)]
    [InlineData("adcleanup", AzrPage.AdCleanup)]
    [InlineData("content", AzrPage.ContentDistribution)]
    [InlineData("hardware", AzrPage.Hardware)]
    public void Dashboards_need_a_site_but_no_computer(string name, AzrPage page)
    {
        var o = LaunchOptions.Parse(["--page", name, "--server", "CM01", "--sitecode", "ABC"]);
        Assert.Equal(page, o.Page);
        Assert.Equal("CM01", o.SiteServer);
        Assert.Equal("ABC", o.SiteCode);
        Assert.True(LaunchOptions.NeedsSite(page));
        Assert.False(LaunchOptions.NeedsComputer(page));
    }

    [Fact]
    public void Device_pages_do_not_need_a_site() => Assert.False(LaunchOptions.NeedsSite(AzrPage.SystemInfo));
}

public class ObjectNameTests
{
    [Theory]
    [InlineData(@"CONTOSO\jdoe")]
    [InlineData("jdoe")]
    [InlineData("jane.doe@contoso.com")]
    [InlineData(@"corp.contoso.com\svc-app$")]
    public void Users_accepted(string v) => Assert.Equal(v, ObjectNames.User(v));

    [Theory]
    [InlineData("")]
    [InlineData(@"CONTOSO\")]
    [InlineData("a)(objectClass=*")]
    [InlineData(@"a'b")]
    [InlineData("a b")]
    public void Users_rejected(string v) => Assert.Throws<ArgumentException>(() => ObjectNames.User(v));

    [Fact]
    public void Sam_name_drops_the_domain()
    {
        Assert.Equal("jdoe", ObjectNames.SamName(@"CONTOSO\jdoe"));
        Assert.Equal("jdoe", ObjectNames.SamName("jdoe"));
    }

    [Fact]
    public void Wql_backslashes_are_doubled() => Assert.Equal(@"'CONTOSO\\jdoe'", ObjectNames.WqlWithBackslashes(@"CONTOSO\jdoe"));

    [Fact]
    public void Wql_with_quotes_is_refused() => Assert.Throws<ArgumentException>(() => ObjectNames.WqlWithBackslashes("a'b"));

    [Theory]
    [InlineData("Chrome 147")]
    [InlineData("Microsoft 365 Apps (x64)")]
    public void Application_names_accepted(string v) => Assert.Equal(v, ObjectNames.Application(v));

    [Theory]
    [InlineData("")]
    [InlineData("Bob's App")]
    [InlineData("a\nb")]
    public void Application_names_rejected(string v) => Assert.Throws<ArgumentException>(() => ObjectNames.Application(v));

    [Fact]
    public void Ldap_special_characters_are_escaped() => Assert.Equal(@"a\2a\28b\29\5cc", ObjectNames.LdapEscape(@"a*(b)\c"));
}

public class UserAccountTests
{
    [Fact]
    public void Disabled_wins_over_locked() => Assert.Equal("Disabled", UserAccount.State(0x202, 1));

    [Fact]
    public void Locked_out() => Assert.Equal("Locked out", UserAccount.State(0x200, 133_000_000_000_000_000));

    [Fact]
    public void Enabled_when_lockout_time_is_zero() => Assert.Equal("Enabled", UserAccount.State(0x200, 0));

    [Fact]
    public void Enable_and_disable_only_touch_the_disabled_bit()
    {
        Assert.Equal(0x10202, UserAccount.WithEnabled(0x10200, false));
        Assert.Equal(0x10200, UserAccount.WithEnabled(0x10202, true));
    }

    [Fact]
    public void Flags_are_listed() => Assert.Equal("Password never expires, Smart card required", UserAccount.Flags(0x10000 | 0x40000));
}

public class AppDeploymentTests
{
    [Fact]
    public void Percent_and_purpose()
    {
        var r = AppDeployments.Build("All Workstations", 1, 200, 150, 20, 10, 20, null);
        Assert.Equal("Required", r.Purpose);
        Assert.Equal(75.0, r.CompliancePercent);
    }

    [Fact]
    public void Empty_deployment_is_zero() => Assert.Equal(0, AppDeployments.Build("c", 2, 0, 0, 0, 0, 0, null).CompliancePercent);

    [Fact]
    public void Dp_matching_handles_short_and_full_names()
    {
        const string nal = "[\"Display=\\\\DP01.contoso.com\\\"]MSWNET:[\"SMS_SiteCode=ABC\"]\\\\DP01.contoso.com\\";
        Assert.True(DpContent.IsServer(nal, "DP01"));
        Assert.True(DpContent.IsServer(nal, "dp01.contoso.com"));
        Assert.False(DpContent.IsServer(nal, "DP0"));
        Assert.False(DpContent.IsServer(nal, "DP02"));
    }
}

public class ObjectLaunchTests
{
    [Fact]
    public void User_page_parses() => Assert.Equal(@"CONTOSO\jdoe", LaunchOptions.Parse(["--page", "user", "--user", @"CONTOSO\jdoe"]).User);

    [Fact]
    public void Application_and_dp_pages_parse()
    {
        Assert.Equal("Chrome", LaunchOptions.Parse(["--page", "app", "--app", "Chrome"]).Application);
        Assert.Equal("DP01", LaunchOptions.Parse(["--page", "dp", "--dp", "DP01"]).DistributionPointName);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("app")]
    [InlineData("dp")]
    public void Object_pages_need_their_object(string page) => Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", page]));

    [Fact]
    public void Bad_user_is_rejected() => Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "user", "--user", "a)(b"]));
}

public class UnfilledPlaceholderTests
{
    [Fact]
    public void First_filled_value_wins()
    {
        var o = LaunchOptions.Parse(["--page", "dp", "--dp", "##SUB:ServerName##", "--dp", "DP01", "--server", "CM01", "--namespace", @"root\sms\site_ABC"]);
        Assert.Equal("DP01", o.DistributionPointName);
    }

    [Fact]
    public void Earlier_filled_value_is_kept()
    {
        var o = LaunchOptions.Parse(["--page", "user", "--user", @"CONTOSO\jdoe", "--user", "##SUB:Name##"]);
        Assert.Equal(@"CONTOSO\jdoe", o.User);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("app")]
    [InlineData("dp")]
    public void Nothing_filled_gives_a_clear_message(string page)
    {
        var ex = Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", page, "--" + page, "##SUB:Name##"]));
        Assert.Contains("console did not pass", ex.Message);
    }

    [Fact]
    public void Unfilled_check() => Assert.True(LaunchOptions.IsUnfilled("##SUB:Name##"));
}

