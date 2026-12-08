using System.Globalization;
using System.Text.RegularExpressions;

namespace Azr.Core;

// ---------- BitLocker compliance ----------

/// <summary>One BitLocker volume as ConfigMgr hardware inventory reports it (SMS_G_System_ENCRYPTABLE_VOLUME).</summary>
public sealed record InventoryVolume(string Drive, int? ProtectionStatus, int? ConversionStatus, int? EncryptionMethod);

public sealed record BitLockerRow(string Name, string State, string Drive, string Encryption, string Method, string KeyInAD, string? OS);

public static class BitLockerDashboard
{
    public const string Compliant = "Protected + key in AD", NoKey = "Protected, no key", Working = "In progress",
        Off = "Not protected", Unknown = "No inventory";

    public static string MethodText(int? m) => m switch
    {
        0 => "None",
        1 => "AES 128 with diffuser",
        2 => "AES 256 with diffuser",
        3 => "AES 128",
        4 => "AES 256",
        5 => "Hardware",
        6 => "XTS-AES 128",
        7 => "XTS-AES 256",
        null => "Unknown",
        _ => "Other (" + m.Value.ToString(CultureInfo.InvariantCulture) + ")",
    };

    public static string ConversionText(int? c) => c switch
    {
        0 => "Fully decrypted",
        1 => "Fully encrypted",
        2 => "Encryption in progress",
        3 => "Decryption in progress",
        4 => "Encryption paused",
        5 => "Decryption paused",
        null => "Unknown",
        _ => "Other",
    };

    /// <summary>The operating system volume: C: when present, otherwise the first drive letter.</summary>
    public static InventoryVolume? OsVolume(IReadOnlyCollection<InventoryVolume> volumes) =>
        volumes.FirstOrDefault(v => string.Equals(v.Drive, "C:", StringComparison.OrdinalIgnoreCase)) ?? volumes.OrderBy(v => v.Drive, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

    public static BitLockerRow Classify(string name, string? os, IReadOnlyCollection<InventoryVolume> volumes, bool keyInAd)
    {
        var v = OsVolume(volumes);
        var key = keyInAd ? "Yes" : "No";
        if (v is null) return new(name, Unknown, string.Empty, "Unknown", "Unknown", key, os);
        var encrypted = v.ConversionStatus == 1;
        var working = v.ConversionStatus is 2 or 3 or 4 or 5;
        var protectedNow = v.ProtectionStatus == 1;
        var state = working ? Working
            : encrypted && protectedNow ? (keyInAd ? Compliant : NoKey)
            : Off;
        return new(name, state, v.Drive, ConversionText(v.ConversionStatus), MethodText(v.EncryptionMethod), key, os);
    }

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<BitLockerRow> rows)
    {
        int Count(Func<BitLockerRow, bool> p) => rows.Count(p);
        return
        [
            new("BitLocker state",
            [
                new(Compliant, Count(r => r.State == Compliant), Palette.Green),
                new(NoKey, Count(r => r.State == NoKey), Palette.Red),
                new(Working, Count(r => r.State == Working), Palette.Amber),
                new(Off, Count(r => r.State == Off), Palette.Violet),
                new(Unknown, Count(r => r.State == Unknown), Palette.Slate),
            ]),
            new("Key in AD",
            [
                new("Yes", Count(r => r.KeyInAD == "Yes"), Palette.Indigo),
                new("No", Count(r => r.KeyInAD == "No"), Palette.Red),
            ]),
            new("Encryption method",
            [
                new("XTS-AES 256", Count(r => r.Method == "XTS-AES 256"), Palette.Indigo),
                new("XTS-AES 128", Count(r => r.Method == "XTS-AES 128"), Palette.Blue),
                new("Older or other", Count(r => r.Encryption != "Fully decrypted" && r.Method is not ("XTS-AES 256" or "XTS-AES 128" or "Unknown" or "None")), Palette.Amber),
                new("Not encrypted", Count(r => r.Encryption is "Fully decrypted" or "Unknown"), Palette.Slate),
            ]),
        ];
    }
}

// ---------- Software update deployment status ----------

/// <summary>One software update deployment summary (SMS_DeploymentSummary with FeatureType 5).</summary>
public sealed record UpdateDeploymentRow(
    string Name, string Collection, int Targeted, int Success, int InProgress, int Errors, int Unknown, double CompliancePercent, DateTime? Deadline,
    [property: HiddenColumn] string DeploymentId)
{
    public int NotCompliant => Targeted - Success;
}

