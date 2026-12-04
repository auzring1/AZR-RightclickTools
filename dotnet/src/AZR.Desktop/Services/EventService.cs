using System.Diagnostics.Eventing.Reader;
using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>
/// Event Viewer: reads logs with the Windows event log API over RPC (Remote Event Log Management), and falls back to
/// Win32_NTLogEvent over CIM for the classic logs when RPC is blocked.
/// </summary>
public sealed class EventService(string computer)
{
    public string Computer { get; } = computer;

    public Task<List<EventLogInfoRow>> LogsAsync(CancellationToken ct) => Task.Run(() =>
    {
        using var session = new EventLogSession(Computer);
        var rows = new List<EventLogInfoRow>();
        foreach (var name in session.GetLogNames())
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var info = session.GetLogInformation(name, PathType.LogName);
                if (info.RecordCount is null or 0) continue;
                using var cfg = new EventLogConfiguration(name, session);
                rows.Add(new EventLogInfoRow(name, info.RecordCount, RemotePaths.Size(info.FileSize ?? 0), info.LastWriteTime, cfg.IsEnabled));
            }
            catch (EventLogException) { /* logs we cannot read are skipped */ }
            catch (UnauthorizedAccessException) { }
        }
        return rows.OrderByDescending(r => r.LastWritten).ToList();
    }, ct);

    public async Task<List<EventRow>> EventsAsync(string log, EventLevels levels, TimeSpan? since, int max, CancellationToken ct)
    {
        log = EventQueryBuilder.LogName(log);
        try { return await Task.Run(() => ReadRpc(log, levels, since, max, ct), ct); }
        catch (EventLogException) when (log is "System" or "Application" or "Security" or "Setup") { return await ReadCimAsync(log, levels, since, max, ct); }
    }

    private List<EventRow> ReadRpc(string log, EventLevels levels, TimeSpan? since, int max, CancellationToken ct)
    {
        using var session = new EventLogSession(Computer);
        var query = new EventLogQuery(log, PathType.LogName, EventQueryBuilder.XPath(levels, since)) { Session = session, ReverseDirection = true };
        using var reader = new EventLogReader(query);
        var rows = new List<EventRow>();
        for (var e = reader.ReadEvent(); e is not null && rows.Count < max; e = reader.ReadEvent())
        {
            using (e)
            {
                ct.ThrowIfCancellationRequested();
                string? msg;
                try { msg = e.FormatDescription(); } catch (EventLogException) { msg = null; }
                msg ??= $"(The description for event {e.Id} from {e.ProviderName} could not be loaded.)";
                var level = log == "Security" && e.Keywords is { } k ? ((k & 0x10000000000000) != 0 ? "Audit Failure" : (k & 0x20000000000000) != 0 ? "Audit Success" : EventQueryBuilder.LevelName(e.Level))
                    : EventQueryBuilder.LevelName(e.Level);
                rows.Add(new EventRow(e.TimeCreated, level, e.ProviderName ?? "?", e.Id, EventQueryBuilder.FirstLine(msg), msg.Trim(), log));
            }
        }
        return rows;
    }

    private async Task<List<EventRow>> ReadCimAsync(string log, EventLevels levels, TimeSpan? since, int max, CancellationToken ct)
    {
        using var c = await CimClient.ConnectAsync(Computer, ct);
        return await Task.Run(() =>
        {
            var where = $"Logfile = '{log}'";
            if (since is { } s)
                where += $" AND TimeGenerated >= '{EventQueryBuilder.Dmtf(DateTime.UtcNow - s)}'";
            var types = new List<int>();
            if (levels.HasFlag(EventLevels.Critical) || levels.HasFlag(EventLevels.Error)) types.AddRange([1, 5]);
            if (levels.HasFlag(EventLevels.Warning)) types.Add(2);
            if (levels.HasFlag(EventLevels.Information)) types.AddRange([3, 4]);
            if (types.Count is > 0 and < 5) where += " AND (" + string.Join(" OR ", types.Select(t => $"EventType = {t}")) + ")";
            return c.Query(@"root\cimv2", "Win32_NTLogEvent", ct, where)
                .Select(e => new EventRow(e.Date("TimeGenerated"), EventQueryBuilder.ClassicType(e.Int("EventType")), e.Str("SourceName") ?? "?",
                    (int)((e.Long("EventCode") ?? 0) & 0xFFFF), EventQueryBuilder.FirstLine(e.Str("Message")), e.Str("Message")?.Trim() ?? string.Empty, log))
                .OrderByDescending(e => e.Time).Take(max).ToList();
        }, ct);
    }
}
