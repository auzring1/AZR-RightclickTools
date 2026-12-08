using System.Collections;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Shell;

namespace Azr.Desktop.Pages;

/// <summary>The console dashboards: BitLocker, software update status, AD cleanup, content distribution and hardware/firmware audit.</summary>
public static class ConsoleDashboardPages
{
    private const int StaleDays = 90;
    private const int MaxDeviceRows = 5000;

    private static Func<CancellationToken, Task<IList>> Rows<T>(Func<CancellationToken, Task<List<T>>> load) => async ct => await load(ct);

    private static Func<CancellationToken, Task<IList>> Demo<T>(Func<List<T>> rows) => async ct => { await Task.Delay(150, ct); return rows(); };

    private static Task Pretend(object _, CancellationToken ct) => Task.Delay(400, ct);

    private static string[] Targets(SiteConnection? site) => site is null ? [] : [site.Server];

    private static string Sub(SiteConnection? site, string text) =>
        site is null ? "Demo data: no ConfigMgr site is contacted" : $"{text}. Site {site.SiteCode} on {site.Server}.";

    /// <summary>The page that says which inventory class a dashboard needs and whether the site has it, so "No inventory" and "Unknown" can be explained.</summary>
    private static PageDefinition InventoryCheck(SiteConnection? site, SmsProviderService? sms, IReadOnlyList<InventoryCheckSpec> specs, Func<List<InventoryCheckRow>> demo) =>
        new("Inventory check", Glyphs.Info, site is null ? Demo(demo) : Rows(ct => sms!.InventoryCheckAsync(specs, ct)),
            EmptyText: "Nothing was checked.");

    public static ShellWindow BitLocker(SiteConnection? site)
    {
        var sms = site is null ? null : new SmsProviderService(site);
        Func<CancellationToken, Task<IList>> load = site is null ? Demo(DemoData.BitLocker) : async ct =>
        {
            var keys = await AdDirectory.BitLockerKeyHostsAsync(ct);
            return await sms!.BitLockerAsync(keys, ct);
        };
        PageDefinition[] pages =
        [
            new("Devices", Glyphs.Lock, load, Charts: r => BitLockerDashboard.Charts(r.Cast<BitLockerRow>().ToList()), EmptyText: "No devices with a ConfigMgr client were found."),
            InventoryCheck(site, sms, InventoryChecks.BitLocker, DemoData.InventoryCheckBitLocker),
        ];
        return new ShellWindow("BitLocker Compliance", Sub(site, "ConfigMgr BitLocker inventory compared with recovery keys in Active Directory. Keys are never read"), pages, Targets(site));
    }

    public static ShellWindow UpdateStatus(SiteConnection? site)
    {
        var sms = site is null ? null : new SmsProviderService(site);
        var scan = ClientSchedules.All.First(a => a.Action == "Software Updates Scan");
        PageDefinition[] pages =
        [
            new("Deployments", Glyphs.Updates, site is null ? Demo(DemoData.UpdateDeployments) : Rows(sms!.UpdateDeploymentsAsync),
                Charts: r => UpdateStatusDashboard.DeploymentCharts(r.Cast<UpdateDeploymentRow>().ToList()), EmptyText: "There are no software update deployments."),
            new("Devices needing attention", Glyphs.Computer, site is null ? Demo(DemoData.UpdateDevices) : Rows(ct => sms!.UpdateDevicesAsync(MaxDeviceRows, ct)),
                Charts: r => UpdateStatusDashboard.DeviceCharts(r.Cast<UpdateDeviceRow>().ToList()),
                Actions:
                [
                    new RowAction("Scan for updates", Risk.Change, site is null ? Pretend : (r, ct) => new ClientInfoService(((UpdateDeviceRow)r).Device)
                        .TriggerAsync(scan, ct)),
                ], EmptyText: "Every device is compliant with its deployments."),
        ];
        return new ShellWindow("Software Update Deployment Status", Sub(site, "Compliance of software update deployments; scan a device to refresh its state"), pages, Targets(site));
    }

