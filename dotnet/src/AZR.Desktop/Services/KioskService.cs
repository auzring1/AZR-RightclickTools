using Azr.Core;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>Kiosk Manager: Unified Write Filter state, volumes and exclusions through root\standardcimv2\embedded on the device.</summary>
public sealed class KioskService(string computer) : DeviceService(computer)
{
    private const string Ns = @"root\standardcimv2\embedded";

    private static InvalidOperationException NotInstalled() =>
        new("The Unified Write Filter is not available on this device. It is an optional Windows feature (Enterprise, Education and IoT editions) that must be turned on first.");

    private static CimInstance NextSession(CimClient c, string cls, CancellationToken ct, string? where = null)
    {
        var all = c.TryQuery(Ns, cls, ct, where);
        if (all.Count == 0) throw NotInstalled();
        return all.FirstOrDefault(i => i.NBool("CurrentSession") == false) ?? all[0];
    }

    private static IEnumerable<CimInstance> Items(CimMethodResult r, string name) =>
        r.OutParameters[name]?.Value is CimInstance[] list ? list : [];

    public Task<List<InfoRow>> OverviewAsync(CancellationToken ct) => With(c =>
    {
        var filters = c.TryQuery(Ns, "UWF_Filter", ct);
        if (filters.Count == 0) throw NotInstalled();
        var now = filters.FirstOrDefault(i => i.NBool("CurrentSession") == true);
        var next = filters.FirstOrDefault(i => i.NBool("CurrentSession") == false);
        var rows = new List<InfoRow>
        {
            new("Filter", "Unified Write Filter", UwfText.FilterState(now?.NBool("Enabled") == true, next?.NBool("Enabled") == true)),
        };
        var config = c.TryQuery(Ns, "UWF_OverlayConfig", ct);
        var cur = config.FirstOrDefault(i => i.NBool("CurrentSession") == true);
        var nxt = config.FirstOrDefault(i => i.NBool("CurrentSession") == false);
        rows.Add(new("Overlay", "Type", UwfText.OverlayType(cur?.Int("Type"))));
        rows.Add(new("Overlay", "Maximum size", UwfText.Mb(cur?.Long("MaximumSize"))));
        if (nxt is not null && nxt.Long("MaximumSize") != cur?.Long("MaximumSize")) rows.Add(new("Overlay", "Maximum size after restart", UwfText.Mb(nxt.Long("MaximumSize"))));
        var overlay = c.TryQuery(Ns, "UWF_Overlay", ct).FirstOrDefault();
        if (overlay is not null)
        {
            rows.Add(new("Overlay", "In use", UwfText.Mb(overlay.Long("OverlayConsumption"))));
            rows.Add(new("Overlay", "Free", UwfText.Mb(overlay.Long("AvailableSpace"))));
            rows.Add(new("Overlay", "Warning at", UwfText.Mb(overlay.Long("WarningOverlayThreshold"))));
            rows.Add(new("Overlay", "Critical at", UwfText.Mb(overlay.Long("CriticalOverlayThreshold"))));
        }
        return rows;
    }, ct);

    public Task<List<UwfVolumeRow>> VolumesAsync(CancellationToken ct) => With(c =>
    {
        var volumes = c.TryQuery(Ns, "UWF_Volume", ct);
        if (volumes.Count == 0 && c.TryQuery(Ns, "UWF_Filter", ct).Count == 0) throw NotInstalled();
        return volumes.Where(v => v.Str("DriveLetter") is { Length: > 0 }).GroupBy(v => v.Str("DriveLetter")!.ToUpperInvariant())
            .Select(g =>
            {
                var now = g.FirstOrDefault(v => v.NBool("CurrentSession") == true)?.NBool("Protected") == true;
                var next = g.FirstOrDefault(v => v.NBool("CurrentSession") == false)?.NBool("Protected") ?? now;
                return new UwfVolumeRow(g.Key, UwfText.Protection(now), UwfText.Protection(next), UwfText.VolumeChange(now, next));
            })
            .OrderBy(v => v.Volume).ToList();
    }, ct);

