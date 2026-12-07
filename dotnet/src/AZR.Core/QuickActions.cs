namespace Azr.Core;

/// <summary>
/// A right-click action that needs no window: it starts one or more client cycles and says so.
/// The ids are the ids in <c>src\Actions.psd1</c>, which is how the console menu names them (a test keeps both lists the same).
/// </summary>
public sealed record QuickAction(string Id, string Title, IReadOnlyList<string> Cycles)
{
    /// <summary>Schedule ids (SMS_Client.TriggerSchedule) in the order they run.</summary>
    public IEnumerable<string> ScheduleIds => Cycles.Select(c => ClientSchedules.All.First(a => a.Action == c).ScheduleId);
}

public static class QuickActions
{
    public static IReadOnlyList<QuickAction> All { get; } =
    [
        Single("MachinePolicyRetrieval", "Machine Policy Retrieval & Evaluation"),
        Single("UserPolicyRetrieval", "User Policy Retrieval"),
        Single("HardwareInventory", "Hardware Inventory"),
        Single("SoftwareInventory", "Software Inventory"),
        Single("DiscoveryDataCollection", "Discovery Data Collection"),
        Single("SoftwareUpdatesScan", "Software Updates Scan"),
        Single("SoftwareUpdatesEvaluation", "Software Updates Deployment Evaluation"),
        Single("ApplicationEvaluation", "Application Deployment Evaluation"),
        Single("FileCollection", "File Collection"),
        Single("SoftwareMeteringUsage", "Software Metering Usage Report"),
        Single("WindowsInstallerSource", "Windows Installer Source List Update"),
        Single("SendUnsentStateMessages", "Send Unsent State Messages"),
        Single("ComplianceEvaluation", "Compliance (Baseline) Evaluation"),
        new("RefreshUpdateCompliance", "Refresh Update Compliance State", ["Software Updates Scan", "Software Updates Deployment Evaluation", "Send Unsent State Messages"]),
    ];

    public static QuickAction? Find(string id) => All.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static QuickAction Single(string id, string cycle) => new(id, cycle, [cycle]);
}
