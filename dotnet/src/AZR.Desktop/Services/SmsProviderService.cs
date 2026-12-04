using Azr.Core;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>Console dashboard data from the SMS Provider (root\sms\site_XXX). Read-only except Redistribute and the two cleanup deletes.</summary>
public sealed class SmsProviderService(SiteConnection site) : DeviceService(site.Server)
{
    private string Ns => site.Namespace;

    // ---- BitLocker ----

    public Task<List<BitLockerRow>> BitLockerAsync(HashSet<string> keyHosts, CancellationToken ct) => With(c =>
    {
        var devices = c.Query(Ns, "SMS_R_System", ct, "Client = 1 AND Obsolete = 0");
        var volumes = c.TryQuery(Ns, "SMS_G_System_ENCRYPTABLE_VOLUME", ct)
            .GroupBy(v => v.Long("ResourceID") ?? 0)
            .ToDictionary(g => g.Key, g => g.Select(v => new InventoryVolume(v.Str("DriveLetter") ?? "?", v.Int("ProtectionStatus"), v.Int("ConversionStatus"), v.Int("EncryptionMethod"))).ToList());
        var rows = new List<BitLockerRow>();
        foreach (var d in devices)
        {
            var name = d.Str("Name") ?? "?";
            volumes.TryGetValue(d.Long("ResourceID") ?? 0, out var vols);
            rows.Add(BitLockerDashboard.Classify(name, d.Str("OperatingSystemNameandVersion"), vols ?? [], keyHosts.Contains(name)));
        }
        return rows.OrderBy(r => r.State).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    // ---- software updates ----

    public Task<List<UpdateDeploymentRow>> UpdateDeploymentsAsync(CancellationToken ct) => With(c => c.Query(Ns, "SMS_DeploymentSummary", ct, "FeatureType = 5")
        .Select(i =>
        {
            var targeted = i.Int("NumberTargeted") ?? 0;
            var ok = i.Int("NumberSuccess") ?? 0;
            var progress = i.Int("NumberInProgress") ?? 0;
            var errors = i.Int("NumberErrors") ?? 0;
            var unknown = (i.Int("NumberUnknown") ?? 0) + (i.Int("NumberOther") ?? 0);
            return UpdateStatusDashboard.Deployment(i.Str("SoftwareName") ?? i.Str("AssignmentName") ?? "?", i.Str("CollectionName") ?? "?",
                targeted, ok, progress, errors, unknown, i.Date("EnforcementDeadline"), i.Str("DeploymentID") ?? string.Empty);
        })
        .OrderBy(d => d.CompliancePercent).ThenBy(d => d.Name).ToList(), ct);

    /// <summary>Devices that are not compliant with a software update deployment (at most <paramref name="max"/> rows).</summary>
    public Task<List<UpdateDeviceRow>> UpdateDevicesAsync(int max, CancellationToken ct) => With(c =>
    {
        var names = c.Query(Ns, "SMS_DeploymentSummary", ct, "FeatureType = 5")
            .Where(i => i.Str("DeploymentID") is not null)
            .ToDictionary(i => i.Str("DeploymentID")!, i => i.Str("SoftwareName") ?? "?", StringComparer.OrdinalIgnoreCase);
        var rows = new List<UpdateDeviceRow>();
        foreach (var i in c.TryQuery(Ns, "SMS_SUMDeploymentAssetDetails", ct, "StatusType <> 1"))
        {
            if (rows.Count >= max) break;
            var id = i.Str("AssignmentID") ?? i.Str("DeploymentID") ?? string.Empty;
            var name = i.Str("DeviceName") ?? i.Str("MachineName");
            if (name is null) continue;
            rows.Add(new(name, names.GetValueOrDefault(id) ?? i.Str("SoftwareName") ?? id, UpdateStatusDashboard.StatusText(i.Int("StatusType")), i.Date("StatusTime"), i.Str("ResourceID")));
        }
        return rows.OrderBy(r => r.Status).ThenBy(r => r.Device, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    // ---- AD cleanup ----

    public Task<List<CmDevice>> DevicesAsync(CancellationToken ct) => With(c => c.Query(Ns, "SMS_R_System", ct)
        .Where(i => i.Str("Name") is not null)
        .Select(i => new CmDevice(i.Str("Name")!, i.Long("ResourceID") ?? 0, i.Bool("Client") || i.Int("Client") == 1, i.Date("LastLogonTimestamp"), i.Str("OperatingSystemNameandVersion")))
        .ToList(), ct);

    /// <summary>Removes the device record from ConfigMgr (not from AD). Only rows the dashboard says are not active.</summary>
    public Task DeleteDeviceAsync(CleanupRow row, CancellationToken ct) => With(c =>
    {
        if (!AdCleanupDashboard.MayClean(row)) throw new InvalidOperationException($"{row.Name} is active in both places and is not removed from here.");
        if (row.ResourceId is null or 0) throw new InvalidOperationException($"{row.Name} is not in ConfigMgr.");
        var id = row.ResourceId.Value;
        var device = c.Query(Ns, "SMS_R_System", ct, $"ResourceID = {id.ToString(System.Globalization.CultureInfo.InvariantCulture)}").FirstOrDefault()
            ?? throw new InvalidOperationException($"{row.Name} is already gone from ConfigMgr. Refresh the list.");
        c.Delete(Ns, device);
    }, ct);

    // ---- content distribution ----

    private IReadOnlyList<(string Nal, string Site, string PackageId, int State, string? Detail, DateTime? Updated)> Summaries(CimClient c, CancellationToken ct) =>
        c.TryQuery(Ns, "SMS_PackageStatusDistPointsSummarizer", ct)
            .Select(i => (i.Str("ServerNALPath") ?? string.Empty, i.Str("SiteCode") ?? string.Empty, i.Str("PackageID") ?? string.Empty, i.Int("State") ?? -1,
                i.Str("InstallStatus"), i.Date("SummaryDate") ?? i.Date("LastCopied")))
            .ToList();

    public Task<List<DistributionPointRow>> DistributionPointsAsync(CancellationToken ct) => With(c => Summaries(c, ct)
        .GroupBy(s => s.Nal)
        .Select(g =>
        {
            var installed = g.Count(s => s.State == 0);
            var progress = g.Count(s => ContentDashboard.IsPending(s.State));
            var errors = g.Count(s => ContentDashboard.IsFailed(s.State));
            var unknown = g.Count() - installed - progress - errors;
            return new DistributionPointRow(ContentDashboard.ServerName(g.Key), g.First().Site, installed, progress, errors, unknown, ContentDashboard.Health(errors, progress, unknown));
        })
        .OrderByDescending(d => d.Errors).ThenBy(d => d.Name).ToList(), ct);

    /// <summary>Content that is not installed on a DP: failed, retrying, pending or updating.</summary>
    public Task<List<ContentRow>> ContentAsync(CancellationToken ct) => With(c =>
    {
        var names = c.TryQuery(Ns, "SMS_PackageBaseclass", ct).Where(p => p.Str("PackageID") is not null)
            .GroupBy(p => p.Str("PackageID")!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Str("Name") ?? g.Key, StringComparer.OrdinalIgnoreCase);
        return Summaries(c, ct).Where(s => s.State != 0)
            .Select(s => new ContentRow(ContentDashboard.ServerName(s.Nal), s.PackageId, names.GetValueOrDefault(s.PackageId) ?? s.PackageId,
                ContentDashboard.StateText(s.State), s.Detail ?? string.Empty, s.Updated, s.Nal, s.State))
            .OrderBy(r => ContentDashboard.IsFailed(r.StateCode) ? 0 : 1).ThenBy(r => r.DistributionPoint).ThenBy(r => r.Package).ToList();
    }, ct);

    /// <summary>Asks ConfigMgr to redistribute one package to one distribution point (SMS_DistributionPoint.RefreshNow).</summary>
    public Task RedistributeAsync(ContentRow row, CancellationToken ct) => With(c =>
    {
        var id = ContentDashboard.PackageId(row.PackageId);
        var dp = c.Query(Ns, "SMS_DistributionPoint", ct, $"PackageID = '{id}'")
            .FirstOrDefault(i => string.Equals(i.Str("ServerNALPath"), row.ServerNalPath, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{row.Package} is no longer targeted at {row.DistributionPoint}. Refresh the list.");
        c.SetProperty(Ns, dp, "RefreshNow", true);
    }, ct);

    // ---- hardware and firmware ----

    public Task<List<HardwareRow>> HardwareAsync(CancellationToken ct) => With(c =>
    {
        Dictionary<long, CimInstance> By(string cls) => c.TryQuery(Ns, cls, ct).Where(i => i.Long("ResourceID") is not null)
            .GroupBy(i => i.Long("ResourceID")!.Value).ToDictionary(g => g.Key, g => g.First());
        var system = By("SMS_G_System_COMPUTER_SYSTEM");
        var bios = By("SMS_G_System_PC_BIOS");
        var enclosure = By("SMS_G_System_SYSTEM_ENCLOSURE");
        var firmware = By("SMS_G_System_FIRMWARE");
        var tpm = By("SMS_G_System_TPM");
        var rows = new List<HardwareRow>();
        var now = DateTime.Now;
        foreach (var d in c.Query(Ns, "SMS_R_System", ct, "Client = 1 AND Obsolete = 0"))
        {
            var id = d.Long("ResourceID") ?? 0;
            system.TryGetValue(id, out var s);
            bios.TryGetValue(id, out var b);
            enclosure.TryGetValue(id, out var e);
            firmware.TryGetValue(id, out var f);
            tpm.TryGetValue(id, out var t);
            rows.Add(HardwareDashboard.Build(new(d.Str("Name") ?? "?", d.Str("OperatingSystemNameandVersion"), s?.Str("Manufacturer"), s?.Str("Model"),
                e?.Ints("ChassisTypes") ?? [], b?.Str("SMBIOSBIOSVersion"), b?.Date("ReleaseDate"),
                f?.NBool("UEFI"), f?.NBool("SecureBoot"), t?.Str("SpecVersion")), now));
        }
        return rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    // ---- users ----

    public Task<List<UserDeviceRow>> UserDevicesAsync(string user, CancellationToken ct) => With(c =>
    {
        var names = c.Query(Ns, "SMS_UserMachineRelationship", ct, $"UniqueUserName = {ObjectNames.WqlWithBackslashes(ObjectNames.User(user))} AND IsActive = 1");
        return names.Select(i => new UserDeviceRow(i.Str("ResourceName") ?? i.Str("MachineName") ?? i.Str("ResourceID") ?? "?", UserAccount.Relationship(i.Int("Types")),
                i.Get("IsActive") is true or 1 ? "Yes" : "No", i.Date("CreationTime"), i.Str("ResourceID")))
            .OrderBy(d => d.Device, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    private CimInstance UserResource(CimClient c, string user, CancellationToken ct) =>
        c.Query(Ns, "SMS_R_User", ct, $"UniqueUserName = {ObjectNames.WqlWithBackslashes(ObjectNames.User(user))}").FirstOrDefault()
        ?? throw new InvalidOperationException($"{user} is not a ConfigMgr user resource (user discovery has not found the account).");

    /// <summary>User collections with a Yes/No for whether the user is a member.</summary>
    public Task<List<UserCollectionRow>> UserCollectionsAsync(string user, CancellationToken ct) => With(c =>
    {
        var id = UserResource(c, user, ct).Long("ResourceID") ?? 0;
        var member = c.Query(Ns, "SMS_FullCollectionMembership", ct, $"ResourceID = {id.ToString(System.Globalization.CultureInfo.InvariantCulture)}")
            .Select(i => i.Str("CollectionID") ?? string.Empty).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return c.Query(Ns, "SMS_Collection", ct, "CollectionType = 1")
            .Select(i => new UserCollectionRow(i.Str("Name") ?? "?", member.Contains(i.Str("CollectionID") ?? string.Empty) ? "Yes" : "No", i.Int("MemberCount") ?? 0, i.Str("CollectionID") ?? string.Empty))
            .OrderByDescending(r => r.Member).ThenBy(r => r.Collection, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    /// <summary>Adds the user to a collection with a direct membership rule. Query-based collections cannot take direct rules.</summary>
    public Task AddUserToCollectionAsync(string user, UserCollectionRow row, CancellationToken ct) => With(c =>
    {
        var id = Validation.CollectionId(row.CollectionId);
        var resource = UserResource(c, user, ct);
        var collection = c.Query(Ns, "SMS_Collection", ct, $"CollectionID = '{id}'").FirstOrDefault()
            ?? throw new InvalidOperationException($"Collection {id} no longer exists. Refresh the list.");
        var rule = new CimInstance("SMS_CollectionRuleDirect");
        rule.CimInstanceProperties.Add(CimProperty.Create("ResourceClassName", "SMS_R_User", CimType.String, CimFlags.None));
        rule.CimInstanceProperties.Add(CimProperty.Create("ResourceID", (uint)(resource.Long("ResourceID") ?? 0), CimType.UInt32, CimFlags.None));
        rule.CimInstanceProperties.Add(CimProperty.Create("RuleName", ObjectNames.User(user), CimType.String, CimFlags.None));
        if (row.Member == "Yes") throw new InvalidOperationException($"{user} is already a member of {row.Collection}.");
        c.InvokeOn(Ns, collection, "AddMembershipRule", [CimMethodParameter.Create("collectionRule", rule, CimType.Instance, CimFlags.In)]);
    }, ct);

    // ---- applications ----

    public Task<List<AppDeploymentRow>> ApplicationDeploymentsAsync(string app, CancellationToken ct) => With(c => c.Query(Ns, "SMS_DeploymentSummary", ct,
            $"FeatureType = 1 AND SoftwareName = {DeviceText.WqlLiteral(ObjectNames.Application(app))}")
        .Select(i => AppDeployments.Build(i.Str("CollectionName") ?? "?", i.Int("DeploymentIntent"), i.Int("NumberTargeted") ?? 0, i.Int("NumberSuccess") ?? 0,
            i.Int("NumberInProgress") ?? 0, i.Int("NumberErrors") ?? 0, (i.Int("NumberUnknown") ?? 0) + (i.Int("NumberOther") ?? 0), i.Date("EnforcementDeadline")))
        .OrderBy(d => d.Purpose).ThenBy(d => d.Collection, StringComparer.OrdinalIgnoreCase).ToList(), ct);

    // ---- one distribution point ----

    /// <summary>All content on one distribution point, failed first.</summary>
    public Task<List<ContentRow>> DistributionPointContentAsync(string dp, CancellationToken ct) => With(c =>
    {
        var names = c.TryQuery(Ns, "SMS_PackageBaseclass", ct).Where(p => p.Str("PackageID") is not null)
            .GroupBy(p => p.Str("PackageID")!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Str("Name") ?? g.Key, StringComparer.OrdinalIgnoreCase);
        return Summaries(c, ct).Where(s => DpContent.IsServer(s.Nal, dp))
            .Select(s => new ContentRow(ContentDashboard.ServerName(s.Nal), s.PackageId, names.GetValueOrDefault(s.PackageId) ?? s.PackageId,
                ContentDashboard.StateText(s.State), s.Detail ?? string.Empty, s.Updated, s.Nal, s.State))
            .OrderBy(r => ContentDashboard.IsFailed(r.StateCode) ? 0 : r.StateCode == 0 ? 2 : 1).ThenBy(r => r.Package, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);
}
