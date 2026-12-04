using System.Collections;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Shell;
using Azr.Desktop.Windows;

namespace Azr.Desktop.Pages;

/// <summary>The one-device windows: System Information, Client Information, Windows Security and the secret viewers.</summary>
public static class DevicePages
{
    private static Func<CancellationToken, Task<IList>> Rows<T>(Func<CancellationToken, Task<List<T>>> load) => async ct => await load(ct);

    private static Func<CancellationToken, Task<IList>> Demo<T>(Func<List<T>> rows) => async ct => { await Task.Delay(150, ct); return rows(); };

    private static Task Pretend(object _, CancellationToken ct) => Task.Delay(400, ct);

    public static ShellWindow SystemInfo(string computer, bool demo = false)
    {
        var s = new SystemInfoService(computer);
        Func<object, CancellationToken, Task> act(Func<object, CancellationToken, Task> real) => demo ? Pretend : real;
        PageDefinition[] pages =
        [
            new("Overview", Glyphs.Info, demo ? Demo(DemoData.SystemOverview) : Rows(s.OverviewAsync)),
            new("Disks", Glyphs.Disk, demo ? Demo(DemoData.Disks) : Rows(s.DisksAsync), Charts: r => DeviceCharts.Disks(r.Cast<DiskRow>())),
            new("Software", Glyphs.Apps, demo ? Demo(DemoData.Software) : Rows(s.SoftwareAsync), Actions:
            [
                new RowAction("Uninstall (MSI)", Risk.Destructive, act((r, ct) => s.UninstallMsiAsync((SoftwareRow)r, ct))),
            ], EmptyText: "No installed software was found in the registry."),
            new("Services", Glyphs.Services, demo ? Demo(DemoData.Services) : Rows(s.ServicesAsync), Charts: r => DeviceCharts.Services(r.Cast<ServiceRow>().ToList()), Actions:
            [
                new RowAction("Start", Risk.Change, act((r, ct) => s.ServiceAsync((ServiceRow)r, "StartService", ct))),
                new RowAction("Restart", Risk.Change, act((r, ct) => s.RestartServiceAsync((ServiceRow)r, ct))),
                new RowAction("Stop", Risk.Destructive, act((r, ct) => s.ServiceAsync((ServiceRow)r, "StopService", ct))),
            ]),
            new("Processes", Glyphs.Process, demo ? Demo(() => new List<ProcessRow>()) : Rows(s.ProcessesAsync), Actions:
            [
                new RowAction("End process", Risk.Destructive, act((r, ct) => s.EndProcessAsync((ProcessRow)r, ct))),
            ]),
            new("Installed Updates", Glyphs.Updates, demo ? Demo(() => new List<HotfixRow>()) : Rows(s.UpdatesAsync), EmptyText: "No updates are listed by Win32_QuickFixEngineering."),
            new("User Profiles", Glyphs.People, demo ? Demo(() => new List<ProfileRow>()) : Rows(s.ProfilesAsync), Actions:
            [
                new RowAction("Delete profile", Risk.Destructive, act((r, ct) => s.DeleteProfileAsync((ProfileRow)r, ct))),
            ], EmptyText: "No user profiles."),
            new("Sessions", Glyphs.Person, demo ? Demo(() => new List<SessionRow>()) : Rows(s.SessionsAsync), EmptyText: "Nobody is signed in."),
            new("Local Administrators", Glyphs.Admin, demo ? Demo(() => new List<LocalAdminRow>()) : Rows(s.LocalAdminsAsync)),
            new("Network", Glyphs.Network, demo ? Demo(() => new List<NetworkRow>()) : Rows(s.NetworkAsync)),
        ];
        return new ShellWindow($"System Information - {computer}", Sub(demo, "Hardware, Windows, software, services, processes, profiles and network"), pages, [computer]);
    }