public sealed record UpdateDeviceRow(string Device, string Deployment, string Status, DateTime? StatusTime, [property: HiddenColumn] string? ResourceId);

public static class UpdateStatusDashboard
{
    public static UpdateDeploymentRow Deployment(string name, string collection, int targeted, int success, int inProgress, int errors, int unknown, DateTime? deadline, string id)
    {
        var total = Math.Max(targeted, success + inProgress + errors + unknown);
        var pct = total <= 0 ? 0 : Math.Round(100.0 * success / total, 1);
        return new(name, collection, total, success, inProgress, errors, unknown, pct, deadline, id);
    }

    /// <summary>Status types of SMS_SUMDeploymentAssetDetails.</summary>
    public static string StatusText(int? statusType) => statusType switch
    {
        1 => "Compliant",
        2 => "In progress",
        3 => "Requirements not met",
        4 => "Unknown",
        5 => "Error",
        _ => "Unknown",
    };

    public static bool NeedsAttention(string status) => status is "Error" or "Unknown" or "In progress";

    public static IReadOnlyList<ChartSpec> DeploymentCharts(IReadOnlyCollection<UpdateDeploymentRow> rows) =>
    [
        new("Devices by update state",
        [
            new("Compliant", rows.Sum(r => r.Success), Palette.Green),
            new("In progress", rows.Sum(r => r.InProgress), Palette.Amber),
            new("Error", rows.Sum(r => r.Errors), Palette.Red),
            new("Unknown", rows.Sum(r => r.Unknown), Palette.Slate),
        ]),
        new("Deployments by compliance",
        [
            new("95% or more", rows.Count(r => r.CompliancePercent >= 95), Palette.Green),
            new("80 to 95%", rows.Count(r => r.CompliancePercent is >= 80 and < 95), Palette.Amber),
            new("Below 80%", rows.Count(r => r.CompliancePercent < 80), Palette.Red),
        ]),
    ];

    public static IReadOnlyList<ChartSpec> DeviceCharts(IReadOnlyCollection<UpdateDeviceRow> rows) =>
    [
        new("Devices by status",
        [
            new("Compliant", rows.Count(r => r.Status == "Compliant"), Palette.Green),
            new("In progress", rows.Count(r => r.Status == "In progress"), Palette.Amber),
            new("Requirements not met", rows.Count(r => r.Status == "Requirements not met"), Palette.Violet),
            new("Error", rows.Count(r => r.Status == "Error"), Palette.Red),
            new("Unknown", rows.Count(r => r.Status == "Unknown"), Palette.Slate),
        ]),
    ];
}

// ---------- Active Directory cleanup ----------

public sealed record AdComputer(string Name, bool Enabled, DateTime? LastLogon, DateTime? PasswordLastSet, string DistinguishedName, string? OS);

public sealed record CmDevice(string Name, long ResourceId, bool HasClient, DateTime? LastLogon, string? OS);

public sealed record CleanupRow(
    string Name, string State, string InAD, string InConfigMgr, string Client, int? DaysSinceActivity, string? OS,
    [property: HiddenColumn] string? DistinguishedName, [property: HiddenColumn] long? ResourceId, [property: HiddenColumn] bool AdEnabled);

public static class AdCleanupDashboard
{
    public const string Healthy = "In both, active", Stale = "Stale", OnlyAd = "Only in Active Directory", OnlyCm = "Only in ConfigMgr", DisabledAd = "Disabled in AD, still in ConfigMgr";

