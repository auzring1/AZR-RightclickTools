using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class ValidationTests
{
    [Theory]
    [InlineData("PC01")]
    [InlineData("pc-01.contoso.com")]
    [InlineData("10.0.0.5")]
    public void Accepts_plain_names(string name) => Assert.Equal(name, Validation.ComputerName(name));

    [Theory]
    [InlineData("")]
    [InlineData("PC01 & calc")]
    [InlineData("-PC01")]
    [InlineData("PC01\"")]
    [InlineData(null)]
    public void Rejects_injection(string? name) => Assert.Throws<ArgumentException>(() => Validation.ComputerName(name));

    [Fact]
    public void Reads_site_code_from_namespace()
    {
        Assert.Equal("ABC", Validation.SiteCodeFromNamespace(@"root\sms\site_abc"));
        Assert.Null(Validation.SiteCodeFromNamespace(@"root\cimv2"));
        Assert.Equal("SMS00001", Validation.CollectionId("sms00001"));
    }
}

public class LaunchOptionsTests
{
    [Fact]
    public void Parses_console_arguments()
    {
        var o = LaunchOptions.Parse(["--page", "rsc", "--computer", "PC01", "--server", "SITE01", "--namespace", @"root\sms\site_P01"]);
        Assert.Equal(AzrPage.RemoteSoftwareCenter, o.Page);
        Assert.Equal("PC01", o.Computer);
        Assert.Equal("SITE01", o.SiteServer);
        Assert.Equal("P01", o.SiteCode);
    }

    [Fact]
    public void Defaults_to_home() => Assert.Equal(AzrPage.Home, LaunchOptions.Parse([]).Page);

    [Fact]
    public void Parses_demo_flag() => Assert.True(LaunchOptions.Parse(["--page", "laps", "--demo"]).Demo);

    [Fact]
    public void Screenshot_needs_png()
    {
        Assert.Equal("a.png", LaunchOptions.Parse(["--screenshot", "a.png"]).Screenshot);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--screenshot", "a.exe"]));
    }

    [Fact]
    public void Requires_a_computer_for_device_pages() => Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "rsc"]));

    [Fact]
    public void Rejects_unknown_and_bad_values()
    {
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--evil", "x"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "rsc", "--computer", "a b"]));
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--computer"]));
    }
}

public class ClientSdkTextTests
{
    [Fact]
    public void Maps_codes()
    {
        Assert.Equal("Installing", ClientSdkText.EvaluationState(7));
        Assert.Equal("Error", ClientSdkText.EvaluationState(13));
        Assert.Equal("State 99", ClientSdkText.EvaluationState(99));
        Assert.Null(ClientSdkText.EvaluationState(null));
        Assert.Equal("Not installed", ClientSdkText.InstallState("NotInstalled"));
        Assert.Equal("Installed", ClientSdkText.InstallState("Installed"));
        Assert.Equal("Unknown", ClientSdkText.InstallState(null));
        Assert.Equal("Compliant", ClientSdkText.BaselineStatus(1));
        Assert.Equal("Status 42", ClientSdkText.BaselineStatus(42));
    }
}

public class PieGeometryTests
{
    [Fact]
    public void Splits_by_share_from_twelve_oclock()
    {
        var w = PieGeometry.Wedges([new("a", 1, "#fff"), new("b", 3, "#000")], 10, 0, 0);
        Assert.Equal(2, w.Count);
        Assert.Equal(0.25, w[0].Share, 6);
        Assert.Equal(0, w[0].X0, 6);
        Assert.Equal(-10, w[0].Y0, 6);
        Assert.Equal(10, w[0].X1, 6);
        Assert.False(w[0].LargeArc);
        Assert.True(w[1].LargeArc);
    }

    [Fact]
    public void Handles_single_and_empty()
    {
        var one = PieGeometry.Wedges([new("a", 0, "#fff"), new("b", 5, "#000")], 10, 0, 0);
        Assert.Single(one);
        Assert.True(one[0].Full);
        Assert.Empty(PieGeometry.Wedges([new("a", 0, "#fff")], 10, 0, 0));
    }
}