    public static ShellWindow ClientInfo(string computer, bool demo = false)
    {
        var s = new ClientInfoService(computer);
        PageDefinition[] pages =
        [
            new("Overview", Glyphs.Info, demo ? Demo(DemoData.ClientOverview) : Rows(s.OverviewAsync)),
            new("Client Actions", Glyphs.Play, demo ? Demo(DemoData.ClientActions) : _ => Task.FromResult<IList>(ClientSchedules.All.ToList()), Actions:
            [
                new RowAction("Run selected", Risk.Change, demo ? Pretend : (r, ct) => s.TriggerAsync((ClientActionRow)r, ct)),
            ]),
            new("Cache", Glyphs.Folder, demo ? Demo(DemoData.CacheItems) : Rows(s.CacheAsync), EmptyText: "The client cache is empty."),
            new("Components", Glyphs.Component, demo ? Demo(() => new List<ComponentRow>()) : Rows(s.ComponentsAsync)),
        ];
        return new ShellWindow($"Client Information - {computer}", Sub(demo, "ConfigMgr client state, client actions, cache and components"), pages, [computer]);
    }

    public static ShellWindow WindowsSecurity(string computer, bool demo = false)
    {
        var s = new SecurityService(computer);
        RowAction[] defender =
        [
            new("Quick scan", Risk.Change, demo ? Pretend : (_, ct) => s.DefenderTaskAsync(DefenderTask.QuickScan, ct), NeedsSelection: false),
            new("Full scan", Risk.Change, demo ? Pretend : (_, ct) => s.DefenderTaskAsync(DefenderTask.FullScan, ct), NeedsSelection: false),
            new("Update definitions", Risk.Change, demo ? Pretend : (_, ct) => s.DefenderTaskAsync(DefenderTask.UpdateSignatures, ct), NeedsSelection: false),
        ];
        PageDefinition[] pages =
        [
            new("Overview", Glyphs.Shield, demo ? Demo(DemoData.SecurityOverview) : Rows(s.OverviewAsync), Actions: defender),
            new("Defender", Glyphs.Shield, demo ? Demo(DemoData.SecurityOverview) : Rows(s.DefenderAsync), Actions: defender),
            new("Exclusions", Glyphs.Blocked, demo ? Demo(() => new List<ExclusionRow>()) : Rows(s.ExclusionsAsync),
                EmptyText: "No Defender exclusions are set (or they are hidden from remote readers by policy)."),
            new("Firewall", Glyphs.Firewall, demo ? Demo(DemoData.FirewallProfiles) : Rows(s.FirewallAsync)),
            new("Firewall Rules", Glyphs.List, demo ? Demo(() => new List<FirewallRuleRow>()) : Rows(s.FirewallRulesAsync)),
            new("Device Guard", Glyphs.Admin, demo ? Demo(() => new List<InfoRow>()) : Rows(s.DeviceGuardAsync)),
            new("Boot and TPM", Glyphs.Chip, demo ? Demo(() => new List<InfoRow>()) : Rows(s.BootAsync)),
            new("BitLocker", Glyphs.Lock, demo ? Demo(DemoData.BitLockerVolumes) : Rows(s.BitLockerAsync),
                Charts: r => DeviceCharts.BitLocker(r.Cast<BitLockerVolumeRow>().ToList()), EmptyText: "BitLocker is not available on this device."),
        ];
        var w = new ShellWindow($"Windows Security - {computer}", Sub(demo, "Defender, firewall, Device Guard, Secure Boot, TPM and BitLocker"), pages, [computer]);
        if (!demo)
        {
            w.AddHeaderButton(HeaderButton("BitLocker key...", () => BitLockerKey(computer).Show()));
            w.AddHeaderButton(HeaderButton("LAPS password...", () => LapsPassword(computer).Show()));
        }
        return w;
    }

    public static SecretWindow BitLockerKey(string computer, bool demo = false) =>
        new("BitLocker Recovery Key", computer, "BitLockerRecoveryKey",
            demo ? _ => Task.FromResult(DemoData.Secrets("bitlocker")) : ct => SecretService.BitLockerKeysAsync(computer, ct));

    public static SecretWindow LapsPassword(string computer, bool demo = false) =>
        new("LAPS Password", computer, "LapsPassword",
            demo ? _ => Task.FromResult(DemoData.Secrets("laps")) : ct => SecretService.LapsPasswordsAsync(computer, ct));

    private static string Sub(bool demo, string text) => demo ? "Demo data: no device is contacted" : text;

    private static System.Windows.Controls.Button HeaderButton(string label, Action onClick)
    {
        var b = new System.Windows.Controls.Button { Content = label, Margin = new System.Windows.Thickness(8, 0, 0, 0) };
        b.Click += (_, _) => onClick();
        return b;
    }
}
