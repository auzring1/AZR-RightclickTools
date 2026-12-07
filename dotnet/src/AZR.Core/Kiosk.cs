using System.Globalization;
using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>One volume as the Unified Write Filter sees it. Settings change the next session; the current session shows what is in force.</summary>
public sealed record UwfVolumeRow(string Volume, string ProtectedNow, string ProtectedNext, string Change);

public sealed record UwfExclusionRow(string Kind, string Path, string InEffect, [property: HiddenColumn] string? Volume);

public static partial class UwfText
{
    /// <summary>"On", "Off", or what happens at the next restart.</summary>
    public static string FilterState(bool current, bool next) => (current, next) switch
    {
        (true, true) => "On",
        (false, false) => "Off",
        (false, true) => "Turns on after restart",
        (true, false) => "Turns off after restart",
    };

    public static string OverlayType(int? t) => t switch { 0 => "RAM", 1 => "Disk", _ => "Unknown" };

    public static string Mb(long? mb) => mb is null ? "Unknown" : mb.Value >= 1024 ? $"{mb.Value / 1024d:0.#} GB" : $"{mb.Value} MB";

    public static string VolumeChange(bool now, bool next) => now == next ? "None" : next ? "Protected after restart" : "Unprotected after restart";

    public static string Protection(bool v) => v ? "Protected" : "Not protected";

    [GeneratedRegex(@"^[A-Za-z]:$")]
    private static partial Regex DriveRx();

    /// <summary>"c:" or "C:\" becomes "C:". Anything else is refused.</summary>
    public static string Drive(string? v)
    {
        var d = (v ?? string.Empty).Trim().TrimEnd('\\');
        return DriveRx().IsMatch(d) ? d.ToUpperInvariant() : throw new ArgumentException($"'{v}' is not a drive such as C:.");
    }

    /// <summary>The drive and the path under it, without the drive letter, as UWF_Volume.AddExclusion wants it.</summary>
    public static (string Drive, string Path) FileExclusion(string path)
    {
        var full = RemotePaths.Normalize(path);
        var drive = full[..2];
        var rest = full[2..];
        if (rest == "\\") throw new ArgumentException("Excluding a whole drive is not possible. Unprotect the volume instead.");
        return (drive, rest);
    }

    private static readonly string[] BlockedFolders = ["\\Windows", "\\Windows\\System32"];

    /// <summary>True when the exclusion would cover the Windows folder itself, which only breaks the protection.</summary>
    public static bool IsSystemFolder(string rest) => BlockedFolders.Contains(rest, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] Hives = ["HKEY_LOCAL_MACHINE", "HKLM"];

    /// <summary>A registry key under HKLM, written out as HKEY_LOCAL_MACHINE\...; UWF filters only that hive.</summary>
    public static string RegistryExclusion(string? key)
    {
        var k = (key ?? string.Empty).Trim().Trim('\\').Replace('/', '\\');
        var i = k.IndexOf('\\', StringComparison.Ordinal);
        if (i <= 0 || !Hives.Contains(k[..i], StringComparer.OrdinalIgnoreCase) || k.Length <= i + 1)
            throw new ArgumentException($"'{key}' is not a key under HKEY_LOCAL_MACHINE, for example HKEY_LOCAL_MACHINE\\SOFTWARE\\Contoso.");
        var rest = k[(i + 1)..];
        if (rest.Length > 255 || rest.Split('\\').Any(p => p.Length == 0 || p is "." or ".." || p.Any(char.IsControl) || p.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0))
            throw new ArgumentException($"'{key}' contains a part that is not allowed.");
        return "HKEY_LOCAL_MACHINE\\" + rest;
    }

    public static IReadOnlyList<ChartSpec> VolumeCharts(IReadOnlyCollection<UwfVolumeRow> rows) =>
    [
        new("Volumes",
        [
            new("Protected", rows.Count(r => r.ProtectedNow == "Protected"), Palette.Green),
            new("Not protected", rows.Count(r => r.ProtectedNow != "Protected"), Palette.Slate),
            new("Changing at restart", rows.Count(r => r.Change != "None"), Palette.Amber),
        ]),
    ];

    public static string Format(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
