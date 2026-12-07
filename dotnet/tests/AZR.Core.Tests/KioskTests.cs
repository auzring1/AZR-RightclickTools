using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class UwfTextTests
{
    [Theory]
    [InlineData(true, true, "On")]
    [InlineData(false, false, "Off")]
    [InlineData(false, true, "Turns on after restart")]
    [InlineData(true, false, "Turns off after restart")]
    public void Filter_state(bool now, bool next, string expected) => Assert.Equal(expected, UwfText.FilterState(now, next));

    [Fact]
    public void Volume_change_text()
    {
        Assert.Equal("None", UwfText.VolumeChange(true, true));
        Assert.Equal("Protected after restart", UwfText.VolumeChange(false, true));
        Assert.Equal("Unprotected after restart", UwfText.VolumeChange(true, false));
    }

    [Theory]
    [InlineData(0, "RAM")]
    [InlineData(1, "Disk")]
    [InlineData(7, "Unknown")]
    public void Overlay_type(int t, string expected) => Assert.Equal(expected, UwfText.OverlayType(t));

    [Fact]
    public void Sizes_are_readable()
    {
        Assert.Equal("512 MB", UwfText.Mb(512));
        Assert.Equal("2 GB", UwfText.Mb(2048));
        Assert.Equal("1.5 GB", UwfText.Mb(1536));
        Assert.Equal("Unknown", UwfText.Mb(null));
    }

    [Theory]
    [InlineData("c:", "C:")]
    [InlineData("D:\\", "D:")]
    public void Drives(string input, string expected) => Assert.Equal(expected, UwfText.Drive(input));

    [Theory]
    [InlineData("C")]
    [InlineData("C:\\Windows")]
    [InlineData("")]
    public void Bad_drives(string input) => Assert.Throws<ArgumentException>(() => UwfText.Drive(input));

    [Fact]
    public void File_exclusion_drops_the_drive_letter()
    {
        var (drive, path) = UwfText.FileExclusion(@"c:\ProgramData\Contoso\Logs\");
        Assert.Equal("C:", drive);
        Assert.Equal(@"\ProgramData\Contoso\Logs", path);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"\\server\share\x")]
    [InlineData(@"C:\a\..\b")]
    [InlineData("relative\\path")]
    public void File_exclusion_rejects(string input) => Assert.Throws<ArgumentException>(() => UwfText.FileExclusion(input));

    [Fact]
    public void System_folders_are_flagged()
    {
        Assert.True(UwfText.IsSystemFolder(@"\Windows"));
        Assert.True(UwfText.IsSystemFolder(@"\windows\system32"));
        Assert.False(UwfText.IsSystemFolder(@"\Windows\Temp"));
    }

    [Theory]
    [InlineData(@"HKLM\SOFTWARE\Contoso", @"HKEY_LOCAL_MACHINE\SOFTWARE\Contoso")]
    [InlineData(@"hkey_local_machine\SOFTWARE\Contoso\", @"HKEY_LOCAL_MACHINE\SOFTWARE\Contoso")]
    public void Registry_exclusions(string input, string expected) => Assert.Equal(expected, UwfText.RegistryExclusion(input));

    [Theory]
    [InlineData(@"HKCU\Software\x")]
    [InlineData(@"HKLM")]
    [InlineData(@"HKLM\")]
    [InlineData(@"HKLM\SOFTWARE\..\SYSTEM")]
    [InlineData(@"HKLM\SOFTWARE\a*b")]
    [InlineData("")]
    public void Registry_exclusions_rejected(string input) => Assert.Throws<ArgumentException>(() => UwfText.RegistryExclusion(input));

    [Fact]
    public void Charts_count_volumes()
    {
        var rows = DemoData.KioskVolumes();
        var chart = UwfText.VolumeCharts(rows)[0];
        Assert.Equal(1, chart.Slices.Single(s => s.Label == "Protected").Value);
        Assert.Equal(1, chart.Slices.Single(s => s.Label == "Changing at restart").Value);
    }

    [Fact]
    public void Kiosk_page_needs_a_computer()
    {
        Assert.Equal(AzrPage.Kiosk, LaunchOptions.Parse(["--page", "kiosk", "--computer", "KIOSK01"]).Page);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "kiosk"]));
    }
}
