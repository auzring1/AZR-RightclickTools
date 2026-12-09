using System.Text.Json;
using System.Text.Json.Nodes;

namespace Azr.Core;

/// <summary>
/// What the Welcome window shows about this installation: where AZR Tools is installed, which ConfigMgr console it added its menu to, and whether the
/// menu and its icons are in place. It reads the files the setup program leaves (console-dir.txt, the menu XML, AZRIcons.dll); nothing is guessed.
/// </summary>
public sealed record InstallInfo(string Version, string? InstallDir, string? ConsoleDir, int MenuFiles, bool IconsInstalled)
{
    /// <summary>The marker file the setup program writes next to the install folder's contents.</summary>
    public const string ConsoleMarker = "console-dir.txt";

    /// <param name="appDirectory">The folder AZR.exe runs from. The setup puts it in <c>&lt;install&gt;\App</c>.</param>
    public static InstallInfo Detect(string version, string appDirectory)
    {
        string? install = null, console = null;
        var parent = Directory.GetParent(appDirectory.TrimEnd('\\', '/'))?.FullName;
        if (parent is not null && string.Equals(Path.GetFileName(appDirectory.TrimEnd('\\', '/')), "App", StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(parent, "Actions.psd1")))
        {
            install = parent;
            var marker = Path.Combine(parent, ConsoleMarker);
            if (File.Exists(marker))
            {
                var text = File.ReadAllText(marker).Trim();
                if (text.Length > 0 && !text.Any(char.IsControl)) console = text;
            }
        }
        var menu = 0;
        var icons = false;
        if (console is not null && Directory.Exists(console))
        {
            var actions = Path.Combine(console, "XmlStorage", "Extensions", "Actions");
            if (Directory.Exists(actions)) menu = Directory.EnumerateFiles(actions, "AZR-RightClickTools.xml", SearchOption.AllDirectories).Count();
            icons = File.Exists(Path.Combine(console, "bin", "AZRIcons.dll"));
        }
        return new InstallInfo(version, install, console, menu, icons);
    }

    /// <summary>Label and value pairs, in the order the window lists them. The values are short sentences a person can read at a glance.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Rows(string? siteServer, string? siteCode)
    {
        var rows = new List<KeyValuePair<string, string>>
        {
            new("Version", Version),
            new("Install folder", InstallDir ?? "Not installed with the setup program (running from a folder)"),
            new("ConfigMgr console", ConsoleDir ?? "Not known (the setup did not record one)"),
            new("Console menu", ConsoleDir is null ? "Unknown" : MenuFiles > 0 ? $"Added to {MenuFiles} console folder{(MenuFiles == 1 ? "" : "s")}" : "Not added. Run the setup again"),
            new("Menu icons", ConsoleDir is null ? "Unknown" : IconsInstalled ? "Installed" : "Not installed (the menu works without them)"),
            new("Site server", string.IsNullOrWhiteSpace(siteServer) ? "Not set (asked when a dashboard opens)" : siteServer!),
            new("Site code", string.IsNullOrWhiteSpace(siteCode) ? "Found from the site server" : siteCode!),
        };
        return rows;
    }
}

/// <summary>Reads and writes the per-user settings.json without losing the keys it does not know about.</summary>
public static class SettingsFile
{
    /// <summary>Sets (or, for a null or empty value, removes) the given keys and writes the file. Returns the text written.</summary>
    public static string Merge(string path, IEnumerable<KeyValuePair<string, string?>> values)
    {
        JsonObject root;
        try { root = File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject o ? o : []; }
        catch (JsonException) { root = []; }
        foreach (var (key, value) in values)
        {
            if (string.IsNullOrWhiteSpace(value)) root.Remove(key);
            else root[key] = value.Trim();
        }
        var text = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, text);
        return text;
    }
}
