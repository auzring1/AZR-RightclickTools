using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class RemotePathTests
{
    [Theory]
    [InlineData(@"c:\windows\ccm\logs", @"C:\windows\ccm\logs")]
    [InlineData("C:", @"C:\")]
    [InlineData(@"C:\Windows\\Temp\", @"C:\Windows\Temp")]
    [InlineData("d:/data/x", @"D:\data\x")]
    public void Normalizes(string input, string expected) => Assert.Equal(expected, RemotePaths.Normalize(input));

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData(@"Windows\Temp")]
    [InlineData(@"C:\Windows\..\Users")]
    [InlineData(@"C:\a|b")]
    [InlineData("")]
    public void Rejects(string input) => Assert.Throws<ArgumentException>(() => RemotePaths.Normalize(input));

    [Fact]
    public void Builds_admin_share_paths()
    {
        Assert.Equal(@"\\PC01\C$\Windows\CCM\Logs", RemotePaths.ToUnc("PC01", @"C:\Windows\CCM\Logs"));
        Assert.Equal(@"\\PC01\D$", RemotePaths.ToUnc("PC01", @"D:\"));
        Assert.Throws<ArgumentException>(() => RemotePaths.ToUnc("PC01 & x", @"C:\"));
    }

    [Fact]
    public void Parent_and_combine()
    {
        Assert.Equal(@"C:\Windows", RemotePaths.Parent(@"C:\Windows\Temp"));
        Assert.Equal(@"C:\", RemotePaths.Parent(@"C:\Windows"));
        Assert.Null(RemotePaths.Parent(@"C:\"));
        Assert.Equal(@"C:\Windows\a.log", RemotePaths.Combine(@"C:\Windows", "a.log"));
        Assert.Equal(@"C:\a.log", RemotePaths.Combine(@"C:\", "a.log"));
        Assert.Throws<ArgumentException>(() => RemotePaths.Combine(@"C:\Windows", ".."));
        Assert.Throws<ArgumentException>(() => RemotePaths.Combine(@"C:\Windows", @"x\y"));
    }

    [Fact]
    public void Sizes() => Assert.Equal("512 B", RemotePaths.Size(512));
}

public class RegistryTests
{
    [Theory]
    [InlineData(@"HKLM\SOFTWARE\Microsoft", RegHive.HKEY_LOCAL_MACHINE, @"SOFTWARE\Microsoft")]
    [InlineData(@"Computer\HKEY_LOCAL_MACHINE\SOFTWARE\", RegHive.HKEY_LOCAL_MACHINE, "SOFTWARE")]
    [InlineData("HKU", RegHive.HKEY_USERS, "")]
    [InlineData(@"hkcr:\.log", RegHive.HKEY_CLASSES_ROOT, ".log")]
    public void Parses_paths(string text, RegHive hive, string sub)
    {
        var p = RegPath.Parse(text);
        Assert.Equal(hive, p.Hive);
        Assert.Equal(sub, p.SubKey);
    }

    [Fact]
    public void Rejects_unknown_hive_and_bad_key_names()
    {
        Assert.Throws<ArgumentException>(() => RegPath.Parse(@"HKCU\Software"));
        Assert.Throws<ArgumentException>(() => RegPath.Parse(@"HKLM\X").Child(@"a\b"));
    }

    [Fact]
    public void Parent_and_text()
    {
        var p = RegPath.Parse(@"HKLM\SOFTWARE\Microsoft");
        Assert.Equal(@"HKEY_LOCAL_MACHINE\SOFTWARE", p.Parent!.ToString());
        Assert.Equal("HKEY_LOCAL_MACHINE", p.Parent!.Parent!.ToString());
        Assert.Null(p.Parent!.Parent!.Parent);
    }

    [Fact]
    public void Formats_values_like_regedit()
    {
        Assert.Equal("0x0000000a (10)", RegistryText.Format(RegKind.DWord, 10u));
        Assert.Equal("41 5a 52", RegistryText.Format(RegKind.Binary, new byte[] { 0x41, 0x5a, 0x52 }));
        Assert.Equal("a | b", RegistryText.Format(RegKind.MultiString, new[] { "a", "b" }));
        Assert.Equal("(value not set)", RegistryText.Format(RegKind.String, null));
    }

    [Fact]
    public void Parses_input_and_round_trips()
    {
        Assert.Equal(255u, RegistryText.ParseData(RegKind.DWord, "0xff"));
        Assert.Equal(10u, RegistryText.ParseData(RegKind.DWord, "10"));
        Assert.Throws<ArgumentException>(() => RegistryText.ParseData(RegKind.DWord, "4294967296"));
        Assert.Throws<ArgumentException>(() => RegistryText.ParseData(RegKind.DWord, "-1"));
        Assert.Equal(new[] { "a", "b" }, (string[])RegistryText.ParseData(RegKind.MultiString, "a\r\nb"));
        Assert.Equal(new byte[] { 0x41, 0x5a }, (byte[])RegistryText.ParseData(RegKind.Binary, "41 5a"));
        var bytes = new byte[] { 1, 2, 255 };
        Assert.Equal(bytes, (byte[])RegistryText.ParseData(RegKind.Binary, RegistryText.EditText(RegKind.Binary, bytes)));
        Assert.Equal(RegKind.QWord, RegistryText.ParseKind("reg_qword"));
    }
}

public class EventQueryTests
{
    [Fact]
    public void Builds_xpath()
    {
        Assert.Equal("*", EventQueryBuilder.XPath(EventLevels.All, null));
        Assert.Equal("*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= 3600000]]]",
            EventQueryBuilder.XPath(EventLevels.Critical | EventLevels.Error, TimeSpan.FromHours(1)));
        Assert.Equal("*[System[(Level=4 or Level=0)]]", EventQueryBuilder.XPath(EventLevels.Information, null));
    }

    [Theory]
    [InlineData("System")]
    [InlineData("Microsoft-Windows-TaskScheduler/Operational")]
    public void Accepts_log_names(string name) => Assert.Equal(name, EventQueryBuilder.LogName(name));

    [Theory]
    [InlineData("System' or 1=1")]
    [InlineData("a\"b")]
    [InlineData("")]
    public void Rejects_log_names(string name) => Assert.Throws<ArgumentException>(() => EventQueryBuilder.LogName(name));

    [Fact]
    public void Text_and_charts()
    {
        Assert.Equal("Information", EventQueryBuilder.LevelName(0));
        Assert.Equal("Audit Failure", EventQueryBuilder.ClassicType(5));
        Assert.Equal("first", EventQueryBuilder.FirstLine("first\r\nsecond"));
        Assert.Equal("20261203173000.000000+000", EventQueryBuilder.Dmtf(new DateTime(2026, 12, 3, 17, 30, 0, DateTimeKind.Utc)));
        var charts = EventQueryBuilder.Charts(DemoData.Events("System"));
        Assert.Equal(9, charts[0].Total);
        Assert.Equal("Microsoft-Windows-DNS-Client", charts[1].Slices[0].Label);
    }

    [Theory]
    [InlineData("files", AzrPage.FileExplorer)]
    [InlineData("registry", AzrPage.Registry)]
    [InlineData("events", AzrPage.EventViewer)]
    public void Pages_need_a_computer(string page, AzrPage expected)
    {
        Assert.Equal(expected, LaunchOptions.Parse(["--page", page, "--computer", "PC01"]).Page);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", page]));
    }
}
