using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Azr.Core;

/// <summary>
/// One secret to show in the secret window. The value is held only in memory and only by that window:
/// it is never logged, audited, exported or put on a command line.
/// </summary>
public sealed record SecretItem(string Source, string Label, DateTime? Created, DateTime? Expires, string Value);

/// <summary>Parsing of the Windows LAPS attributes in AD (pure, so it is unit tested).</summary>
public static class LapsSecrets
{
    /// <summary>
    /// msLAPS-Password (clear text) and the decrypted form of msLAPS-EncryptedPassword are the same JSON:
    /// {"n":"account","t":"hex FILETIME (UTC)","p":"password"}.
    /// </summary>
    public static (string Account, DateTime? Updated, string Password) ParseJson(string json)
    {
        using var doc = JsonDocument.Parse(json.TrimEnd('\0'));
        var root = doc.RootElement;
        var account = root.TryGetProperty("n", out var n) ? n.GetString() ?? "?" : "?";
        var password = root.TryGetProperty("p", out var p) ? p.GetString() : null;
        if (string.IsNullOrEmpty(password)) throw new FormatException("The LAPS record has no password.");
        DateTime? updated = null;
        if (root.TryGetProperty("t", out var t) && long.TryParse(t.GetString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var ft) && ft > 0)
            updated = DateTime.FromFileTimeUtc(ft).ToLocalTime();
        return (account, updated, password);
    }

    /// <summary>
    /// msLAPS-EncryptedPassword is a 16 byte header (8 byte update time, 4 byte blob size, 4 reserved) followed by
    /// a DPAPI-NG protected blob. Returns that blob; decryption happens on Windows with NCryptUnprotectSecret.
    /// </summary>
    public static byte[] EncryptedBlob(byte[] attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        if (attribute.Length < 17) throw new FormatException("The encrypted LAPS attribute is too short.");
        var size = BitConverter.ToUInt32(attribute, 8);
        if (size == 0 || size > attribute.Length - 16) throw new FormatException("The encrypted LAPS attribute has an invalid size.");
        return attribute.AsSpan(16, (int)size).ToArray();
    }

    /// <summary>The decrypted payload is UTF-16LE JSON, usually NUL terminated.</summary>
    public static string DecodeDecrypted(ReadOnlySpan<byte> plain) => Encoding.Unicode.GetString(plain).TrimEnd('\0');

    public static DateTime? FromFileTime(long? value) => value is > 0 and < 2650467743990000000 ? DateTime.FromFileTime(value.Value) : null;
}
