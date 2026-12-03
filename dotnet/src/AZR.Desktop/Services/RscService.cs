using Azr.Core;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>Remote Software Center data and actions through root\ccm\ClientSDK and root\ccm\dcm on the target.</summary>
public sealed class RscService(string computer)
{
    private const string Sdk = @"root\ccm\ClientSDK";

    private async Task<T> WithClient<T>(Func<CimClient, T> work, CancellationToken ct)
    {
        using var client = await CimClient.ConnectAsync(computer, ct);
        return await Task.Run(() => work(client), ct);
    }

    public Task<List<RscApplication>> ApplicationsAsync(CancellationToken ct) => WithClient(c => c.Query(Sdk, "CCM_Application", ct)
        .Select(i => new RscApplication(i.Str("Name"), i.Str("Publisher"), i.Str("SoftwareVersion"),
            ClientSdkText.InstallState(i.Str("InstallState")), ClientSdkText.EvaluationState(i.Int("EvaluationState")),
            i.Date("Deadline"), i.Bool("IsMachineTarget") ? "Device" : "User", i.Str("Id") ?? string.Empty, i.Str("Revision") ?? "0"))
        .OrderBy(a => a.Name).ToList(), ct);

    public Task<List<RscUpdate>> UpdatesAsync(CancellationToken ct) => WithClient(c => c.Query(Sdk, "CCM_SoftwareUpdate", ct)
        .Select(i => new RscUpdate(i.Str("Name"), i.Str("ArticleID"), i.Str("Publisher"), ClientSdkText.EvaluationState(i.Int("EvaluationState")),
            i.Int("PercentComplete"), i.Date("Deadline"), i.Str("UpdateID") ?? string.Empty))
        .OrderBy(u => u.Name).ToList(), ct);

    public Task<List<RscProgram>> ProgramsAsync(CancellationToken ct) => WithClient(c => c.Query(Sdk, "CCM_Program", ct)
        .Select(i => new RscProgram(i.Str("Name"), i.Str("PackageID"), i.Str("ProgramID"), i.Date("LastRunTimestamp"), i.Str("LastRunStatus"), i.Str("Description")))
        .OrderBy(p => p.Name).ToList(), ct);

    public Task<List<RscBaseline>> BaselinesAsync(CancellationToken ct) => WithClient(c => c.Query(@"root\ccm\dcm", "SMS_DesiredConfiguration", ct)
        .Select(i => new RscBaseline(i.Str("DisplayName"), i.Str("Version"), ClientSdkText.BaselineStatus(i.Int("Status")), i.Date("LastEvalTime")))
        .OrderBy(b => b.Name).ToList(), ct);

    /// <summary>Install or Uninstall through CCM_Application, the same call Software Center makes.</summary>
    public Task ApplicationActionAsync(RscApplication app, bool install, CancellationToken ct) => WithClient(c =>
    {
        var p = new CimMethodParametersCollection
        {
            CimMethodParameter.Create("EnforcePreference", 0u, CimType.UInt32, CimFlags.In),
            CimMethodParameter.Create("Id", RscIds.ApplicationId(app.Id), CimType.String, CimFlags.In),
            CimMethodParameter.Create("IsMachineTarget", app.IsMachineTarget, CimType.Boolean, CimFlags.In),
            CimMethodParameter.Create("IsRebootIfNeeded", false, CimType.Boolean, CimFlags.In),
            CimMethodParameter.Create("Priority", "High", CimType.String, CimFlags.In),
            CimMethodParameter.Create("Revision", RscIds.Revision(app.Revision), CimType.String, CimFlags.In),
        };
        c.InvokeStatic(Sdk, "CCM_Application", install ? "Install" : "Uninstall", p);
        return true;
    }, ct);

    /// <summary>Starts installation of the given updates through CCM_SoftwareUpdatesManager.InstallUpdates.</summary>
    public Task InstallUpdatesAsync(IReadOnlyCollection<RscUpdate> updates, CancellationToken ct) => WithClient(c =>
    {
        var ids = updates.Select(u => RscIds.UpdateId(u.UpdateId)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pick = c.Query(Sdk, "CCM_SoftwareUpdate", ct).Where(i => ids.Contains(i.Str("UpdateID") ?? string.Empty)).ToArray();
        if (pick.Length == 0) throw new InvalidOperationException("None of the selected updates is known to the client any more. Refresh the list.");
        var p = new CimMethodParametersCollection { CimMethodParameter.Create("CCMUpdates", pick, CimType.InstanceArray, CimFlags.In) };
        c.InvokeStatic(Sdk, "CCM_SoftwareUpdatesManager", "InstallUpdates", p);
        return true;
    }, ct);
}