    public Task<List<UwfExclusionRow>> ExclusionsAsync(CancellationToken ct) => With(c =>
    {
        var rows = new List<UwfExclusionRow>();
        foreach (var v in c.TryQuery(Ns, "UWF_Volume", ct).Where(i => i.Str("DriveLetter") is { Length: > 0 }))
        {
            var drive = v.Str("DriveLetter")!.ToUpperInvariant();
            var inEffect = v.NBool("CurrentSession") == true ? "Yes" : "After restart";
            foreach (var f in Items(c.InvokeOn(Ns, v, "GetExclusions", check: false), "ExcludedFiles"))
                if (f.Str("FileName") is { Length: > 0 } name) rows.Add(new("File or folder", drive + name, inEffect, drive));
        }
        foreach (var r in c.TryQuery(Ns, "UWF_RegistryFilter", ct))
        {
            var inEffect = r.NBool("CurrentSession") == true ? "Yes" : "After restart";
            foreach (var k in Items(c.InvokeOn(Ns, r, "GetExclusions", check: false), "ExcludedKeys"))
                if (k.Str("RegistryKey") is { Length: > 0 } key) rows.Add(new("Registry key", key, inEffect, null));
        }
        // A setting is listed once: when it is in force now and also set for the next session, keep the "Yes" row.
        return rows.GroupBy(r => (r.Kind, r.Path)).Select(g => g.OrderByDescending(r => r.InEffect == "Yes").First())
            .OrderBy(r => r.Kind).ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    public Task SetFilterAsync(bool enable, CancellationToken ct) => With(c =>
        c.InvokeOn(Ns, NextSession(c, "UWF_Filter", ct), enable ? "Enable" : "Disable"), ct);

    public Task SetProtectedAsync(UwfVolumeRow row, bool protect, CancellationToken ct) => With(c =>
        c.InvokeOn(Ns, NextSession(c, "UWF_Volume", ct, $"DriveLetter = '{UwfText.Drive(row.Volume)}'"), protect ? "Protect" : "Unprotect"), ct);

    /// <summary>Adds a file or folder exclusion to the next session of the volume it is on.</summary>
    public Task AddFileExclusionAsync(string path, CancellationToken ct) => With(c =>
    {
        var (drive, rest) = UwfText.FileExclusion(path);
        if (UwfText.IsSystemFolder(rest)) throw new ArgumentException("Excluding the Windows folder itself would let changes to the operating system persist. Exclude a folder below it instead.");
        c.InvokeOn(Ns, NextSession(c, "UWF_Volume", ct, $"DriveLetter = '{drive}'"), "AddExclusion", [CimMethodParameter.Create("FileName", rest, CimType.String, CimFlags.In)]);
    }, ct);

    public Task AddRegistryExclusionAsync(string key, CancellationToken ct) => With(c =>
        c.InvokeOn(Ns, NextSession(c, "UWF_RegistryFilter", ct), "AddExclusion", [CimMethodParameter.Create("RegistryKey", UwfText.RegistryExclusion(key), CimType.String, CimFlags.In)]), ct);

    public Task RemoveExclusionAsync(UwfExclusionRow row, CancellationToken ct) => With(c =>
    {
        if (row.Kind == "Registry key")
        {
            c.InvokeOn(Ns, NextSession(c, "UWF_RegistryFilter", ct), "DeleteExclusion", [CimMethodParameter.Create("RegistryKey", UwfText.RegistryExclusion(row.Path), CimType.String, CimFlags.In)]);
            return;
        }
        var (drive, rest) = UwfText.FileExclusion(row.Path);
        c.InvokeOn(Ns, NextSession(c, "UWF_Volume", ct, $"DriveLetter = '{drive}'"), "DeleteExclusion", [CimMethodParameter.Create("FileName", rest, CimType.String, CimFlags.In)]);
    }, ct);

    /// <summary>Returns every setting to its default for the next session (filter off, no protected volumes, no exclusions).</summary>
    public Task ResetSettingsAsync(CancellationToken ct) => With(c => c.InvokeOn(Ns, NextSession(c, "UWF_Filter", ct), "ResetSettings"), ct);

    /// <summary>Restarts the device so the next-session settings take effect. Anything in the overlay is lost.</summary>
    public Task RestartAsync(CancellationToken ct) => With(c => c.InvokeOn(Ns, NextSession(c, "UWF_Filter", ct), "RestartSystem"), ct);
}