    /// <summary>Matches AD computers with ConfigMgr devices by name (case-insensitive) and classifies each.</summary>
    public static List<CleanupRow> Compare(IEnumerable<AdComputer> ad, IEnumerable<CmDevice> cm, DateTime now, int staleDays)
    {
        var adByName = ad.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var cmByName = cm.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var rows = new List<CleanupRow>();
        foreach (var name in adByName.Keys.Union(cmByName.Keys, StringComparer.OrdinalIgnoreCase))
        {
            adByName.TryGetValue(name, out var a);
            cmByName.TryGetValue(name, out var c);
            var activity = Latest(a?.LastLogon, a?.PasswordLastSet, c?.LastLogon);
            int? days = activity is null ? null : Math.Max(0, (int)(now - activity.Value).TotalDays);
            var state = a is null ? OnlyCm
                : c is null ? OnlyAd
                : !a.Enabled ? DisabledAd
                : days is null || days > staleDays ? Stale
                : Healthy;
            rows.Add(new CleanupRow(a?.Name ?? c!.Name, state, a is null ? "No" : a.Enabled ? "Yes" : "Disabled", c is null ? "No" : "Yes",
                c is null ? "-" : c.HasClient ? "Installed" : "No client", days, a?.OS ?? c?.OS, a?.DistinguishedName, c?.ResourceId, a?.Enabled ?? false));
        }
        return rows.OrderBy(r => r.State == Healthy).ThenBy(r => r.State).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static DateTime? Latest(params DateTime?[] values)
    {
        DateTime? best = null;
        foreach (var v in values)
            if (v is { } d && d.Year > 1700 && (best is null || d > best)) best = d;
        return best;
    }

    /// <summary>Only objects that are clearly not in use may be removed from here: never "In both, active".</summary>
    public static bool MayClean(CleanupRow row) => row.State != Healthy;

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<CleanupRow> rows)
    {
        int Count(Func<CleanupRow, bool> p) => rows.Count(p);
        return
        [
            new("Where the computers are",
            [
                new(Healthy, Count(r => r.State == Healthy), Palette.Green),
                new(Stale, Count(r => r.State == Stale), Palette.Amber),
                new(OnlyAd, Count(r => r.State == OnlyAd), Palette.Violet),
                new(OnlyCm, Count(r => r.State == OnlyCm), Palette.Red),
                new(DisabledAd, Count(r => r.State == DisabledAd), Palette.Slate),
            ]),
            new("ConfigMgr client",
            [
                new("Client installed", Count(r => r.Client == "Installed"), Palette.Indigo),
                new("In ConfigMgr, no client", Count(r => r.Client == "No client"), Palette.Amber),
                new("Not in ConfigMgr", Count(r => r.Client == "-"), Palette.Slate),
            ]),
        ];
    }
}

// ---------- Content distribution ----------

public sealed record DistributionPointRow(string Name, string Site, int Installed, int InProgress, int Errors, int Unknown, string Health);

public sealed record ContentRow(string DistributionPoint, string PackageId, string Package, string State, string Detail, DateTime? Updated,
    [property: HiddenColumn] string ServerNalPath, [property: HiddenColumn] int StateCode);

public static class ContentDashboard
{
    public static string StateText(int? s) => s switch
    {
        0 => "Installed",
        1 => "Install pending",
        2 => "Install retrying",
        3 => "Install failed",
        4 => "Removal pending",
        5 => "Removal retrying",
        6 => "Removal failed",
        7 => "Content updating",
        8 => "Content monitoring",
        _ => "Unknown",
    };

    public static bool IsFailed(int state) => state is 2 or 3 or 5 or 6;

    public static bool IsPending(int state) => state is 1 or 4 or 7 or 8;

    public static string Health(int errors, int inProgress, int unknown) => errors > 0 ? "Errors" : inProgress > 0 ? "In progress" : unknown > 0 ? "Unknown content" : "Healthy";