public class LapsTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Local);
    private static LapsAdComputer C(long? win, long? leg) => new("PC", "CN=PC", win, leg, null, "Windows 11", "10.0");

    [Fact]
    public void Classifies_by_flavor_and_expiry()
    {
        Assert.Equal(LapsDashboard.Missing, LapsDashboard.Classify(C(null, null), Now).State);
        var ok = LapsDashboard.Classify(C(Now.AddDays(10).ToFileTime(), null), Now);
        Assert.Equal(LapsDashboard.Compliant, ok.State);
        Assert.Equal("Windows LAPS", ok.Flavor);
        Assert.Equal(LapsDashboard.TooFar, LapsDashboard.Classify(C(null, Now.AddDays(90).ToFileTime()), Now).State);
        var old = LapsDashboard.Classify(C(null, Now.AddDays(-2).ToFileTime()), Now);
        Assert.Equal(LapsDashboard.Overdue, old.State);
        Assert.Equal("Legacy LAPS", old.Flavor);
    }

    [Fact]
    public void Chart_slices_add_up_to_row_count()
    {
        var rows = new[]
        {
            LapsDashboard.Classify(C(Now.AddDays(5).ToFileTime(), null), Now),
            LapsDashboard.Classify(C(null, Now.AddDays(-5).ToFileTime()), Now),
            LapsDashboard.Classify(C(null, null), Now),
        };
        var charts = LapsDashboard.Charts(rows);
        Assert.Equal(3, charts.Count);
        Assert.All(charts, c => Assert.Equal(3, c.Total));
    }
}

public class RscIdTests
{
    [Fact]
    public void Validates_ids()
    {
        Assert.Equal("ScopeId_1/Application_2", RscIds.ApplicationId("ScopeId_1/Application_2"));
        Assert.Throws<ArgumentException>(() => RscIds.ApplicationId("a; calc"));
        Assert.Equal("3", RscIds.Revision("3"));
        Assert.Throws<ArgumentException>(() => RscIds.Revision("x"));
        Assert.Throws<ArgumentException>(() => RscIds.UpdateId("not-a-guid"));
        Assert.Equal("0b1f6f2c-1234-4c1a-9d3e-0123456789ab", RscIds.UpdateId("0b1f6f2c-1234-4c1a-9d3e-0123456789ab"));
    }
}

public class AuditTests
{
    [Fact]
    public void Writes_one_json_line_in_the_module_format()
    {
        var dir = Path.Combine(Path.GetTempPath(), "azr-audit-" + Guid.NewGuid());
        var e = Audit.Create("Install", ["PC01", ""], Risk.Change, Outcome.Success, null, new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc));
        Assert.Null(Audit.Write(e, dir));
        var line = File.ReadAllLines(Directory.GetFiles(dir).Single()).Single();
        Assert.Contains("\"action\":\"Install\"", line);
        Assert.Contains("\"targetCount\":1", line);
        Assert.Contains("\"risk\":\"Change\"", line);
        Assert.DoesNotContain("message", line);
        Directory.Delete(dir, true);
    }
}

public class TabularTests
{
    private sealed record Row(string Name, string InstallState, [property: HiddenColumn] string Id);

    [Fact]
    public void Splits_headers() { Assert.Equal("Install State", Tabular.Header("InstallState")); Assert.Equal("OS Version", Tabular.Header("OSVersion")); }

    [Fact]
    public void Filters_on_visible_columns_only()
    {
        var r = new Row("Chrome", "Installed", "secret-id");
        Assert.True(Tabular.Matches(r, "chro"));
        Assert.True(Tabular.Matches(r, ""));
        Assert.False(Tabular.Matches(r, "secret"));
    }

    [Fact]
    public void Csv_quotes_and_blocks_formulas()
    {
        var csv = Tabular.ToCsv([new Row("=cmd|' /C calc'!A0", "a,b", "x")]);
        var lines = csv.TrimEnd().Split(Environment.NewLine);
        Assert.Equal("Name,Install State", lines[0]);
        Assert.Equal("'=cmd|' /C calc'!A0,\"a,b\"", lines[1]);
    }
}
