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
    /// <summary>Sends a Wake-on-LAN magic packet for the MAC addresses ConfigMgr has stored (SMS Provider).</summary>
    Wake,
    /// <summary>Lists the collections a device is a member of (opens a grid).</summary>
    Collections,
    /// <summary>Lists the device's recent status messages (opens a grid).</summary>
    StatusMessages,
    /// <summary>Adds the device to, or removes it from, a device collection with a direct membership rule.</summary>
    Membership,
    /// <summary>LAPS flavor and expiry from Active Directory. Never a password.</summary>
    LapsStatus,
    /// <summary>Sets the LAPS expiry to now so the client rotates the password.</summary>
    LapsRotate,
    /// <summary>Members of the local Administrators group.</summary>
    LocalAdmins,
    /// <summary>OS volume protection, recovery protector and AD key escrow (collections only).</summary>
    BitLockerCompliance,
    /// <summary>Members, clients and last membership change of a collection (collections only).</summary>
    CollectionSummary,
    /// <summary>Writes the members of a collection to a CSV file (collections only).</summary>
    ExportMembers,
    /// <summary>Unlocks, enables, disables or expires the password of a user in Active Directory.</summary>
    UserAccount,
    /// <summary>Asks ConfigMgr to redistribute every failed package to one distribution point.</summary>
    DpRedistribute,
}

/// <summary>Where a quick action can run: on one device, on every member of a collection, or both.</summary>
public enum QuickScope { Device, Collection, Both, User, DistributionPoint }

/// <summary>What the person is asked to type before the action runs.</summary>
/// <summary>CollectionToAdd and CollectionToRemove ask which device collection to use.</summary>
public enum QuickInput { None, Message, CacheSizeMb, CollectionToAdd, CollectionToRemove }

/// <summary>
/// A right-click action that needs no window of its own: it asks what it must, runs, and says so in a small dialog.
/// The ids are the ids in <c>src\Actions.psd1</c>, which is how the console menu names them; a test keeps both lists the same,
/// including each action's risk and whether it asks first.
/// </summary>
public sealed record QuickAction(string Id, string Title, IReadOnlyList<string> Cycles, QuickKind Kind = QuickKind.Cycles, Risk Risk = Risk.Change, bool Confirm = false, QuickInput Input = QuickInput.None, QuickScope Scope = QuickScope.Both, bool NeedsSite = false)
{
    /// <summary>True when it can run against every member of a collection.</summary>
    public bool RunsOnCollections => Scope is QuickScope.Collection or QuickScope.Both;

    /// <summary>True when it can run against one device.</summary>
    public bool RunsOnDevices => Scope is QuickScope.Device or QuickScope.Both;

    /// <summary>True when it acts on one user account.</summary>
    public bool RunsOnUsers => Scope == QuickScope.User;

    /// <summary>True when it acts on one distribution point.</summary>
    public bool RunsOnDistributionPoints => Scope == QuickScope.DistributionPoint;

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
        Other("RestartCcmExec", "Restart ConfigMgr Client Service", QuickKind.Service, Risk.Change, confirm: true, scope: QuickScope.Device),
        Other("StopCcmExec", "Stop ConfigMgr Client Service", QuickKind.Service, Risk.Change, confirm: true, scope: QuickScope.Device),
        Other("RepairClient", "Repair ConfigMgr Client", QuickKind.Repair, Risk.Destructive, confirm: true),
        Other("UninstallClient", "Uninstall ConfigMgr Client", QuickKind.Command, Risk.Destructive, confirm: true),

        Other("Restart", "Restart (60 s warning)", QuickKind.Command, Risk.Destructive, confirm: true),
        Other("Shutdown", "Shut Down (60 s warning)", QuickKind.Command, Risk.Destructive, confirm: true),
        Other("AbortShutdown", "Cancel Pending Restart/Shutdown", QuickKind.Command, Risk.Change),
        Other("GpUpdate", "Group Policy Update", QuickKind.Command, Risk.Change),
        Other("SendNotification", "Send Message to User", QuickKind.Command, Risk.Change, input: QuickInput.Message),

