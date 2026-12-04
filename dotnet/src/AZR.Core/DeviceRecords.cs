namespace Azr.Core;

// Rows shown by the device windows (System Information, Client Information, Windows Security).
// Properties marked [HiddenColumn] are kept for actions but not shown in the grid or exports.

/// <summary>A labelled value for overview pages: Group / Item / Value.</summary>
public sealed record InfoRow(string Group, string Item, string? Value);

public sealed record SoftwareRow(string Name, string? Version, string? Publisher, string Architecture, string? ProductCode)
{
    public string Uninstall => ProductCode is null ? "Not MSI" : "MSI";
}

public sealed record ServiceRow(string Name, string? DisplayName, string? State, string? StartMode, string? Account);

public sealed record ProcessRow(string Name, int ProcessId, double WorkingSetMB, string? Owner, string? CommandLine);

public sealed record HotfixRow(string HotFixId, string? Description, DateTime? InstalledOn, string? InstalledBy);

public sealed record ProfileRow(string Path, bool Loaded, DateTime? LastUsed, string Sid);

public sealed record SessionRow(string User, string LogonType, DateTime? Started);

public sealed record LocalAdminRow(string Member, string Type, string? Sid);

public sealed record DiskRow(string Drive, string? Label, string? FileSystem, double SizeGB, double FreeGB)
{
    public int FreePercent => SizeGB > 0 ? (int)Math.Round(FreeGB * 100 / SizeGB) : 0;
}

public sealed record NetworkRow(string Adapter, string? IPAddress, string? Gateway, string? Dns, string? Mac, bool Dhcp);

public sealed record ClientActionRow(string Action, string Description, [property: HiddenColumn] string ScheduleId);

public sealed record CacheItemRow(string? Location, string? ContentId, string? ContentVersion, double SizeMB, int? References, DateTime? LastReferenced);

public sealed record ComponentRow(string Name, string? Version, string? State);

public sealed record ExclusionRow(string Type, string Value);

public sealed record FirewallProfileRow(string Profile, string Enabled, string DefaultInbound, string DefaultOutbound);

public sealed record FirewallRuleRow(string Name, string Enabled, string Direction, string Action, string? Group);

public sealed record BitLockerVolumeRow(string Volume, string Protection, string Conversion, int? PercentEncrypted, string Method, string Protectors, bool HasRecoveryPassword);

/// <summary>Built-in ConfigMgr client schedules (SMS_Client.TriggerSchedule), same IDs as the PowerShell module.</summary>
public static class ClientSchedules
{
    public static IReadOnlyList<ClientActionRow> All { get; } =
    [
        new("Machine Policy Retrieval & Evaluation", "Downloads and applies new machine policy.", "{00000000-0000-0000-0000-000000000021}"),
        new("Machine Policy Evaluation", "Applies machine policy already on the client.", "{00000000-0000-0000-0000-000000000022}"),
        new("User Policy Retrieval", "Downloads policy for the signed-in users.", "{00000000-0000-0000-0000-000000000026}"),
        new("User Policy Evaluation", "Applies user policy already on the client.", "{00000000-0000-0000-0000-000000000027}"),
        new("Hardware Inventory", "Collects and sends a hardware inventory delta.", "{00000000-0000-0000-0000-000000000001}"),
        new("Software Inventory", "Collects and sends software inventory.", "{00000000-0000-0000-0000-000000000002}"),
        new("Discovery Data Collection", "Sends a heartbeat discovery record.", "{00000000-0000-0000-0000-000000000003}"),
        new("Software Updates Scan", "Scans against the software update point.", "{00000000-0000-0000-0000-000000000113}"),
        new("Software Updates Deployment Evaluation", "Evaluates required software update deployments.", "{00000000-0000-0000-0000-000000000108}"),
        new("Application Deployment Evaluation", "Evaluates application deployments.", "{00000000-0000-0000-0000-000000000121}"),
        new("Compliance (Baseline) Evaluation", "Evaluates assigned configuration baselines.", "{00000000-0000-0000-0000-000000000071}"),
        new("File Collection", "Runs the file collection cycle.", "{00000000-0000-0000-0000-000000000010}"),
        new("Software Metering Usage Report", "Sends software metering usage data.", "{00000000-0000-0000-0000-000000000031}"),
        new("Windows Installer Source List Update", "Refreshes Windows Installer source locations.", "{00000000-0000-0000-0000-000000000032}"),
        new("Send Unsent State Messages", "Sends state messages the client has not delivered yet.", "{00000000-0000-0000-0000-000000000111}"),
    ];

    /// <summary>Only the known schedule IDs above may be triggered.</summary>
    public static string Validate(string scheduleId) =>
        All.Any(a => a.ScheduleId.Equals(scheduleId, StringComparison.OrdinalIgnoreCase)) ? scheduleId : throw new ArgumentException($"Unknown schedule ID '{scheduleId}'.");
}
