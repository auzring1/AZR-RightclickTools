using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>Validates values that arrive from the console command line before they reach WMI, AD or a process.</summary>
public static partial class Validation
{
    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9\-\.]{0,251}[A-Za-z0-9])?$")]
    private static partial Regex ComputerNameRegex();

    [GeneratedRegex(@"^[A-Za-z0-9]{3}[0-9A-Fa-f]{5}$")]
    private static partial Regex ObjectIdRegex();

    [GeneratedRegex(@"^[A-Za-z0-9]{3}$")]
    private static partial Regex SiteCodeRegex();

    [GeneratedRegex(@"^root\\sms\\site_([A-Za-z0-9]{3})$", RegexOptions.IgnoreCase)]
    private static partial Regex SmsNamespaceRegex();

    /// <summary>Plain hostname, FQDN or IPv4 only, so a value can never smuggle extra arguments or syntax.</summary>
    public static string ComputerName(string? value) =>
        value is not null && ComputerNameRegex().IsMatch(value) ? value : throw new ArgumentException($"Invalid computer name: '{value}'");

    public static string CollectionId(string? value) =>
        value is not null && ObjectIdRegex().IsMatch(value) ? value.ToUpperInvariant() : throw new ArgumentException($"Invalid collection ID: '{value}'");

    public static string SiteCode(string? value) =>
        value is not null && SiteCodeRegex().IsMatch(value) ? value.ToUpperInvariant() : throw new ArgumentException($"Invalid site code: '{value}'");

    /// <summary>Site code from a console namespace such as root\sms\site_ABC, or null.</summary>
    public static string? SiteCodeFromNamespace(string? ns)
    {
        if (string.IsNullOrEmpty(ns)) return null;
        var m = SmsNamespaceRegex().Match(ns);
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
    }
}
