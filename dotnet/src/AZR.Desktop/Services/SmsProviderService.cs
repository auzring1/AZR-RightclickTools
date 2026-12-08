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

    /// <summary>Where one application's content is on the distribution points (the application's package in the distribution summary).</summary>
    public Task<List<ContentRow>> ApplicationContentAsync(string app, CancellationToken ct) => With(c =>
    {
        var name = ObjectNames.Application(app);
        var packageId = c.Query(Ns, "SMS_Application", ct, $"LocalizedDisplayName = {DeviceText.WqlLiteral(name)} AND IsLatest = TRUE").FirstOrDefault()?.Str("PackageID")
            ?? throw new InvalidOperationException($"The application {name} was not found, or it has no content.");
        return Summaries(c, ct).Where(s => string.Equals(s.PackageId, packageId, StringComparison.OrdinalIgnoreCase))
            .Select(s => new ContentRow(ContentDashboard.ServerName(s.Nal), s.PackageId, name, ContentDashboard.StateText(s.State), s.Detail ?? string.Empty, s.Updated, s.Nal, s.State))
            .OrderBy(r => ContentDashboard.IsFailed(r.StateCode) ? 0 : 1).ThenBy(r => r.DistributionPoint, StringComparer.OrdinalIgnoreCase).ToList();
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

    // ---- collections and device records (right-click actions) ----

    private static string Num(long v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Name and kind of one collection. CollectionType 2 is a device collection.</summary>
    public Task<(string Name, int Type, int Members)> CollectionAsync(string collectionId, CancellationToken ct) => With(c =>
    {
        var id = Validation.CollectionId(collectionId);
        var i = c.Query(Ns, "SMS_Collection", ct, $"CollectionID = '{id}'").FirstOrDefault() ?? throw new InvalidOperationException($"Collection {id} was not found on site {site.SiteCode}.");
        return (i.Str("Name") ?? id, i.Int("CollectionType") ?? 0, i.Int("MemberCount") ?? 0);
    }, ct);

    /// <summary>The member devices of a collection (a collection of users has none with a name).</summary>
    public Task<List<CollectionMemberRow>> MembersAsync(string collectionId, CancellationToken ct) => With(c =>
        c.Query(Ns, "SMS_FullCollectionMembership", ct, $"CollectionID = '{Validation.CollectionId(collectionId)}'")
            .Where(i => i.Str("Name") is not null)
            .Select(i => new CollectionMemberRow(i.Long("ResourceID") ?? 0, i.Str("Name")!, i.Bool("IsClient") || i.Int("IsClient") == 1, i.Bool("IsActive") || i.Int("IsActive") == 1))
            .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList(), ct);

    public Task<CollectionSummaryRow> CollectionSummaryAsync(string collectionId, CancellationToken ct) => With(c =>
    {
        var id = Validation.CollectionId(collectionId);
        var coll = c.Query(Ns, "SMS_Collection", ct, $"CollectionID = '{id}'").FirstOrDefault() ?? throw new InvalidOperationException($"Collection {id} was not found on site {site.SiteCode}.");
        var members = c.Query(Ns, "SMS_FullCollectionMembership", ct, $"CollectionID = '{id}'");
        var clients = members.Count(i => i.Bool("IsClient") || i.Int("IsClient") == 1);
        var active = members.Count(i => i.Bool("IsActive") || i.Int("IsActive") == 1);
        return new CollectionSummaryRow(id, coll.Str("Name") ?? id, members.Count, clients, members.Count - clients, active, Math.Max(0, clients - active), coll.Str("LimitToCollectionID"), coll.Date("LastMemberChangeTime"));
    }, ct);

    private static CimInstance Device(CimClient c, string name, string ns, CancellationToken ct)
    {
        var found = c.Query(ns, "SMS_R_System", ct, $"Name = '{Validation.ComputerName(name)}'");
        return found.Count switch
        {
            0 => throw new InvalidOperationException($"{name} was not found in ConfigMgr."),
            1 => found[0],
            _ => throw new InvalidOperationException($"The name {name} matches {found.Count} records in ConfigMgr, so it is not used here. Remove the duplicates in the console first."),
        };
    }

    private static string CollectionKind(int type) => type switch { 1 => "User", 2 => "Device", _ => "Other" };

    /// <summary>The collections one device is a member of.</summary>
    public Task<List<DeviceCollectionRow>> CollectionsOfDeviceAsync(string computer, CancellationToken ct) => With(c =>
    {
        var rid = Device(c, computer, Ns, ct).Long("ResourceID") ?? 0;
        var ids = c.Query(Ns, "SMS_FullCollectionMembership", ct, $"ResourceID = {Num(rid)}").Select(i => i.Str("CollectionID") ?? string.Empty).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return c.Query(Ns, "SMS_Collection", ct).Where(i => ids.Contains(i.Str("CollectionID") ?? string.Empty))
            .Select(i => new DeviceCollectionRow(i.Str("Name") ?? "?", i.Str("CollectionID") ?? string.Empty, CollectionKind(i.Int("CollectionType") ?? 0), i.Int("MemberCount") ?? 0))
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    /// <summary>All device collections, for the "add to collection" choice.</summary>
    public Task<List<DeviceCollectionRow>> DeviceCollectionsAsync(CancellationToken ct) => With(c =>
        c.Query(Ns, "SMS_Collection", ct, "CollectionType = 2")
            .Select(i => new DeviceCollectionRow(i.Str("Name") ?? "?", i.Str("CollectionID") ?? string.Empty, "Device", i.Int("MemberCount") ?? 0))
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(), ct);

    /// <summary>Recent status messages of one device, newest first.</summary>
    public Task<List<StatusMessageRow>> StatusMessagesAsync(string computer, int hours, int max, CancellationToken ct) => With(c =>
        c.Query(Ns, "SMS_StatMsgWithInsStrings", ct, $"MachineName = '{Validation.ComputerName(computer)}' AND Time >= '{SmsText.WmiUtc(DateTime.UtcNow.AddHours(-hours))}'")
            .Select(i => new StatusMessageRow(i.Date("Time"), SmsText.Severity(i.Long("Severity") ?? 0), i.Str("Component") ?? string.Empty, i.Str("MessageID") ?? string.Empty, i.Str("ModuleName") ?? string.Empty,
                string.Join(" | ", new[] { i.Str("InsString1"), i.Str("InsString2"), i.Str("InsString3") }.Where(x => !string.IsNullOrEmpty(x)))))
            .OrderByDescending(r => r.Time).Take(max).ToList(), ct);

    /// <summary>Adds or removes the device's direct membership rule. Query rules are not touched. The collection must be a device collection.</summary>
    public Task SetDirectRuleAsync(string collectionId, string computer, bool add, CancellationToken ct) => With(c =>
    {
        var id = Validation.CollectionId(collectionId);
        var collection = c.Query(Ns, "SMS_Collection", ct, $"CollectionID = '{id}'").FirstOrDefault() ?? throw new InvalidOperationException($"Collection {id} was not found.");
        if (collection.Int("CollectionType") != 2) throw new InvalidOperationException($"Collection {id} is not a device collection.");
        var device = Device(c, computer, Ns, ct);
        var rule = new CimInstance("SMS_CollectionRuleDirect");
        rule.CimInstanceProperties.Add(CimProperty.Create("ResourceClassName", "SMS_R_System", CimType.String, CimFlags.None));
        rule.CimInstanceProperties.Add(CimProperty.Create("ResourceID", (uint)(device.Long("ResourceID") ?? 0), CimType.UInt32, CimFlags.None));
        rule.CimInstanceProperties.Add(CimProperty.Create("RuleName", computer, CimType.String, CimFlags.None));
        c.InvokeOn(Ns, collection, add ? "AddMembershipRule" : "DeleteMembershipRule", [CimMethodParameter.Create("collectionRule", rule, CimType.Instance, CimFlags.In)]);
    }, ct);

    /// <summary>The MAC addresses ConfigMgr stored for the device (may be empty or hold placeholders; see WakeOnLan.Usable).</summary>
    public Task<IReadOnlyList<string>> MacAddressesAsync(string computer, CancellationToken ct) => With<IReadOnlyList<string>>(c => Device(c, computer, Ns, ct).Strs("MACAddresses"), ct);

    // ---- what the dashboards could not find ----

    /// <summary>For each inventory class: how many devices reported it, a sample value with its type, or the error the site gave.</summary>
    public Task<List<InventoryCheckRow>> InventoryCheckAsync(IReadOnlyList<InventoryCheckSpec> specs, CancellationToken ct) => With(c =>
    {
        var rows = new List<InventoryCheckRow>();
        foreach (var spec in specs)
        {
            try
            {
                var found = c.Query(Ns, spec.Class, ct);
                var devices = found.Select(i => i.Long("ResourceID")).Where(id => id is not null).Distinct().Count();
                var sample = found.Count == 0 ? string.Empty : string.Join("; ", spec.Properties.Select(p => $"{p} = {Describe(found[0].Get(p))}"));
                rows.Add(new(spec.Class, spec.UsedFor, devices.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    devices > 0 ? "Collected" : "Defined, but no device has reported it", sample, devices > 0 ? string.Empty : spec.HowToFix));
            }
            catch (CimException ex)
            {
                rows.Add(new(spec.Class, spec.UsedFor, "0", "Not available on this site: " + ex.Message.Trim(), string.Empty, spec.HowToFix));
            }
        }
        return rows;
    }, ct);

    private static string Describe(object? value) => value switch
    {
        null => "(empty)",
        Array a => $"[{string.Join(", ", a.Cast<object?>())}] ({value.GetType().Name})",
        _ => $"{value} ({value.GetType().Name})",
    };
}
