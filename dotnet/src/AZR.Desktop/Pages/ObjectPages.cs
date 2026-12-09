using System.Collections;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Shell;

namespace Azr.Desktop.Pages;

/// <summary>Windows for one user, one application and one distribution point (the console's User, Application and DP nodes).</summary>
public static class ObjectPages
{
    private static Func<CancellationToken, Task<IList>> Rows<T>(Func<CancellationToken, Task<List<T>>> load) => async ct => await load(ct);

    private static Func<CancellationToken, Task<IList>> Demo<T>(Func<List<T>> rows) => async ct => { await Task.Delay(150, ct); return rows(); };

    private static Task Pretend(CancellationToken ct) => Task.Delay(400, ct);

    private static string Where(SiteConnection? site) => site is null ? "Demo data: nothing is contacted" : $"Site {site.SiteCode} on {site.Server}";

    public static ShellWindow User(string user, SiteConnection? site, bool demo)
    {
        var ad = new UserService(user);
        var sms = site is null ? null : new SmsProviderService(site);
        RowAction Account(string label, Risk risk, Func<CancellationToken, Task> run) =>
            new(label, risk, (_, ct) => demo ? Pretend(ct) : run(ct), NeedsSelection: false);
        PageDefinition[] pages =
        [
            new("Account", Glyphs.Person, demo ? Demo(DemoData.UserOverview) : Rows(ad.OverviewAsync), Actions:
            [
                Account("Unlock", Risk.Change, ad.UnlockAsync),
                Account("Enable", Risk.Change, ct => ad.SetEnabledAsync(true, ct)),
                Account("Disable", Risk.Destructive, ct => ad.SetEnabledAsync(false, ct)),
                Account("Expire password", Risk.Change, ad.ForcePasswordChangeAsync),
            ]),
            new("Groups", Glyphs.People, demo ? Demo(DemoData.UserGroups) : Rows(ad.GroupsAsync), EmptyText: "The user is not a member of any group besides the primary group."),
            new("Devices", Glyphs.Computer, demo ? Demo(DemoData.UserDevices) : Rows(ct => sms!.UserDevicesAsync(user, ct)), EmptyText: "No primary devices are recorded for this user."),
            new("Collections", Glyphs.List, demo ? Demo(DemoData.UserCollections) : Rows(ct => sms!.UserCollectionsAsync(user, ct)), Actions:
            [
                new RowAction("Add to collection", Risk.Change, demo ? (_, ct) => Pretend(ct) : (r, ct) => sms!.AddUserToCollectionAsync(user, (UserCollectionRow)r, ct)),
            ], EmptyText: "There are no user collections."),
        ];
        return new ShellWindow($"User - {user}", $"Account details from Active Directory and device and collection links from ConfigMgr. {Where(site)}.", pages, [user]);
    }

    public static ShellWindow Application(string app, SiteConnection? site, bool demo)
    {
        var sms = site is null ? null : new SmsProviderService(site);
        PageDefinition[] pages =
        [
            new("Deployments", Glyphs.Apps, demo ? Demo(DemoData.AppDeployments) : Rows(ct => sms!.ApplicationDeploymentsAsync(app, ct)),
                Charts: r => AppDeployments.Charts(r.Cast<AppDeploymentRow>().ToList()), EmptyText: "This application has no deployments."),
            new("Distribution", Glyphs.Network, demo ? Demo(DemoData.DpContent) : Rows(ct => sms!.ApplicationContentAsync(app, ct)),
                Charts: r => DpContent.Charts(r.Cast<ContentRow>().ToList()),
                Actions: [new RowAction("Redistribute", Risk.Change, demo ? (_, ct) => Pretend(ct) : (r, ct) => sms!.RedistributeAsync((ContentRow)r, ct))],
                EmptyText: "This application's content is not targeted at any distribution point."),
        ];
        return new ShellWindow($"Application - {app}", $"Where the application is deployed and how it is going. {Where(site)}.", pages, [app]);
    }

