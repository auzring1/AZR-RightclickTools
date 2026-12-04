using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using Azr.Core;
using Azr.Desktop.Windows;

namespace Azr.Desktop.Services;

/// <summary>The ConfigMgr site the console dashboards read from: the SMS Provider machine and the site code.</summary>
public sealed record SiteConnection(string Server, string SiteCode)
{
    public string Namespace => @"root\sms\site_" + SiteCode;
}

/// <summary>Finds the site: command line, then settings.json ("SiteServer", "SiteCode"), then asks once and remembers the answer.</summary>
public static class SiteSettings
{
    public static (string? Server, string? SiteCode) Load()
    {
        string? server = null, code = null;
        foreach (var path in ThemeManager.SettingsPaths())
        {
            try
            {
                if (!File.Exists(path)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("SiteServer", out var s) && s.GetString() is { Length: > 0 } sv) server = sv;
                if (doc.RootElement.TryGetProperty("SiteCode", out var c) && c.GetString() is { Length: > 0 } cv) code = cv;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { /* bad settings are ignored, as in the module */ }
        }
        return (server, code);
    }

    /// <summary>Writes SiteServer and SiteCode into the per-user settings file and keeps every other setting.</summary>
    public static void Save(SiteConnection site)
    {
        var path = ThemeManager.SettingsPaths().First();
        JsonObject root;
        try { root = File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject o ? o : []; }
        catch (JsonException) { root = []; }
        root["SiteServer"] = site.Server;
        root["SiteCode"] = site.SiteCode;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Resolves the site for a dashboard. Returns null when the person cancels the question.</summary>
    public static async Task<SiteConnection?> ResolveAsync(string? serverOverride = null, string? codeOverride = null, Window? owner = null)
    {
        var (server, code) = Load();
        server = serverOverride ?? server;
        code = codeOverride ?? code;
        if (server is null)
        {
            var answer = FormDialog.Show(owner, "Connect to your ConfigMgr site", "Connect",
            [
                new FormField("Site server (the computer that runs the SMS Provider)", string.Empty),
                new FormField("Remember this site", "Yes", ["Yes", "No"]),
            ], v => Validation.ComputerName(v[0].Trim()));
            if (answer is null) return null;
            server = Validation.ComputerName(answer[0].Trim());
            code = codeOverride ?? code;
            var found = await Discover(server, code);
            if (answer[1] == "Yes") Save(found);
            return found;
        }
        return await Discover(Validation.ComputerName(server), code);
    }

    /// <summary>Asks the site server which machine is the SMS Provider and which site it serves, so only the server name is needed.</summary>
    private static async Task<SiteConnection> Discover(string server, string? code)
    {
        if (code is not null) return new(server, Validation.SiteCode(code));
        using var client = await CimClient.ConnectAsync(server, CancellationToken.None);
        var loc = client.Query(@"root\sms", "SMS_ProviderLocation", CancellationToken.None, "ProviderForLocalSite = TRUE").FirstOrDefault()
            ?? throw new InvalidOperationException($"{server} does not have an SMS Provider. Use the name of your site server.");
        return new(loc.Str("Machine") is { Length: > 0 } m ? Validation.ComputerName(m) : server, Validation.SiteCode(loc.Str("SiteCode")));
    }
}
