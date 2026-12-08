using System.Globalization;
using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>One line of the result window after an action ran on a collection: the device, whether it worked, and what happened.</summary>
public sealed record BulkRow(string Device, string Result, string Details);

/// <summary>Result rows and the audit outcome of a run over a collection.</summary>
public static partial class BulkResults
{
    public const string Done = "Done", Failed = "Failed";

    /// <summary>One line of text for a grid cell: line breaks become " · ", repeated spaces collapse.</summary>
    public static string OneLine(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : Spaces().Replace(Breaks().Replace(text.Trim(), " · "), " ");

    [GeneratedRegex(@"\s*[\r\n]+\s*")]
    private static partial Regex Breaks();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex Spaces();

    public static BulkRow Success(string device, string message) => new(device, Done, OneLine(message));

    public static BulkRow Failure(string device, string message) => new(device, Failed, OneLine(message));

    /// <summary>Success when every device worked, Failure when none did, Partial otherwise. An empty run counts as Success.</summary>
    public static Outcome OutcomeOf(IReadOnlyCollection<BulkRow> rows)
    {
        var failed = rows.Count(r => r.Result == Failed);
        return failed == 0 ? Outcome.Success : failed == rows.Count ? Outcome.Failure : Outcome.Partial;
    }

    /// <summary>The error text for the audit line: how many failed and the first few reasons.</summary>
    public static string? FailureSummary(IReadOnlyCollection<BulkRow> rows)
    {
        var failed = rows.Where(r => r.Result == Failed).ToList();
        if (failed.Count == 0) return null;
        var first = string.Join("; ", failed.Take(3).Select(r => $"{r.Device}: {r.Details}"));
        return $"{failed.Count} of {rows.Count} failed. {first}";
    }

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<BulkRow> rows) =>
    [
        new("Result", [new ChartSlice("Done", rows.Count(r => r.Result == Done), Palette.Green), new ChartSlice("Failed", rows.Count(r => r.Result == Failed), Palette.Red)]),
    ];

    /// <summary>The most devices a single run may touch. A bigger collection is refused, so a typo cannot start thousands of changes.</summary>
    public const int MaxDevices = 2000;
}

/// <summary>Wake-on-LAN magic packet and MAC address handling.</summary>
public static class WakeOnLan
{
    /// <summary>Accepts AA:BB:CC:DD:EE:FF, AA-BB-CC-DD-EE-FF or AABBCCDDEEFF; returns 12 upper-case hex digits, or null.</summary>
    public static string? NormalizeMac(string? mac)
    {
        if (string.IsNullOrWhiteSpace(mac)) return null;
        var hex = mac.Trim().Replace(":", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        if (hex.Length != 12 || !hex.All(Uri.IsHexDigit)) return null;
        // All zeros and all ones are placeholders, not network cards.
        if (hex.All(c => c == '0') || hex.All(c => c is 'F' or 'f')) return null;
        return hex.ToUpperInvariant();
    }

    /// <summary>6 bytes of 0xFF followed by the MAC address 16 times (102 bytes).</summary>
    public static byte[] MagicPacket(string mac)
    {
        var hex = NormalizeMac(mac) ?? throw new ArgumentException($"Not a MAC address: '{mac}'");
        var bytes = Enumerable.Range(0, 6).Select(i => byte.Parse(hex.AsSpan(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        var packet = new byte[102];
        for (var i = 0; i < 6; i++) packet[i] = 0xFF;
        for (var n = 0; n < 16; n++) Array.Copy(bytes, 0, packet, 6 + 6 * n, 6);
        return packet;
    }

    /// <summary>The usable, distinct MAC addresses from what ConfigMgr stored (it may hold several, some empty).</summary>
    public static IReadOnlyList<string> Usable(IEnumerable<string?> macs) =>
        macs.Select(NormalizeMac).Where(m => m is not null).Select(m => m!).Distinct(StringComparer.Ordinal).ToList();
}

/// <summary>BitLocker compliance as the PowerShell module classifies it (Get-AZRBitLockerComplianceStatus).</summary>
public static class BitLockerCompliance
{
    public static string Status(bool reachable, bool osProtected, bool hasRecoveryProtector, int? adKeyCount)
    {
        if (!reachable) return "Unreachable";
        if (!osProtected) return "Not protected";
        if (!hasRecoveryProtector) return "No recovery protector";
        if (adKeyCount == 0) return "Encrypted, key not in AD";
        return "Compliant";
    }

    /// <summary>The OS volume: the one named like the system drive, else the first.</summary>
    public static BitLockerVolumeRow? OsVolume(IReadOnlyList<BitLockerVolumeRow> volumes) =>
        volumes.FirstOrDefault(v => v.Volume.TrimEnd('\\').Equals("C:", StringComparison.OrdinalIgnoreCase)) ?? volumes.FirstOrDefault();
}

/// <summary>Status message severity and WMI date text for the SMS Provider.</summary>
public static class SmsText
{
    /// <summary>The severity is the top two bits of the status message's severity value.</summary>
    public static string Severity(long value) => ((uint)(value & 0xFFFFFFFF) >> 30) switch { 3 => "Error", 2 => "Warning", 1 => "Informational", _ => "Unknown" };

    /// <summary>A WMI (CIM_DATETIME) value in UTC, for a WQL comparison.</summary>
    public static string WmiUtc(DateTime when) => when.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + ".000000+000";
}

public sealed record DeviceCollectionRow(string Name, string CollectionId, string Type, int Members);

public sealed record StatusMessageRow(DateTime? Time, string Severity, string Component, string MessageId, string Module, string Details);

public sealed record CollectionSummaryRow(string CollectionId, string Name, int Members, int WithClient, int WithoutClient, int ActiveClients, int InactiveClients, string? LimitingCollection, DateTime? LastMemberChange);

public sealed record CollectionMemberRow(long ResourceId, string Name, bool Client, bool Active);