    private static readonly Regex NalHost = new(@"\\\\([^\\""\]]+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The server name in a ServerNALPath such as <c>["Display=\\DP01.contoso.com\"]MSWNET:["SMS_SiteCode=ABC"]\\DP01.contoso.com\</c>.</summary>
    public static string ServerName(string? nal)
    {
        if (string.IsNullOrWhiteSpace(nal)) return "?";
        var m = NalHost.Match(nal);
        return m.Success ? m.Groups[1].Value : nal;
    }

    private static readonly Regex PackageIdRx = new("^[A-Za-z0-9]{8}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>ConfigMgr package, application and update package IDs are 8 letters or digits (site code plus a number).</summary>
    public static string PackageId(string? v) => v is not null && PackageIdRx.IsMatch(v) ? v.ToUpperInvariant() : throw new ArgumentException($"'{v}' is not a package ID.");

    public static IReadOnlyList<ChartSpec> PointCharts(IReadOnlyCollection<DistributionPointRow> rows) =>
    [
        new("Distribution point health",
        [
            new("Healthy", rows.Count(r => r.Health == "Healthy"), Palette.Green),
            new("In progress", rows.Count(r => r.Health == "In progress"), Palette.Amber),
            new("Errors", rows.Count(r => r.Health == "Errors"), Palette.Red),
            new("Unknown content", rows.Count(r => r.Health == "Unknown content"), Palette.Slate),
        ]),
        new("Content items",
        [
            new("Installed", rows.Sum(r => r.Installed), Palette.Green),
            new("In progress", rows.Sum(r => r.InProgress), Palette.Amber),
            new("Failed", rows.Sum(r => r.Errors), Palette.Red),
            new("Unknown", rows.Sum(r => r.Unknown), Palette.Slate),
        ]),
    ];

    public static IReadOnlyList<ChartSpec> ContentCharts(IReadOnlyCollection<ContentRow> rows) =>
    [
        new("Content that is not installed",
        [
            new("Failed or retrying", rows.Count(r => IsFailed(r.StateCode)), Palette.Red),
            new("Pending or updating", rows.Count(r => IsPending(r.StateCode)), Palette.Amber),
        ]),
    ];
}

// ---------- Hardware and firmware audit ----------

public sealed record HardwareInput(string Name, string? OS, string? Manufacturer, string? Model, int[] ChassisTypes, string? BiosVersion, DateTime? BiosDate,
    bool? Uefi, bool? SecureBoot, string? TpmVersion);

public sealed record HardwareRow(string Name, string Manufacturer, string Model, string Chassis, string Bios, DateOnly? BiosDate, string BiosAge, string Boot, string SecureBoot, string Tpm, string? OS);

public static class HardwareDashboard
{
    public static string Chassis(IEnumerable<int> types)
    {
        foreach (var t in types)
        {
            var text = t switch
            {
                3 or 4 or 5 or 6 or 7 or 15 or 16 => "Desktop",
                13 or 35 or 36 => "All-in-one or mini PC",
                8 or 9 or 10 or 14 => "Laptop",
                11 or 30 or 31 or 32 => "Tablet or 2-in-1",
                17 or 23 or 25 => "Server",
                1 => "Virtual or other",
                _ => null,
            };
            if (text is not null) return text;
        }
        return "Unknown";
    }

    /// <summary>"Microsoft Corporation" becomes "Microsoft", "Dell Inc." becomes "Dell" (chart labels only).</summary>
    public static string ShortVendor(string v)
    {
        foreach (var suffix in new[] { ", Inc.", " Inc.", " Corporation", " Corp.", " Ltd.", " Co., Ltd." })
            if (v.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && v.Length > suffix.Length) return v[..^suffix.Length];
        return v;
    }

    public static string Cleaned(string? v) => string.IsNullOrWhiteSpace(v) || v.Contains("To Be Filled", StringComparison.OrdinalIgnoreCase) ? "Unknown" : v.Trim();

    public static HardwareRow Build(HardwareInput h, DateTime now) => new(h.Name, Cleaned(h.Manufacturer), Cleaned(h.Model), Chassis(h.ChassisTypes), Cleaned(h.BiosVersion),
        h.BiosDate is { } bd && bd.Year >= 1990 ? DateOnly.FromDateTime(bd) : null, BiosAge(h.BiosDate, now),
        h.Uefi is null ? "Unknown" : h.Uefi.Value ? "UEFI" : "Legacy BIOS",
        h.SecureBoot is null ? "Unknown" : h.SecureBoot.Value ? "On" : "Off",
        string.IsNullOrWhiteSpace(h.TpmVersion) ? "None or unknown" : h.TpmVersion.Split(',')[0].Trim(),
        h.OS);

    public static string BiosAge(DateTime? date, DateTime now)
    {
        if (date is null || date.Value.Year < 1990) return "Unknown";
        var years = (now - date.Value).TotalDays / 365.25;
        return years < 2 ? "Under 2 years" : years < 4 ? "2 to 4 years" : years < 6 ? "4 to 6 years" : "Over 6 years";
    }

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<HardwareRow> rows)
    {
        int Count(Func<HardwareRow, bool> p) => rows.Count(p);
        var colors = new[] { Palette.Indigo, Palette.Blue, Palette.Violet, Palette.Amber, Palette.Green };
        var top = rows.GroupBy(r => ShortVendor(r.Manufacturer)).OrderByDescending(g => g.Count()).Take(4).ToList();
        var topSlices = top.Select((g, i) => new ChartSlice(g.Key, g.Count(), colors[i])).ToList();
        var other = rows.Count - top.Sum(g => g.Count());
        if (other > 0) topSlices.Add(new("Other", other, Palette.Slate));
        return
        [
            new("Manufacturer", topSlices),
            new("Chassis",
            [
                new("Laptop", Count(r => r.Chassis == "Laptop"), Palette.Indigo),
                new("Desktop", Count(r => r.Chassis is "Desktop" or "All-in-one or mini PC"), Palette.Blue),
                new("Tablet or 2-in-1", Count(r => r.Chassis == "Tablet or 2-in-1"), Palette.Amber),
                new("Server", Count(r => r.Chassis == "Server"), Palette.Green),
                new("Other", Count(r => r.Chassis is "Virtual or other" or "Unknown"), Palette.Slate),
            ]),
            new("Secure Boot",
            [
                new("On", Count(r => r.Boot == "UEFI" && r.SecureBoot == "On"), Palette.Green),
                new("Off (UEFI)", Count(r => r.Boot == "UEFI" && r.SecureBoot != "On"), Palette.Amber),
                new("Legacy BIOS", Count(r => r.Boot == "Legacy BIOS"), Palette.Red),
                new("Unknown", Count(r => r.Boot == "Unknown"), Palette.Slate),
            ]),
        ];
    }
}

/// <summary>
/// Reads values the way ConfigMgr hardware inventory stores them. The classes are not consistent: one site returns a chassis type as a
/// number array, another as text, and Secure Boot as a boolean, a number or "True".
/// </summary>
public static partial class InventoryValues
{
    public static int[] Ints(object? value)
    {
        switch (value)
        {
            case null: return [];
            case string s: return Digits().Matches(s).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
            case Array a: return a.Cast<object?>().SelectMany(Ints).ToArray();
            case IConvertible c:
                try { return [Convert.ToInt32(c, CultureInfo.InvariantCulture)]; }
                catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException) { return []; }
            default: return [];
        }
    }