        Other("Ping", "Ping / WinRM Test", QuickKind.Ping, Risk.Read),
        Other("Rdp", "Remote Desktop (RDP)", QuickKind.Launch, Risk.Read, scope: QuickScope.Device),
        Other("RdpAdmin", "Remote Desktop (Admin Console)", QuickKind.Launch, Risk.Read, scope: QuickScope.Device),
        Other("BrowseC", "Browse C$", QuickKind.Launch, Risk.Read, scope: QuickScope.Device),
        Other("ComputerManagement", "Computer Management", QuickKind.Launch, Risk.Read, scope: QuickScope.Device),
        Other("ClientLogs", "Open ConfigMgr Client Logs", QuickKind.Launch, Risk.Read, scope: QuickScope.Device),
        Other("RemoteShell", "Remote PowerShell", QuickKind.Launch, Risk.Read, scope: QuickScope.Device),

        // These need the ConfigMgr site (the SMS Provider) or Active Directory.
        Other("WakeOnLan", "Wake-on-LAN", QuickKind.Wake, Risk.Change, confirm: true, site: true),
        Other("ShowCollections", "Show Collections of Device", QuickKind.Collections, Risk.Read, scope: QuickScope.Device, site: true),
        Other("StatusMessages", "Status Messages (last 24 h)", QuickKind.StatusMessages, Risk.Read, scope: QuickScope.Device, site: true),
        Other("AddToCollection", "Add to Collection", QuickKind.Membership, Risk.Change, input: QuickInput.CollectionToAdd, scope: QuickScope.Device, site: true),
        Other("RemoveFromCollection", "Remove from Collection", QuickKind.Membership, Risk.Change, input: QuickInput.CollectionToRemove, scope: QuickScope.Device, site: true),
        Other("LapsStatus", "LAPS Status", QuickKind.LapsStatus, Risk.Read),
        Other("LapsRotate", "Force LAPS Password Rotation", QuickKind.LapsRotate, Risk.Change, confirm: true, scope: QuickScope.Device),
        Other("LocalAdmins", "Local Administrators", QuickKind.LocalAdmins, Risk.Read),
        Other("BitLockerCompliance", "BitLocker Compliance (live)", QuickKind.BitLockerCompliance, Risk.Read, scope: QuickScope.Collection),
        Other("CollectionSummary", "Collection Health Summary", QuickKind.CollectionSummary, Risk.Read, scope: QuickScope.Collection),
        Other("ExportMembers", "Export Members to CSV", QuickKind.ExportMembers, Risk.Read, scope: QuickScope.Collection),

        // One user (Active Directory) and one distribution point (ConfigMgr).
        Other("UnlockUser", "Unlock Account", QuickKind.UserAccount, Risk.Change, confirm: true, scope: QuickScope.User),
        Other("EnableUser", "Enable Account", QuickKind.UserAccount, Risk.Change, confirm: true, scope: QuickScope.User),
        Other("DisableUser", "Disable Account", QuickKind.UserAccount, Risk.Destructive, confirm: true, scope: QuickScope.User),
        Other("ExpireUserPassword", "Require Password Change at Next Logon", QuickKind.UserAccount, Risk.Change, confirm: true, scope: QuickScope.User),
        Other("RedistributeFailed", "Redistribute Failed Content", QuickKind.DpRedistribute, Risk.Change, confirm: true, scope: QuickScope.DistributionPoint, site: true),
    ];

    public static QuickAction? Find(string id) => All.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static QuickAction Cycle(string id, string cycle) => new(id, cycle, [cycle]);

    private static QuickAction Other(string id, string title, QuickKind kind, Risk risk, bool confirm = false, QuickInput input = QuickInput.None, QuickScope scope = QuickScope.Both, bool site = false) =>
        new(id, title, [], kind, risk, confirm, input, scope, site);
}
