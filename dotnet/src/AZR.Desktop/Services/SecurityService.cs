using Azr.Core;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>Remote Windows Security: Defender, firewall, Device Guard, boot and TPM, BitLocker. Read only, plus Defender scans.</summary>
public sealed class SecurityService(string computer) : DeviceService(computer)
{
    protected override bool PreferDcom => true;

    private const string Defender = @"root\Microsoft\Windows\Defender";
    private const string StdCimv2 = @"root\StandardCimv2";
    private const string Bde = @"root\cimv2\Security\MicrosoftVolumeEncryption";
    private const string Tpm = @"root\cimv2\Security\MicrosoftTpm";

    public Task<List<InfoRow>> OverviewAsync(CancellationToken ct) => With(c =>
    {
        var rows = new List<InfoRow>();
        var d = c.TryQuery(Defender, "MSFT_MpComputerStatus", ct).FirstOrDefault();
        if (d is null) rows.Add(new("Defender", "Status", "Microsoft Defender is not installed or not reporting"));
        else
        {
            rows.Add(new("Defender", "Antivirus", OnOff(d.NBool("AntivirusEnabled"))));
            rows.Add(new("Defender", "Real-time protection", OnOff(d.NBool("RealTimeProtectionEnabled"))));
            rows.Add(new("Defender", "Tamper protection", OnOff(d.NBool("IsTamperProtected"))));
            rows.Add(new("Defender", "Mode", d.Str("AMRunningMode")));
            rows.Add(new("Defender", "Signatures", $"{d.Str("AntivirusSignatureVersion")} ({d.Date("AntivirusSignatureLastUpdated")?.ToString("g")})"));
            rows.Add(new("Defender", "Last quick scan", Age(d.Long("QuickScanAge"))));
            rows.Add(new("Defender", "Last full scan", Age(d.Long("FullScanAge"))));
        }
        foreach (var p in c.TryQuery(StdCimv2, "MSFT_NetFirewallProfile", ct))
            rows.Add(new("Firewall", p.Str("Name") ?? "?", DeviceText.FirewallEnabled(p.Int("Enabled"))));
        rows.AddRange(Boot(c, ct));
        var g = c.TryQuery(@"root\Microsoft\Windows\DeviceGuard", "Win32_DeviceGuard", ct).FirstOrDefault();
        if (g is not null)
        {
            rows.Add(new("Device Guard", "Virtualization-based security", DeviceText.Vbs(g.Int("VirtualizationBasedSecurityStatus"))));
            rows.Add(new("Device Guard", "Running services", DeviceText.Join(g.Ints("SecurityServicesRunning").Where(v => v > 0).Select(DeviceText.DeviceGuardService))));
        }
        foreach (var v in Volumes(c, ct))
            rows.Add(new("BitLocker", v.Volume, $"{v.Protection}, {v.Conversion.ToLowerInvariant()}, {v.Method}"));
        return rows;
    }, ct);

    private static string OnOff(bool? v) => v switch { true => "On", false => "Off", null => "Unknown" };

    private static string Age(long? days) => days switch { null or > 10000 => "Never", 0 => "Today", 1 => "Yesterday", _ => $"{days} days ago" };

