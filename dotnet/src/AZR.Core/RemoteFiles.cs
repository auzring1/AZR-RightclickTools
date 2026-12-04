using System.Globalization;
using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>One entry in the Remote File Explorer.</summary>
public sealed record FileRow(string Name, string Type, string Size, DateTime? Modified, string Attributes,
    [property: HiddenColumn] string FullPath, [property: HiddenColumn] bool IsFolder, [property: HiddenColumn] long Bytes);

/// <summary>
/// Device paths ("C:\Windows\CCM\Logs") and their admin-share form ("\\PC01\C$\Windows\CCM\Logs").
/// The explorer works over the admin shares with the signed-in user's rights; nothing runs on the device.
/// </summary>
public static partial class RemotePaths
{
    [GeneratedRegex(@"^[A-Za-z]:\\")]
    private static partial Regex DriveRx();

    /// <summary>Normalises a device path typed or built by the UI. Rejects relative paths, UNC paths and "..".</summary>
    public static string Normalize(string path)
    {
        var p = (path ?? string.Empty).Trim().Replace('/', '\\');
        if (p.Length == 2 && p[1] == ':') p += "\\";
        if (!DriveRx().IsMatch(p)) throw new ArgumentException($"'{path}' is not a full local path on the device (for example C:\\Windows).");
        var parts = p[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(s => s is "." or ".." || s.IndexOfAny(Path.GetInvalidFileNameChars().Concat(['<', '>', '"', '|', '?', '*', ':']).ToArray()) >= 0))
            throw new ArgumentException($"'{path}' contains a part that is not allowed.");
        return char.ToUpperInvariant(p[0]) + ":\\" + string.Join('\\', parts);
    }

    /// <summary>\\computer\C$\rest for a device path.</summary>
    public static string ToUnc(string computer, string path)
    {
        var p = Normalize(path);
        return $@"\\{Validation.ComputerName(computer)}\{p[0]}$" + (p.Length > 3 ? "\\" + p[3..] : string.Empty);
    }

    /// <summary>Parent folder, or null at a drive root.</summary>
    public static string? Parent(string path)
    {
        var p = Normalize(path);
        if (p.Length <= 3) return null;
        var i = p.LastIndexOf('\\');
        return i <= 2 ? p[..3] : p[..i];
    }

    public static string Combine(string folder, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny([.. Path.GetInvalidFileNameChars(), '\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0 || name is "." or "..")
            throw new ArgumentException($"'{name}' is not a valid file or folder name.");
        var f = Normalize(folder);
        return Normalize(f.EndsWith('\\') ? f + name : f + "\\" + name);
    }

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => (bytes / 1024d).ToString("0.# KB", CultureInfo.CurrentCulture),
        < 1024L * 1024 * 1024 => (bytes / 1048576d).ToString("0.# MB", CultureInfo.CurrentCulture),
        _ => (bytes / 1073741824d).ToString("0.## GB", CultureInfo.CurrentCulture),
    };

    /// <summary>Folders the explorer offers in its left navigation (device paths).</summary>
    public static IReadOnlyList<(string Label, string Path)> Places { get; } =
    [
        ("Client logs", @"C:\Windows\CCM\Logs"),
        ("Client cache", @"C:\Windows\ccmcache"),
        ("Setup logs", @"C:\Windows\Panther"),
        ("Windows Temp", @"C:\Windows\Temp"),
        ("Users", @"C:\Users"),
        ("Program Files", @"C:\Program Files"),
        ("Program Files (x86)", @"C:\Program Files (x86)"),
    ];
}
