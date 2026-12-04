namespace Azr.Core;

public static class DistinguishedNames
{
    /// <summary>The computer name that owns a BitLocker recovery object: the second RDN of its DN (the first is the key's own name).</summary>
    public static string? ParentComputerName(string? dn)
    {
        if (string.IsNullOrEmpty(dn)) return null;
        var parts = Split(dn);
        if (parts.Count < 2 || !parts[1].StartsWith("CN=", StringComparison.OrdinalIgnoreCase)) return null;
        return parts[1][3..].Replace("\\,", ",", StringComparison.Ordinal);
    }

    /// <summary>Splits a DN at unescaped commas.</summary>
    public static List<string> Split(string dn)
    {
        var parts = new List<string>();
        var start = 0;
        for (var i = 0; i < dn.Length; i++)
        {
            if (dn[i] == '\\') { i++; continue; }
            if (dn[i] != ',') continue;
            parts.Add(dn[start..i]);
            start = i + 1;
        }
        parts.Add(dn[start..]);
        return parts;
    }
}
