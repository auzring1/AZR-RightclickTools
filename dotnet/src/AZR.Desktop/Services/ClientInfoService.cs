using Azr.Core;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>Client Information: ConfigMgr client state, client actions, cache and installed components (root\ccm).</summary>
public sealed class ClientInfoService(string computer) : DeviceService(computer)
{
    protected override bool PreferDcom => true;

    private const string Ccm = @"root\ccm";

    public Task<List<InfoRow>> OverviewAsync(CancellationToken ct) => With(c =>
    {
        var rows = new List<InfoRow>();
        var client = c.Query(Ccm, "SMS_Client", ct).FirstOrDefault() ?? throw new InvalidOperationException("The ConfigMgr client is not installed or not running on this device.");
        rows.Add(new("Client", "Version", client.Str("ClientVersion")));
        rows.Add(new("Client", "Client ID", c.TryQuery(Ccm, "CCM_Client", ct).FirstOrDefault()?.Str("ClientId")));
        var authority = c.TryQuery(Ccm, "SMS_Authority", ct).FirstOrDefault();
        rows.Add(new("Client", "Site", authority?.Str("Name")?.Replace("SMS:", string.Empty, StringComparison.Ordinal)));
        rows.Add(new("Client", "Management point", authority?.Str("CurrentManagementPoint")));
        rows.Add(new("Client", "Internet-facing", c.RegDword(@"SOFTWARE\Microsoft\CCM\Security", "ClientAlwaysOnInternet") == 1 ? "Always on internet" : "Intranet or auto-detect"));
        try
        {
            var r = c.Call(@"root\ccm\ClientSDK", "CCM_ClientUtilities", "DetermineIfRebootPending");
            var pending = r.OutParameters["RebootPending"]?.Value is true || r.OutParameters["IsHardRebootPending"]?.Value is true;
            rows.Add(new("Client", "Pending restart", pending ? "Yes" : "No"));
        }
        catch (CimException) { rows.Add(new("Client", "Pending restart", "Unknown")); }
        var cache = c.TryQuery(@"root\ccm\SoftMgmtAgent", "CacheConfig", ct).FirstOrDefault();
        if (cache is not null)
        {
            rows.Add(new("Cache", "Location", cache.Str("Location")));
            rows.Add(new("Cache", "Size", $"{cache.Long("Size"):N0} MB"));
        }
        var hinv = c.TryQuery(@"root\ccm\invagt", "InventoryActionStatus", ct, "InventoryActionID = '{00000000-0000-0000-0000-000000000001}'").FirstOrDefault();
        rows.Add(new("Last cycle", "Hardware inventory", hinv?.Date("LastCycleStartedDate")?.ToString("g") ?? "Never or unknown"));
        var sinv = c.TryQuery(@"root\ccm\invagt", "InventoryActionStatus", ct, "InventoryActionID = '{00000000-0000-0000-0000-000000000002}'").FirstOrDefault();
        rows.Add(new("Last cycle", "Software inventory", sinv?.Date("LastCycleStartedDate")?.ToString("g") ?? "Never or unknown"));
        var heartbeat = c.TryQuery(@"root\ccm\invagt", "InventoryActionStatus", ct, "InventoryActionID = '{00000000-0000-0000-0000-000000000003}'").FirstOrDefault();
        rows.Add(new("Last cycle", "Heartbeat discovery", heartbeat?.Date("LastCycleStartedDate")?.ToString("g") ?? "Never or unknown"));
        return rows;
    }, ct);

    public Task TriggerAsync(ClientActionRow row, CancellationToken ct) => With(c =>
        c.InvokeStatic(Ccm, "SMS_Client", "TriggerSchedule",
            [CimMethodParameter.Create("sScheduleID", ClientSchedules.Validate(row.ScheduleId), CimType.String, CimFlags.In)]), ct);

    public Task<List<CacheItemRow>> CacheAsync(CancellationToken ct) => With(c => c.TryQuery(@"root\ccm\SoftMgmtAgent", "CacheInfoEx", ct)
        .Select(i => new CacheItemRow(i.Str("Location"), i.Str("ContentId"), i.Str("ContentVer"), Math.Round((i.Long("ContentSize") ?? 0) / 1024d, 1),
            i.Int("ReferenceCount"), i.Date("LastReferenced")))
        .OrderByDescending(i => i.LastReferenced).ToList(), ct);

    public Task<List<ComponentRow>> ComponentsAsync(CancellationToken ct) => With(c =>
    {
        var states = c.TryQuery(Ccm, "CCM_InstalledComponent", ct);
        return states.Select(i => new ComponentRow(i.Str("DisplayName") ?? i.Str("Name") ?? "?", i.Str("Version"), "Installed"))
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);
}
