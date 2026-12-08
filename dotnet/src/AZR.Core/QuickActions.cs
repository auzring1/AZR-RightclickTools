namespace Azr.Core;

/// <summary>What a quick action does when it runs.</summary>
public enum QuickKind
{
    /// <summary>Starts one or more ConfigMgr client cycles (SMS_Client.TriggerSchedule).</summary>
    Cycles,
    /// <summary>Starts a fixed command line on the device (Win32_Process.Create), see <see cref="RemoteCommands"/>.</summary>
    Command,
    /// <summary>Restarts or stops the ConfigMgr client service.</summary>
    Service,
    /// <summary>Starts the client repair, falling back to ccmrepair.exe.</summary>
    Repair,
    /// <summary>Changes the client cache size.</summary>
    CacheSize,
    /// <summary>Opens a tool on this computer that points at the device (Remote Desktop, the C$ share, Computer Management).</summary>
    Launch,
    /// <summary>Checks that the device answers ping, WinRM and RPC.</summary>
    Ping,
}

/// <summary>What the person is asked to type before the action runs.</summary>
public enum QuickInput { None, Message, CacheSizeMb }

/// <summary>
/// A right-click action that needs no window of its own: it asks what it must, runs, and says so in a small dialog.
/// The ids are the ids in <c>src\Actions.psd1</c>, which is how the console menu names them; a test keeps both lists the same,
/// including each action's risk and whether it asks first.
/// </summary>
public sealed record QuickAction(string Id, string Title, IReadOnlyList<string> Cycles, QuickKind Kind = QuickKind.Cycles, Risk Risk = Risk.Change, bool Confirm = false, QuickInput Input = QuickInput.None)
{
    /// <summary>Schedule ids (SMS_Client.TriggerSchedule) in the order they run.</summary>
    public IEnumerable<string> ScheduleIds => Cycles.Select(c => ClientSchedules.All.First(a => a.Action == c).ScheduleId);

    /// <summary>True when the person is asked anything (a yes/no, the device name, or a value) before it runs.</summary>
    public bool PromptsBeforeRun => Confirm || Input != QuickInput.None;
}

public static class QuickActions
{
    public static IReadOnlyList<QuickAction> All { get; } =
    [
        Cycle("MachinePolicyRetrieval", "Machine Policy Retrieval & Evaluation"),
        Cycle("UserPolicyRetrieval", "User Policy Retrieval"),
        Cycle("HardwareInventory", "Hardware Inventory"),
        Cycle("SoftwareInventory", "Software Inventory"),
        Cycle("DiscoveryDataCollection", "Discovery Data Collection"),
        Cycle("SoftwareUpdatesScan", "Software Updates Scan"),
        Cycle("SoftwareUpdatesEvaluation", "Software Updates Deployment Evaluation"),
        Cycle("ApplicationEvaluation", "Application Deployment Evaluation"),
        Cycle("FileCollection", "File Collection"),
        Cycle("SoftwareMeteringUsage", "Software Metering Usage Report"),
        Cycle("WindowsInstallerSource", "Windows Installer Source List Update"),
        Cycle("SendUnsentStateMessages", "Send Unsent State Messages"),
        Cycle("ComplianceEvaluation", "Compliance (Baseline) Evaluation"),
        new("RefreshUpdateCompliance", "Refresh Update Compliance State", ["Software Updates Scan", "Software Updates Deployment Evaluation", "Send Unsent State Messages"]),

        Other("ClientHealthCheck", "Run Client Health Check", QuickKind.Command, Risk.Change, confirm: true),
        Other("ClearClientCache", "Clear Client Cache", QuickKind.Command, Risk.Change, confirm: true),
        Other("SetClientCacheSize", "Set Client Cache Size", QuickKind.CacheSize, Risk.Change, input: QuickInput.CacheSizeMb),
        Other("RestartCcmExec", "Restart ConfigMgr Client Service", QuickKind.Service, Risk.Change, confirm: true),
        Other("StopCcmExec", "Stop ConfigMgr Client Service", QuickKind.Service, Risk.Change, confirm: true),
        Other("RepairClient", "Repair ConfigMgr Client", QuickKind.Repair, Risk.Destructive, confirm: true),
        Other("UninstallClient", "Uninstall ConfigMgr Client", QuickKind.Command, Risk.Destructive, confirm: true),

        Other("Restart", "Restart (60 s warning)", QuickKind.Command, Risk.Destructive, confirm: true),
        Other("Shutdown", "Shut Down (60 s warning)", QuickKind.Command, Risk.Destructive, confirm: true),
        Other("AbortShutdown", "Cancel Pending Restart/Shutdown", QuickKind.Command, Risk.Change),
        Other("GpUpdate", "Group Policy Update", QuickKind.Command, Risk.Change),
        Other("SendNotification", "Send Message to User", QuickKind.Command, Risk.Change, input: QuickInput.Message),

        Other("Ping", "Ping / WinRM Test", QuickKind.Ping, Risk.Read),
        Other("Rdp", "Remote Desktop (RDP)", QuickKind.Launch, Risk.Read),
        Other("RdpAdmin", "Remote Desktop (Admin Console)", QuickKind.Launch, Risk.Read),
        Other("BrowseC", "Browse C$", QuickKind.Launch, Risk.Read),
        Other("ComputerManagement", "Computer Management", QuickKind.Launch, Risk.Read),
        Other("ClientLogs", "Open ConfigMgr Client Logs", QuickKind.Launch, Risk.Read),
        Other("RemoteShell", "Remote PowerShell", QuickKind.Launch, Risk.Read),
    ];

    public static QuickAction? Find(string id) => All.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static QuickAction Cycle(string id, string cycle) => new(id, cycle, [cycle]);

    private static QuickAction Other(string id, string title, QuickKind kind, Risk risk, bool confirm = false, QuickInput input = QuickInput.None) =>
        new(id, title, [], kind, risk, confirm, input);
}
