using System.Globalization;
using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>Turns WMI codes into readable text and validates values that end up in remote calls.</summary>
public static partial class DeviceText
{
    public static string BitLockerMethod(int? v) => v switch
    {
        0 => "None", 1 => "AES 128 with diffuser", 2 => "AES 256 with diffuser", 3 => "AES 128", 4 => "AES 256",
        5 => "Hardware encryption", 6 => "XTS-AES 128", 7 => "XTS-AES 256", null => "Unknown", _ => $"Unknown ({v})",
    };

    public static string ProtectorType(int? v) => v switch
    {
        1 => "TPM", 2 => "External key", 3 => "Recovery password", 4 => "TPM + PIN", 5 => "TPM + startup key",
        6 => "TPM + PIN + startup key", 7 => "Public key", 8 => "Passphrase", 9 => "TPM certificate", 10 => "CNG", _ => "Unknown",
    };

    public static string Protection(int? v) => v switch { 0 => "Off", 1 => "On", 2 => "Unknown", _ => $"Unknown ({v})" };

    public static string Conversion(int? v) => v switch
    {
        0 => "Fully decrypted", 1 => "Fully encrypted", 2 => "Encryption in progress", 3 => "Decryption in progress",
        4 => "Encryption paused", 5 => "Decryption paused", _ => $"Unknown ({v})",
    };

    public static string FirewallAction(int? v) => v switch { 0 => "Not configured", 2 => "Allow", 4 => "Block", _ => $"{v}" };

    public static string FirewallEnabled(int? v) => v switch { 0 => "False", 1 => "True", 2 => "Not configured", _ => $"{v}" };

    public static string FirewallDirection(int? v) => v == 1 ? "Inbound" : "Outbound";

    public static string DeviceGuardService(int v) => v switch
    {
        1 => "Credential Guard", 2 => "Memory integrity (HVCI)", 3 => "System Guard Secure Launch", 4 => "SMM firmware measurement",
        5 => "Kernel-mode hardware stack protection", _ => $"Service {v}",
    };

    public static string Vbs(int? v) => v switch { 0 => "Off", 1 => "Enabled, not running", 2 => "Running", _ => $"{v}" };

    public static string Firmware(uint? v) => v switch { 1 => "BIOS (legacy)", 2 => "UEFI", _ => "Unknown" };

    public static string SecureBoot(uint? v) => v switch { 1 => "On", 0 => "Off", _ => "Unknown / not supported" };

    public static string LogonType(int? v) => v switch { 2 => "Console", 10 => "Remote desktop", 11 => "Cached", _ => $"{v}" };

    public static string YesNo(bool? v) => v switch { true => "Yes", false => "No", null => "Unknown" };

    /// <summary>"3d 4h 12m" from a TimeSpan.</summary>
    public static string Uptime(TimeSpan t) => t < TimeSpan.Zero ? "Unknown" : $"{(int)t.TotalDays}d {t.Hours}h {t.Minutes}m";

    public static double Gb(ulong? bytes) => bytes is { } b ? Math.Round(b / 1073741824d, 1) : 0;

    public static double Mb(ulong? bytes) => bytes is { } b ? Math.Round(b / 1048576d, 1) : 0;

    [GeneratedRegex(@"^\{[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}\}$")]
    private static partial Regex ProductCodeRx();

    [GeneratedRegex(@"^[A-Za-z0-9_\-\.\$ ]{1,256}$")]
    private static partial Regex ServiceNameRx();

    [GeneratedRegex(@"^S-1-[0-9\-]{5,80}$")]
    private static partial Regex SidRx();

    public static bool IsProductCode(string? v) => v is not null && ProductCodeRx().IsMatch(v);

    public static string ProductCode(string? v) => IsProductCode(v) ? v! : throw new ArgumentException($"'{v}' is not an MSI product code.");

    public static string ServiceName(string? v) => v is not null && ServiceNameRx().IsMatch(v) ? v : throw new ArgumentException($"'{v}' is not a valid service name.");

    public static string Sid(string? v) => v is not null && SidRx().IsMatch(v) ? v : throw new ArgumentException($"'{v}' is not a valid SID.");

    /// <summary>Single-quoted WQL literal; rejects quotes and backslashes outright rather than escaping them.</summary>
    public static string WqlLiteral(string v) =>
        v.IndexOfAny(['\'', '\\', '"']) < 0 ? $"'{v}'" : throw new ArgumentException($"'{v}' cannot be used in a query.");

    /// <summary>Silent MSI removal, the same command line the PowerShell module uses.</summary>
    public static string MsiUninstallCommand(string windowsDirectory, string productCode) =>
        $"\"{TrimDir(windowsDirectory)}\\System32\\msiexec.exe\" /x {ProductCode(productCode)} /qn /norestart";

    /// <summary>Defender command line client (MpCmdRun.exe) under Program Files.</summary>
    public static string DefenderCommand(string programFiles, DefenderTask task) =>
        $"\"{TrimDir(programFiles)}\\Windows Defender\\MpCmdRun.exe\" " + task switch
        {
            DefenderTask.QuickScan => "-Scan -ScanType 1",
            DefenderTask.FullScan => "-Scan -ScanType 2",
            DefenderTask.UpdateSignatures => "-SignatureUpdate",
            _ => throw new ArgumentOutOfRangeException(nameof(task)),
        };

    /// <summary>A Windows directory reported by the device, checked before it goes into a command line.</summary>
    public static string TrimDirectory(string dir) => TrimDir(dir);

    private static string TrimDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || dir.IndexOfAny(['"', '\r', '\n', '%']) >= 0 || !Regex.IsMatch(dir, @"^[A-Za-z]:\\"))
            throw new ArgumentException($"Unexpected directory '{dir}' on the device.");
        return dir.TrimEnd('\\');
    }

    public static string Join(IEnumerable<string?>? values) => values is null ? string.Empty : string.Join(", ", values.Where(v => !string.IsNullOrEmpty(v)));

    public static string Invariant(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}

public enum DefenderTask { QuickScan, FullScan, UpdateSignatures }