    private static IEnumerable<InfoRow> Boot(CimClient c, CancellationToken ct)
    {
        yield return new("Boot", "Firmware", DeviceText.Firmware(c.RegDword(@"SYSTEM\CurrentControlSet\Control", "PEFirmwareType")));
        yield return new("Boot", "Secure Boot", DeviceText.SecureBoot(c.RegDword(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled")));
        var t = c.TryQuery(Tpm, "Win32_Tpm", ct).FirstOrDefault();
        yield return new("Boot", "TPM", t is null ? "Not present (or no access)"
            : $"Present, {(t.Bool("IsEnabled_InitialValue") ? "enabled" : "disabled")}, {(t.Bool("IsActivated_InitialValue") ? "activated" : "not activated")}, version {t.Str("SpecVersion")?.Split(',')[0]}");
        if (t is not null) yield return new("Boot", "TPM manufacturer version", t.Str("ManufacturerVersion"));
    }

    public Task<List<InfoRow>> BootAsync(CancellationToken ct) => With(c => Boot(c, ct).ToList(), ct);

    public Task<List<InfoRow>> DefenderAsync(CancellationToken ct) => With<List<InfoRow>>(c =>
    {
        var d = c.TryQuery(Defender, "MSFT_MpComputerStatus", ct).FirstOrDefault() ?? throw new InvalidOperationException("Microsoft Defender is not installed or not reporting.");
        return
        [
            new("Service", "Antimalware service", OnOff(d.NBool("AMServiceEnabled"))),
            new("Service", "Mode", d.Str("AMRunningMode")),
            new("Service", "Product version", d.Str("AMProductVersion")),
            new("Service", "Engine version", d.Str("AMEngineVersion")),
            new("Protection", "Antivirus", OnOff(d.NBool("AntivirusEnabled"))),
            new("Protection", "Antispyware", OnOff(d.NBool("AntispywareEnabled"))),
            new("Protection", "Real-time protection", OnOff(d.NBool("RealTimeProtectionEnabled"))),
            new("Protection", "Behavior monitoring", OnOff(d.NBool("BehaviorMonitorEnabled"))),
            new("Protection", "Network inspection", OnOff(d.NBool("NISEnabled"))),
            new("Protection", "On-access scanning", OnOff(d.NBool("OnAccessProtectionEnabled"))),
            new("Protection", "Tamper protection", OnOff(d.NBool("IsTamperProtected"))),
            new("Signatures", "Antivirus version", d.Str("AntivirusSignatureVersion")),
            new("Signatures", "Last updated", d.Date("AntivirusSignatureLastUpdated")?.ToString("g")),
            new("Signatures", "Age", Age(d.Long("AntivirusSignatureAge"))),
            new("Scans", "Last quick scan", Age(d.Long("QuickScanAge"))),
            new("Scans", "Last full scan", Age(d.Long("FullScanAge"))),
        ];
    }, ct);

    public Task<List<ExclusionRow>> ExclusionsAsync(CancellationToken ct) => With(c =>
    {
        var p = c.TryQuery(Defender, "MSFT_MpPreference", ct).FirstOrDefault();
        if (p is null) return [];
        return new[] { ("Path", "ExclusionPath"), ("Extension", "ExclusionExtension"), ("Process", "ExclusionProcess"), ("IP address", "ExclusionIpAddress") }
            .SelectMany(x => p.Strs(x.Item2).Where(v => !string.IsNullOrEmpty(v)).Select(v => new ExclusionRow(x.Item1, v)))
            .ToList();
    }, ct);

    public Task<List<FirewallProfileRow>> FirewallAsync(CancellationToken ct) => With(c => c.Query(StdCimv2, "MSFT_NetFirewallProfile", ct)
        .Select(p => new FirewallProfileRow(p.Str("Name") ?? "?", DeviceText.FirewallEnabled(p.Int("Enabled")),
            DeviceText.FirewallAction(p.Int("DefaultInboundAction")), DeviceText.FirewallAction(p.Int("DefaultOutboundAction"))))
        .ToList(), ct);

    public Task<List<FirewallRuleRow>> FirewallRulesAsync(CancellationToken ct) => With(c => c.Query(StdCimv2, "MSFT_NetFirewallRule", ct)
        .Take(5000)
        .Select(r => new FirewallRuleRow(r.Str("DisplayName") ?? r.Str("InstanceID") ?? "?", DeviceText.FirewallEnabled(r.Int("Enabled")),
            DeviceText.FirewallDirection(r.Int("Direction")), DeviceText.FirewallAction(r.Int("Action")), r.Str("DisplayGroup")))
        .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(), ct);

    public Task<List<InfoRow>> DeviceGuardAsync(CancellationToken ct) => With<List<InfoRow>>(c =>
    {
        var g = c.TryQuery(@"root\Microsoft\Windows\DeviceGuard", "Win32_DeviceGuard", ct).FirstOrDefault()
            ?? throw new InvalidOperationException("Device Guard information is not available on this device.");
        static string Services(IEnumerable<int> v) => DeviceText.Join(v.Where(x => x > 0).Select(DeviceText.DeviceGuardService)) is { Length: > 0 } s ? s : "None";
        return
        [
            new("Virtualization-based security", "Status", DeviceText.Vbs(g.Int("VirtualizationBasedSecurityStatus"))),
            new("Security services", "Configured", Services(g.Ints("SecurityServicesConfigured"))),
            new("Security services", "Running", Services(g.Ints("SecurityServicesRunning"))),
            new("Code integrity", "Policy enforcement", g.Int("CodeIntegrityPolicyEnforcementStatus") switch { 0 => "Off", 1 => "Audit", 2 => "Enforced", var v => $"{v}" }),
        ];
    }, ct);

    public Task<List<BitLockerVolumeRow>> BitLockerAsync(CancellationToken ct) => With(c => Volumes(c, ct), ct);

    private static List<BitLockerVolumeRow> Volumes(CimClient c, CancellationToken ct)
    {
        var rows = new List<BitLockerVolumeRow>();
        foreach (var v in c.TryQuery(Bde, "Win32_EncryptableVolume", ct))
        {
            int? Out(CimMethodResult r, string n) => r.OutParameters[n]?.Value is { } o ? Convert.ToInt32(o, System.Globalization.CultureInfo.InvariantCulture) : null;
            var method = Out(c.InvokeOn(Bde, v, "GetEncryptionMethod", check: false), "EncryptionMethod");
            var conv = c.InvokeOn(Bde, v, "GetConversionStatus", check: false);
            var prot = Out(c.InvokeOn(Bde, v, "GetProtectionStatus", check: false), "ProtectionStatus");
            var ids = c.InvokeOn(Bde, v, "GetKeyProtectors", [CimMethodParameter.Create("KeyProtectorType", 0u, CimType.UInt32, CimFlags.In)], check: false)
                .OutParameters["VolumeKeyProtectorID"]?.Value as string[] ?? [];
            var types = ids.Select(id => DeviceText.ProtectorType(Out(c.InvokeOn(Bde, v, "GetKeyProtectorType",
                [CimMethodParameter.Create("VolumeKeyProtectorID", id, CimType.String, CimFlags.In)], check: false), "KeyProtectorType"))).ToList();
            rows.Add(new BitLockerVolumeRow(v.Str("DriveLetter") ?? v.Str("DeviceID") ?? "?", DeviceText.Protection(prot), DeviceText.Conversion(Out(conv, "ConversionStatus")),
                Out(conv, "EncryptionPercentage"), DeviceText.BitLockerMethod(method), DeviceText.Join(types), types.Contains("Recovery password")));
        }
        return rows.OrderBy(r => r.Volume).ToList();
    }

    /// <summary>Starts MpCmdRun.exe on the device; it runs on after this call returns.</summary>
    public Task DefenderTaskAsync(DefenderTask task, CancellationToken ct) => With(c =>
    {
        var pf = c.RegString(@"SOFTWARE\Microsoft\Windows\CurrentVersion", "ProgramFilesDir") ?? @"C:\Program Files";
        c.StartProcess(DeviceText.DefenderCommand(pf, task));
    }, ct);
}