    public static ShellWindow AdCleanup(SiteConnection? site)
    {
        var sms = site is null ? null : new SmsProviderService(site);
        Func<CancellationToken, Task<IList>> load = site is null ? Demo(() => DemoData.AdCleanup(DateTime.Now)) : async ct =>
        {
            var ad = await AdDirectory.ComputersAsync(ct);
            var cm = await sms!.DevicesAsync(ct);
            return AdCleanupDashboard.Compare(ad, cm, DateTime.Now, StaleDays);
        };
        PageDefinition[] pages =
        [
            new("Computers", Glyphs.Cleanup, load, Charts: r => AdCleanupDashboard.Charts(r.Cast<CleanupRow>().ToList()),
                Actions:
                [
                    new RowAction("Disable in AD", Risk.Destructive, site is null ? Pretend : (r, ct) => DisableAsync((CleanupRow)r, ct)),
                    new RowAction("Remove from ConfigMgr", Risk.Destructive, site is null ? Pretend : (r, ct) => sms!.DeleteDeviceAsync((CleanupRow)r, ct)),
                ], EmptyText: "No computers were found."),
        ];
        return new ShellWindow("Active Directory Cleanup", Sub(site, $"Computers in AD and ConfigMgr, with stale meaning no activity for {StaleDays} days. Active computers in both cannot be removed from here"), pages, Targets(site));
    }

    private static Task DisableAsync(CleanupRow row, CancellationToken ct)
    {
        if (!AdCleanupDashboard.MayClean(row)) throw new InvalidOperationException($"{row.Name} is active in both places and is not disabled from here.");
        if (row.DistinguishedName is not { Length: > 0 } dn) throw new InvalidOperationException($"{row.Name} is not in Active Directory.");
        return AdDirectory.DisableComputerAsync(dn, ct);
    }

    public static ShellWindow ContentDistribution(SiteConnection? site)
    {
        var sms = site is null ? null : new SmsProviderService(site);
        PageDefinition[] pages =
        [
            new("Distribution points", Glyphs.Network, site is null ? Demo(DemoData.DistributionPoints) : Rows(sms!.DistributionPointsAsync),
                Charts: r => ContentDashboard.PointCharts(r.Cast<DistributionPointRow>().ToList()), EmptyText: "No distribution point has content."),
            new("Content to fix", Glyphs.List, site is null ? Demo(DemoData.Content) : Rows(sms!.ContentAsync),
                Charts: r => ContentDashboard.ContentCharts(r.Cast<ContentRow>().ToList()),
                Actions:
                [
                    new RowAction("Redistribute", Risk.Change, site is null ? Pretend : (r, ct) => sms!.RedistributeAsync((ContentRow)r, ct)),
                ], EmptyText: "All content is installed on its distribution points."),
        ];
        return new ShellWindow("Content Distribution Monitor", Sub(site, "Content state per distribution point; redistribute failed or stuck content"), pages, Targets(site));
    }

    public static ShellWindow Hardware(SiteConnection? site)
    {
        var sms = site is null ? null : new SmsProviderService(site);
        PageDefinition[] pages =
        [
            new("Devices", Glyphs.Chip, site is null ? Demo(() => DemoData.Hardware(DateTime.Now)) : Rows(sms!.HardwareAsync),
                Charts: r => HardwareDashboard.Charts(r.Cast<HardwareRow>().ToList()), EmptyText: "No hardware inventory was found."),
            InventoryCheck(site, sms, InventoryChecks.Hardware, DemoData.InventoryCheckHardware),
        ];
        return new ShellWindow("Hardware and Firmware Audit", Sub(site, "Manufacturer, model, chassis, BIOS, boot mode, Secure Boot and TPM from hardware inventory"), pages, Targets(site));
    }
}