    public static bool? Bool(object? value) => value switch
    {
        null => null,
        bool b => b,
        string s when s.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || s.Trim() == "1" => true,
        string s when s.Trim().Equals("false", StringComparison.OrdinalIgnoreCase) || s.Trim() == "0" => false,
        string => null,
        IConvertible c => TryNumber(c),
        _ => null,
    };

    private static bool? TryNumber(IConvertible c)
    {
        try { return Convert.ToInt64(c, CultureInfo.InvariantCulture) != 0; }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException) { return null; }
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}

/// <summary>One hardware inventory class a dashboard depends on, and what was found for it on the site.</summary>
public sealed record InventoryCheckRow(string Class, string UsedFor, string Devices, string Status, string Sample, string HowToFix);

/// <summary>The inventory classes the BitLocker and hardware dashboards read, so the "Inventory check" page can say which one is empty.</summary>
public sealed record InventoryCheckSpec(string Class, string UsedFor, string[] Properties, string HowToFix);

public static class InventoryChecks
{
    private const string Enable = "Client Settings > Hardware Inventory > Set Classes: tick the class, deploy the setting, and wait for the next hardware inventory cycle.";

    public static IReadOnlyList<InventoryCheckSpec> BitLocker { get; } =
    [
        new("SMS_G_System_ENCRYPTABLE_VOLUME", "BitLocker state and method per volume", ["DriveLetter", "ProtectionStatus", "ConversionStatus", "EncryptionMethod"],
            @"Enable 'Encryptable Volume' (Win32_EncryptableVolume in root\cimv2\Security\MicrosoftVolumeEncryption). " + Enable + " Until then, right-click a collection > AZR Tools > Security Tools > BitLocker Compliance (live)."),
    ];

    public static IReadOnlyList<InventoryCheckSpec> Hardware { get; } =
    [
        new("SMS_G_System_COMPUTER_SYSTEM", "Manufacturer and model", ["Manufacturer", "Model"], "On by default. " + Enable),
        new("SMS_G_System_PC_BIOS", "BIOS version and date", ["SMBIOSBIOSVersion", "ReleaseDate"], "On by default. " + Enable),
        new("SMS_G_System_SYSTEM_ENCLOSURE", "Chassis (laptop, desktop, server)", ["ChassisTypes"], "Enable 'System Enclosure' (Win32_SystemEnclosure). " + Enable),
        new("SMS_G_System_FIRMWARE", "UEFI and Secure Boot", ["UEFI", "SecureBoot"], "Enable 'Firmware' (SMS_Firmware, root\\cimv2\\sms). " + Enable),
        new("SMS_G_System_TPM", "TPM version", ["SpecVersion"], "Enable 'TPM' (Win32_Tpm, root\\cimv2\\Security\\MicrosoftTpm). " + Enable),
    ];
}
