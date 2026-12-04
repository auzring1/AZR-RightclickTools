using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>Row helpers shared by every grid: filtering, column headers and CSV export.</summary>
public static partial class Tabular
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Props = new();

    public static PropertyInfo[] Columns(Type t) =>
        Props.GetOrAdd(t, x => x.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<HiddenColumnAttribute>() is null).ToArray());

    /// <summary>Case-insensitive "any column contains" match used by the search box.</summary>
    public static bool Matches(object row, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        foreach (var p in Columns(row.GetType()))
        {
            var v = Format(p.GetValue(row));
            if (v.Contains(text, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex WordBoundary();

    /// <summary>"InstallState" becomes "Install State", "OSVersion" becomes "OS Version".</summary>
    public static string Header(string propertyName) => WordBoundary().Replace(propertyName, " ");

    public static string Format(object? value) => value switch
    {
        null => string.Empty,
        DateTime d => d.ToString("g", CultureInfo.CurrentCulture),
        DateOnly d => d.ToString("d", CultureInfo.CurrentCulture),
        IFormattable f => f.ToString(null, CultureInfo.CurrentCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>CSV with a header row. Cells starting with = + - @ are prefixed with ' so spreadsheets keep them as text.</summary>
    public static string ToCsv(IEnumerable<object> rows)
    {
        var list = rows.ToList();
        var sb = new StringBuilder();
        if (list.Count == 0) return string.Empty;
        var cols = Columns(list[0].GetType());
        sb.AppendLine(string.Join(",", cols.Select(c => Quote(Header(c.Name)))));
        foreach (var r in list) sb.AppendLine(string.Join(",", cols.Select(c => Quote(Protect(Format(c.GetValue(r)))))));
        return sb.ToString();
    }

    /// <summary>Tab-separated text for the clipboard.</summary>
    public static string ToTsv(IEnumerable<object> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0) return string.Empty;
        var cols = Columns(list[0].GetType());
        var sb = new StringBuilder();
        sb.AppendLine(string.Join("\t", cols.Select(c => Header(c.Name))));
        foreach (var r in list) sb.AppendLine(string.Join("\t", cols.Select(c => Format(c.GetValue(r)).Replace('\t', ' ').Replace("\r", " ").Replace("\n", " "))));
        return sb.ToString();
    }

    public static string Protect(string s) => s.Length > 0 && "=+-@\t\r".Contains(s[0]) ? "'" + s : s;

    private static string Quote(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}

/// <summary>Keeps a property out of grids, filters and exports (ids the user does not need to see).</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class HiddenColumnAttribute : Attribute;
