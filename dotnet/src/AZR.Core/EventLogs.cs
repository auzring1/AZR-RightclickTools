using System.Globalization;

namespace Azr.Core;

/// <summary>One event in the Event Viewer.</summary>
public sealed record EventRow(DateTime? Time, string Level, string Source, int EventId, string Message,
    [property: HiddenColumn] string FullMessage, [property: HiddenColumn] string Log);

/// <summary>One log on the device, for the log list.</summary>
public sealed record EventLogInfoRow(string Log, long? Records, string Size, DateTime? LastWritten, bool Enabled);

[Flags]
public enum EventLevels { None = 0, Critical = 1, Error = 2, Warning = 4, Information = 8, All = 15 }

/// <summary>Builds the event query and turns event fields into text.</summary>
public static class EventQueryBuilder
{
    /// <summary>XPath for EventLogQuery: levels (Information also covers level 0) and a TimeCreated window.</summary>
    public static string XPath(EventLevels levels, TimeSpan? since)
    {
        var parts = new List<string>();
        if (levels != EventLevels.All && levels != EventLevels.None)
        {
            var l = new List<string>();
            if (levels.HasFlag(EventLevels.Critical)) l.Add("Level=1");
            if (levels.HasFlag(EventLevels.Error)) l.Add("Level=2");
            if (levels.HasFlag(EventLevels.Warning)) l.Add("Level=3");
            if (levels.HasFlag(EventLevels.Information)) { l.Add("Level=4"); l.Add("Level=0"); }
            parts.Add("(" + string.Join(" or ", l) + ")");
        }
        if (since is { } s) parts.Add(string.Create(CultureInfo.InvariantCulture, $"TimeCreated[timediff(@SystemTime) <= {(long)s.TotalMilliseconds}]"));
        return parts.Count == 0 ? "*" : $"*[System[{string.Join(" and ", parts)}]]";
    }

    /// <summary>WMI datetime literal (UTC) for Win32_NTLogEvent.TimeGenerated comparisons.</summary>
    public static string Dmtf(DateTime utc) => utc.ToUniversalTime().ToString("yyyyMMddHHmmss'.000000+000'", CultureInfo.InvariantCulture);

    public static string LevelName(int? level) => level switch
    {
        1 => "Critical", 2 => "Error", 3 => "Warning", 0 or 4 => "Information", 5 => "Verbose", _ => $"Level {level}",
    };

    /// <summary>Win32_NTLogEvent.EventType: 1 error, 2 warning, 3 information, 4 audit success, 5 audit failure.</summary>
    public static string ClassicType(int? type) => type switch
    {
        1 => "Error", 2 => "Warning", 3 => "Information", 4 => "Audit Success", 5 => "Audit Failure", _ => $"Type {type}",
    };

    /// <summary>First line of a message, for the grid.</summary>
    public static string FirstLine(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "(no message)";
        var line = message.Trim().Split('\n')[0].Trim();
        return line.Length > 300 ? line[..300] + "..." : line;
    }

    /// <summary>Log names are passed to the event log service; keep them to what Windows uses.</summary>
    public static string LogName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 256 && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '/' or '.' or '%')
            ? name : throw new ArgumentException($"'{name}' is not a valid event log name.");

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<EventRow> rows)
    {
        int Count(string level) => rows.Count(r => r.Level == level);
        var bySource = rows.GroupBy(r => r.Source).OrderByDescending(g => g.Count()).ToList();
        string[] colors = [Palette.Indigo, Palette.Violet, Palette.Blue, Palette.Amber, Palette.Green];
        var top = bySource.Take(5).Select((g, i) => new ChartSlice(g.Key, g.Count(), colors[i])).ToList();
        if (bySource.Count > 5) top.Add(new ChartSlice("Other sources", bySource.Skip(5).Sum(g => g.Count()), Palette.Slate));
        return
        [
            new ChartSpec("By level",
            [
                new ChartSlice("Critical", Count("Critical"), Palette.Violet),
                new ChartSlice("Error", Count("Error") + Count("Audit Failure"), Palette.Red),
                new ChartSlice("Warning", Count("Warning"), Palette.Amber),
                new ChartSlice("Information", Count("Information") + Count("Audit Success"), Palette.Blue),
            ]),
            new ChartSpec("Top sources", top),
        ];
    }
}
