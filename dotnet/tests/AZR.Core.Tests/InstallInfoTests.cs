using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public sealed class InstallInfoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "azr-installinfo-" + Guid.NewGuid().ToString("N"));

    public InstallInfoTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    private string Make(params string[] relative)
    {
        var path = Path.Combine([_root, .. relative]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void A_folder_that_is_not_the_setups_App_folder_is_not_an_installation()
    {
        var info = InstallInfo.Detect("1.2.3", Path.Combine(_root, "somewhere"));
        Assert.Null(info.InstallDir);
        Assert.Null(info.ConsoleDir);
        Assert.Equal(0, info.MenuFiles);
        Assert.Contains("running from a folder", info.Rows(null, null).Single(r => r.Key == "Install folder").Value);
    }

    [Fact]
    public void Finds_the_console_menu_and_icons_the_setup_left()
    {
        var install = Path.Combine(_root, "AZR");
        var console = Path.Combine(_root, "AdminConsole");
        Make("AZR", "Actions.psd1");
        Make("AZR", "App", "AZR.exe");
        File.WriteAllText(Path.Combine(install, "console-dir.txt"), console + "\r\n");
        Make("AdminConsole", "XmlStorage", "Extensions", "Actions", "aaa", "AZR-RightClickTools.xml");
        Make("AdminConsole", "XmlStorage", "Extensions", "Actions", "bbb", "AZR-RightClickTools.xml");
        Make("AdminConsole", "XmlStorage", "Extensions", "Actions", "bbb", "Other.xml");
        Make("AdminConsole", "bin", "AZRIcons.dll");

        var info = InstallInfo.Detect("0.6.0", Path.Combine(install, "App"));

        Assert.Equal(install, info.InstallDir);
        Assert.Equal(console, info.ConsoleDir);
        Assert.Equal(2, info.MenuFiles);
        Assert.True(info.IconsInstalled);
        var rows = info.Rows("SITE01", "ABC").ToDictionary(r => r.Key, r => r.Value);
        Assert.Equal("Added to 2 console folders", rows["Console menu"]);
        Assert.Equal("Installed", rows["Menu icons"]);
        Assert.Equal("SITE01", rows["Site server"]);
        Assert.Equal("ABC", rows["Site code"]);
    }

    [Fact]
    public void Says_so_when_the_menu_is_missing_and_icons_are_not_installed()
    {
        var console = Path.Combine(_root, "Console");
        Directory.CreateDirectory(console);
        Make("AZR", "Actions.psd1");
        File.WriteAllText(Path.Combine(_root, "AZR", "console-dir.txt"), console);
        var rows = InstallInfo.Detect("0.6.0", Path.Combine(_root, "AZR", "App")).Rows(null, null).ToDictionary(r => r.Key, r => r.Value);
        Assert.StartsWith("Not added", rows["Console menu"]);
        Assert.StartsWith("Not installed", rows["Menu icons"]);
        Assert.StartsWith("Not set", rows["Site server"]);
    }

    [Fact]
    public void A_marker_with_control_characters_is_ignored()
    {
        Make("AZR", "Actions.psd1");
        File.WriteAllText(Path.Combine(_root, "AZR", "console-dir.txt"), "C:\\x\u0007y");
        Assert.Null(InstallInfo.Detect("1", Path.Combine(_root, "AZR", "App")).ConsoleDir);
    }
}

public sealed class SettingsFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "azr-settings-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Keeps_other_keys_sets_new_ones_and_removes_empty_ones()
    {
        var path = Path.Combine(_dir, "sub", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{"Theme":"Dark","SiteCode":"OLD","Other":"keep"}""");
        SettingsFile.Merge(path, [new("SiteServer", " SITE01 "), new("SiteCode", ""), new("Theme", "Light")]);
        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        Assert.Equal("SITE01", json.GetProperty("SiteServer").GetString());
        Assert.Equal("Light", json.GetProperty("Theme").GetString());
        Assert.Equal("keep", json.GetProperty("Other").GetString());
        Assert.False(json.TryGetProperty("SiteCode", out _));
    }

    [Fact]
    public void Creates_the_file_and_folder_and_replaces_a_broken_file()
    {
        var path = Path.Combine(_dir, "new", "settings.json");
        SettingsFile.Merge(path, [new("SiteServer", "S1")]);
        Assert.Contains("S1", File.ReadAllText(path));
        File.WriteAllText(path, "{ not json");
        SettingsFile.Merge(path, [new("SiteServer", "S2")]);
        Assert.Contains("S2", File.ReadAllText(path));
    }
}
