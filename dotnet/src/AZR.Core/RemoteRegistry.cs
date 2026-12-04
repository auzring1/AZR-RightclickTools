using System.Globalization;

namespace Azr.Core;

public enum RegHive : uint
{
    HKEY_CLASSES_ROOT = 0x80000000,
    HKEY_LOCAL_MACHINE = 0x80000002,
    HKEY_USERS = 0x80000003,
    HKEY_CURRENT_CONFIG = 0x80000005,
}

/// <summary>Registry value kinds as StdRegProv reports them in EnumValues.Types.</summary>
public enum RegKind { String = 1, ExpandString = 2, Binary = 3, DWord = 4, MultiString = 7, QWord = 11 }

/// <summary>One row in the Remote Registry: a subkey or a value.</summary>
public sealed record RegistryRow(string Name, string Type, string Data,
    [property: HiddenColumn] string KeyPath, [property: HiddenColumn] bool IsKey, [property: HiddenColumn] RegKind? Kind,
    [property: HiddenColumn] string EditText = "");

/// <summary>A registry location: hive plus subkey, shown as "HKEY_LOCAL_MACHINE\SOFTWARE\...".</summary>
public sealed record RegPath(RegHive Hive, string SubKey)
{
    public override string ToString() => SubKey.Length == 0 ? Hive.ToString() : $@"{Hive}\{SubKey}";

    public RegPath? Parent => SubKey.Length == 0 ? null
        : new RegPath(Hive, SubKey.Contains('\\', StringComparison.Ordinal) ? SubKey[..SubKey.LastIndexOf('\\')] : string.Empty);

    public RegPath Child(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\\', StringComparison.Ordinal) || name.Length > 255)
            throw new ArgumentException($"'{name}' is not a valid key name.");
        return new RegPath(Hive, SubKey.Length == 0 ? name : $@"{SubKey}\{name}");
    }

    private static readonly Dictionary<string, RegHive> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HKLM"] = RegHive.HKEY_LOCAL_MACHINE, ["HKEY_LOCAL_MACHINE"] = RegHive.HKEY_LOCAL_MACHINE,
        ["HKU"] = RegHive.HKEY_USERS, ["HKEY_USERS"] = RegHive.HKEY_USERS,
        ["HKCR"] = RegHive.HKEY_CLASSES_ROOT, ["HKEY_CLASSES_ROOT"] = RegHive.HKEY_CLASSES_ROOT,
        ["HKCC"] = RegHive.HKEY_CURRENT_CONFIG, ["HKEY_CURRENT_CONFIG"] = RegHive.HKEY_CURRENT_CONFIG,
    };

    /// <summary>Parses "HKLM\SOFTWARE\X", "HKEY_LOCAL_MACHINE:\SOFTWARE" or "Computer\HKLM\..." (as regedit copies it).</summary>
    public static RegPath Parse(string text)
    {
        var t = (text ?? string.Empty).Trim().Trim('\\').Replace('/', '\\');
        if (t.StartsWith(@"Computer\", StringComparison.OrdinalIgnoreCase)) t = t[9..];
        var i = t.IndexOf('\\', StringComparison.Ordinal);
        var hive = (i < 0 ? t : t[..i]).TrimEnd(':');
        if (!Aliases.TryGetValue(hive, out var h)) throw new ArgumentException($"'{text}' does not start with a supported hive (HKLM, HKU, HKCR, HKCC).");
        var sub = i < 0 ? string.Empty : string.Join('\\', t[(i + 1)..].Split('\\', StringSplitOptions.RemoveEmptyEntries));
        return new RegPath(h, sub);
    }
}

public static class RegistryText
{
    public static string KindName(RegKind? k) => k switch
    {
        RegKind.String => "REG_SZ", RegKind.ExpandString => "REG_EXPAND_SZ", RegKind.Binary => "REG_BINARY",
        RegKind.DWord => "REG_DWORD", RegKind.MultiString => "REG_MULTI_SZ", RegKind.QWord => "REG_QWORD", _ => "Unknown",
    };

    public static RegKind ParseKind(string name) => name.ToUpperInvariant() switch
    {
        "REG_SZ" => RegKind.String, "REG_EXPAND_SZ" => RegKind.ExpandString, "REG_BINARY" => RegKind.Binary,
        "REG_DWORD" => RegKind.DWord, "REG_MULTI_SZ" => RegKind.MultiString, "REG_QWORD" => RegKind.QWord,
        _ => throw new ArgumentException($"Unsupported value type '{name}'."),
    };

    /// <summary>Display text as regedit shows it: DWORD "0x0000000a (10)", binary as hex bytes, multi-string joined with " | ".</summary>
    public static string Format(RegKind kind, object? value) => (kind, value) switch
    {
        (_, null) => "(value not set)",
        (RegKind.DWord, _) => string.Format(CultureInfo.InvariantCulture, "0x{0:x8} ({0})", Convert.ToUInt32(value, CultureInfo.InvariantCulture)),
        (RegKind.QWord, _) => string.Format(CultureInfo.InvariantCulture, "0x{0:x16} ({0})", Convert.ToUInt64(value, CultureInfo.InvariantCulture)),
        (RegKind.Binary, byte[] b) => b.Length == 0 ? "(zero-length binary value)" : Convert.ToHexString(b.Length > 512 ? b[..512] : b).Chunk(2).Select(c => new string(c)).Aggregate((a, x) => a + " " + x).ToLowerInvariant() + (b.Length > 512 ? " ..." : string.Empty),
        (RegKind.MultiString, string[] s) => string.Join(" | ", s),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Parses user input for a new or edited value. DWORD/QWORD accept decimal or 0x hex; multi-string uses one line per entry.</summary>
    public static object ParseData(RegKind kind, string text) => kind switch
    {
        RegKind.String or RegKind.ExpandString => text,
        RegKind.DWord => (uint)ParseNumber(text, uint.MaxValue),
        RegKind.QWord => ParseNumber(text, ulong.MaxValue),
        RegKind.MultiString => text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'),
        RegKind.Binary => Convert.FromHexString(new string(text.Where(Uri.IsHexDigit).ToArray())),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The editable text of a value (inverse of ParseData).</summary>
    public static string EditText(RegKind kind, object? value) => (kind, value) switch
    {
        (_, null) => string.Empty,
        (RegKind.DWord or RegKind.QWord, _) => Convert.ToUInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        (RegKind.MultiString, string[] s) => string.Join(Environment.NewLine, s),
        (RegKind.Binary, byte[] b) => Convert.ToHexString(b),
        _ => value.ToString() ?? string.Empty,
    };

    private static ulong ParseNumber(string text, ulong max)
    {
        var t = text.Trim();
        var ok = t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            : ulong.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out v);
        if (!ok || v > max) throw new ArgumentException($"'{text}' is not a valid number for this value type.");
        return v;
    }
}