    public static ShellWindow DistributionPoint(string dp, SiteConnection? site, bool demo)
    {
        var sms = site is null ? null : new SmsProviderService(site);
        PageDefinition[] pages =
        [
            new("Content", Glyphs.Network, demo ? Demo(DemoData.DpContent) : Rows(ct => sms!.DistributionPointContentAsync(dp, ct)),
                Charts: r => DpContent.Charts(r.Cast<ContentRow>().ToList()),
                Actions: [new RowAction("Redistribute", Risk.Change, demo ? (_, ct) => Pretend(ct) : (r, ct) => sms!.RedistributeAsync((ContentRow)r, ct))],
                EmptyText: "No content is targeted at this distribution point."),
            new("Failed", Glyphs.Blocked, demo ? Demo(() => DemoData.DpContent().Where(r => ContentDashboard.IsFailed(r.StateCode)).ToList()) : Rows(async ct => (await sms!.DistributionPointContentAsync(dp, ct)).Where(r => ContentDashboard.IsFailed(r.StateCode)).ToList()),
                Charts: r => DpContent.Charts(r.Cast<ContentRow>().ToList()),
                Actions: [new RowAction("Redistribute", Risk.Change, demo ? (_, ct) => Pretend(ct) : (r, ct) => sms!.RedistributeAsync((ContentRow)r, ct))],
                EmptyText: "No content on this distribution point has failed."),
        ];
        return new ShellWindow($"Distribution Point - {dp}", $"Content on this distribution point, failed items first. {Where(site)}.", pages, [dp]);
    }

    public static ShellWindow Kiosk(string computer, bool demo)
    {
        var uwf = new KioskService(computer);
        RowAction Device(string label, Risk risk, Func<CancellationToken, Task> run) =>
            new(label, risk, (_, ct) => demo ? Pretend(ct) : run(ct), NeedsSelection: false);

        // The input dialogs run before the first await, so they are shown on the UI thread.
        async Task AddFile(CancellationToken ct)
        {
            var path = Windows.FormDialog.Ask(null, "Add file or folder exclusion", "Full path on the device, for example C:\\ProgramData\\Contoso\\Logs", okText: "Add");
            if (path is not null) await (demo ? Pretend(ct) : uwf.AddFileExclusionAsync(path, ct));
        }
        async Task AddRegistry(CancellationToken ct)
        {
            var key = Windows.FormDialog.Ask(null, "Add registry key exclusion", "Key under HKEY_LOCAL_MACHINE, for example HKEY_LOCAL_MACHINE\\SOFTWARE\\Contoso", okText: "Add");
            if (key is not null) await (demo ? Pretend(ct) : uwf.AddRegistryExclusionAsync(key, ct));
        }

        PageDefinition[] pages =
        [
            new("Overview", Glyphs.Shield, demo ? Demo(DemoData.KioskOverview) : Rows(uwf.OverviewAsync), Actions:
            [
                Device("Turn on", Risk.Change, ct => uwf.SetFilterAsync(true, ct)),
                Device("Turn off", Risk.Change, ct => uwf.SetFilterAsync(false, ct)),
                Device("Restart", Risk.Destructive, uwf.RestartAsync),
                Device("Reset", Risk.Destructive, uwf.ResetSettingsAsync),
            ]),
            new("Volumes", Glyphs.Disk, demo ? Demo(DemoData.KioskVolumes) : Rows(uwf.VolumesAsync), Charts: r => UwfText.VolumeCharts(r.Cast<UwfVolumeRow>().ToList()), Actions:
            [
                new RowAction("Protect", Risk.Change, (r, ct) => demo ? Pretend(ct) : uwf.SetProtectedAsync((UwfVolumeRow)r, true, ct)),
                new RowAction("Unprotect", Risk.Change, (r, ct) => demo ? Pretend(ct) : uwf.SetProtectedAsync((UwfVolumeRow)r, false, ct)),
            ], EmptyText: "No volumes are listed by the Unified Write Filter."),
            new("Exclusions", Glyphs.Blocked, demo ? Demo(DemoData.KioskExclusions) : Rows(uwf.ExclusionsAsync), Actions:
            [
                Device("Add file or folder...", Risk.Change, AddFile),
                Device("Add registry key...", Risk.Change, AddRegistry),
                new RowAction("Remove", Risk.Change, (r, ct) => demo ? Pretend(ct) : uwf.RemoveExclusionAsync((UwfExclusionRow)r, ct)),
            ], EmptyText: "Nothing is excluded from the write filter."),
        ];
        return new ShellWindow($"Kiosk Manager - {computer}", $"Unified Write Filter on the device. Changes apply after a restart. {(demo ? "Demo data: nothing is contacted." : string.Empty)}".Trim(), pages, [computer]);
    }
}
