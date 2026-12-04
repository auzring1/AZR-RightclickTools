using System.Collections;
using System.Windows;
using System.Windows.Controls;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Shell;

namespace Azr.Desktop.Pages;

/// <summary>Event Viewer: the main logs, filtered by level and age, plus a list of every log on the device.</summary>
public static class EventViewerPages
{
    private sealed class Filter
    {
        public EventLevels Levels { get; set; } = EventLevels.Critical | EventLevels.Error | EventLevels.Warning;
        public TimeSpan? Since { get; set; } = TimeSpan.FromDays(1);
        public int Max { get; set; } = 500;
    }

    private static readonly (string Label, EventLevels Levels)[] LevelChoices =
    [
        ("Errors and warnings", EventLevels.Critical | EventLevels.Error | EventLevels.Warning),
        ("Errors only", EventLevels.Critical | EventLevels.Error),
        ("All levels", EventLevels.All),
    ];

    private static readonly (string Label, TimeSpan? Since)[] SinceChoices =
    [
        ("Last hour", TimeSpan.FromHours(1)), ("Last 24 hours", TimeSpan.FromDays(1)), ("Last 7 days", TimeSpan.FromDays(7)),
        ("Last 30 days", TimeSpan.FromDays(30)), ("Any time", null),
    ];

    private static readonly int[] MaxChoices = [200, 500, 2000, 10000];

    public static ShellWindow CreateWindow(string computer, bool demo = false, string? onlyLog = null)
    {
        var svc = new EventService(computer);
        var filter = new Filter();
        static string Details(object row) => row is EventRow e
            ? $"{e.Log}  |  {e.Time:G}  |  {e.Level}  |  {e.Source}  |  Event ID {e.EventId}{Environment.NewLine}{Environment.NewLine}{e.FullMessage}"
            : string.Empty;
        PageDefinition LogPage(string log, string glyph) => new(log, glyph,
            demo ? async ct => { await Task.Delay(150, ct); return DemoData.Events(log); }
                 : async ct => await svc.EventsAsync(log, log == "Security" ? EventLevels.All : filter.Levels, filter.Since, filter.Max, ct),
            Charts: rows => EventQueryBuilder.Charts(rows.Cast<EventRow>().ToList()),
            EmptyText: "No events match the filter.", Details: Details);

        ShellWindow? window = null;
        var pages = new List<PageDefinition>();
        if (onlyLog is not null) pages.Add(LogPage(EventQueryBuilder.LogName(onlyLog), Glyphs.List));
        else
        {
            pages.Add(LogPage("System", Glyphs.Computer));
            pages.Add(LogPage("Application", Glyphs.Apps));
            pages.Add(LogPage("Security", Glyphs.Lock));
            pages.Add(LogPage("Setup", Glyphs.Updates));
            pages.Add(new PageDefinition("All Logs", Glyphs.List,
                demo ? _ => Task.FromResult<IList>(DemoData.EventLogs()) : async ct => await svc.LogsAsync(ct),
                Actions: [new RowAction("View events", Risk.Read, (row, _) =>
                {
                    var log = ((EventLogInfoRow)row).Log;
                    window!.Dispatcher.Invoke(() => CreateWindow(computer, demo, log).Show());
                    return Task.CompletedTask;
                })],
                EmptyText: "No logs with events were found."));
        }
        var title = onlyLog is null ? $"Event Viewer - {computer}" : $"{onlyLog} - {computer}";
        window = new ShellWindow(title, demo ? "Demo data: no device is contacted" : "Newest events first. Security shows all levels (audit events have no error level).",
            pages, [computer]);
        window.RowOpened += (page, row) =>
        {
            if (row is EventLogInfoRow l) CreateWindow(computer, demo, l.Log).Show();
        };

        ComboBox Combo<T>(string label, IReadOnlyList<T> items, int selected, Func<T, string> text, Action<T> apply)
        {
            var cb = new ComboBox { ItemsSource = items.Select(text).ToList(), SelectedIndex = selected, MinWidth = 150, Margin = new Thickness(0, 0, 14, 0), Padding = new Thickness(8, 5, 8, 5) };
            cb.SelectionChanged += async (_, _) => { apply(items[cb.SelectedIndex]); await window!.ReloadCurrentAsync(); };
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            window!.AddFilter(lbl);
            window.AddFilter(cb);
            return cb;
        }
        Combo("Level", LevelChoices, 0, c => c.Label, c => filter.Levels = c.Levels);
        Combo("Time", SinceChoices, 1, c => c.Label, c => filter.Since = c.Since);
        Combo("Show at most", MaxChoices, 1, m => $"{m:N0} events", m => filter.Max = m);
        return window;
    }
}
