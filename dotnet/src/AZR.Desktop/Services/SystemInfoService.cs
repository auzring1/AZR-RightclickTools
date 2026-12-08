using Azr.Core;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>Opens a CIM session to the device for one unit of work and closes it again.</summary>
public abstract class DeviceService(string computer)
{
    protected const string Cimv2 = @"root\cimv2";

    public string Computer { get; } = computer;

    /// <summary>Services whose namespaces only answer over an encrypted DCOM session set this, so DCOM is tried first.</summary>
    protected virtual bool PreferDcom => false;

    /// <summary>
    /// Runs the work on a fresh session. When the device refuses the caller over one protocol, the work is tried once more over
    /// the other, because some WMI namespaces accept one and not the other. If both refuse, the error says so.
    /// </summary>
    protected async Task<T> With<T>(Func<CimClient, T> work, CancellationToken ct)
    {
        using var client = await CimClient.ConnectAsync(Computer, ct, PreferDcom);
        try { return await Task.Run(() => work(client), ct); }
        catch (CimException ex) when (CimClient.IsProtocolRefusal(ex))
        {
            CimClient other;
            try { other = await CimClient.ConnectOtherAsync(Computer, client, ct); }
            catch (InvalidOperationException) { throw Denied(client, null, ex); }
            using (other)
            {
                try { return await Task.Run(() => work(other), ct); }
                catch (CimException ex2) when (CimClient.IsProtocolRefusal(ex2)) { throw Denied(client, other, ex2); }
            }
        }
    }

    private InvalidOperationException Denied(CimClient first, CimClient? second, CimException ex) => new(
        $"The device refused the call on {Computer} over {first.ProtocolName}{(second is null ? string.Empty : $" and {second.ProtocolName}")}: {ex.Message} " +
        "The account needs local administrator rights and remote WMI access on the device (DCOM and WinRM both refused), and this part of WMI can also be restricted by the device's own WMI namespace security.");

    protected Task With(Action<CimClient> work, CancellationToken ct) => With(c => { work(c); return true; }, ct);
}

/// <summary>System Information: overview, software, services, processes, updates, profiles, sessions, admins, disks, network.</summary>
public sealed class SystemInfoService(string computer) : DeviceService(computer)
{
    public Task<List<InfoRow>> OverviewAsync(CancellationToken ct) => With(c =>
    {
        var rows = new List<InfoRow>();
        var cs = c.Query(Cimv2, "Win32_ComputerSystem", ct).FirstOrDefault();
        var os = c.Query(Cimv2, "Win32_OperatingSystem", ct).FirstOrDefault();
        var bios = c.Query(Cimv2, "Win32_BIOS", ct).FirstOrDefault();
        var cpu = c.Query(Cimv2, "Win32_Processor", ct).FirstOrDefault();
        rows.Add(new("Device", "Name", cs?.Str("Name") ?? Computer));
        rows.Add(new("Device", "Domain", cs?.Str("Domain")));
        rows.Add(new("Device", "Manufacturer", cs?.Str("Manufacturer")));
        rows.Add(new("Device", "Model", cs?.Str("Model")));
        rows.Add(new("Device", "Serial number", bios?.Str("SerialNumber")));
        rows.Add(new("Device", "BIOS", DeviceText.Join([bios?.Str("SMBIOSBIOSVersion"), bios?.Date("ReleaseDate")?.ToShortDateString()])));
        rows.Add(new("Device", "Signed-in user", cs?.Str("UserName") ?? "Nobody at the console"));
        if (os is not null)
        {
            rows.Add(new("Windows", "Edition", os.Str("Caption")));
            rows.Add(new("Windows", "Version", DeviceText.Join([os.Str("Version"), c.RegString(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion")])));
            rows.Add(new("Windows", "Installed", os.Date("InstallDate")?.ToString("g")));
            var boot = os.Date("LastBootUpTime");
            rows.Add(new("Windows", "Last boot", boot?.ToString("g")));
            if (boot is { } b && os.Date("LocalDateTime") is { } now) rows.Add(new("Windows", "Uptime", DeviceText.Uptime(now - b)));
            rows.Add(new("Hardware", "Memory", $"{DeviceText.Gb(os.ULong("TotalVisibleMemorySize") * 1024):0.#} GB ({DeviceText.Gb(os.ULong("FreePhysicalMemory") * 1024):0.#} GB free)"));
        }
        rows.Add(new("Hardware", "Processor", cpu?.Str("Name")?.Trim()));
        rows.Add(new("Hardware", "Cores / logical", $"{cpu?.Int("NumberOfCores")} / {cpu?.Int("NumberOfLogicalProcessors")}"));
        foreach (var n in c.Query(Cimv2, "Win32_NetworkAdapterConfiguration", ct, "IPEnabled = TRUE"))
        {
            rows.Add(new("Network", n.Str("Description") ?? "Adapter", DeviceText.Join([DeviceText.Join(n.Strs("IPAddress")), n.Str("MACAddress")])));
        }
        return rows;
    }, ct);

    public Task<List<DiskRow>> DisksAsync(CancellationToken ct) => With(c => c.Query(Cimv2, "Win32_LogicalDisk", ct, "DriveType = 3")
        .Select(d => new DiskRow(d.Str("DeviceID") ?? "?", d.Str("VolumeName"), d.Str("FileSystem"), DeviceText.Gb(d.ULong("Size")), DeviceText.Gb(d.ULong("FreeSpace"))))
        .OrderBy(d => d.Drive).ToList(), ct);

    public Task<List<SoftwareRow>> SoftwareAsync(CancellationToken ct) => With(c =>
    {
        var rows = new List<SoftwareRow>();
        foreach (var (root, arch) in new[] { (@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "native"), (@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "x86") })
        {
            foreach (var key in c.RegSubKeys(root))
            {
                ct.ThrowIfCancellationRequested();
                var path = $@"{root}\{key}";
                var name = c.RegString(path, "DisplayName");
                if (string.IsNullOrWhiteSpace(name) || c.RegDword(path, "SystemComponent") == 1) continue;
                rows.Add(new SoftwareRow(name, c.RegString(path, "DisplayVersion"), c.RegString(path, "Publisher"), arch, DeviceText.IsProductCode(key) ? key : null));
            }
        }
        return rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    public Task<List<ServiceRow>> ServicesAsync(CancellationToken ct) => With(c => c.Query(Cimv2, "Win32_Service", ct)
        .Select(s => new ServiceRow(s.Str("Name") ?? "?", s.Str("DisplayName"), s.Str("State"), s.Str("StartMode"), s.Str("StartName")))
        .OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(), ct);

    public Task<List<ProcessRow>> ProcessesAsync(CancellationToken ct) => With(c => c.Query(Cimv2, "Win32_Process", ct)
        .Select(p => new ProcessRow(p.Str("Name") ?? "?", p.Int("ProcessId") ?? 0, DeviceText.Mb(p.ULong("WorkingSetSize")), null, p.Str("CommandLine")))
        .OrderByDescending(p => p.WorkingSetMB).ToList(), ct);

    public Task<List<HotfixRow>> UpdatesAsync(CancellationToken ct) => With(c => c.Query(Cimv2, "Win32_QuickFixEngineering", ct)
        .Select(q => new HotfixRow(q.Str("HotFixID") ?? "?", q.Str("Description"),
            DateTime.TryParse(q.Str("InstalledOn"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null, q.Str("InstalledBy")))
        .OrderByDescending(q => q.InstalledOn).ToList(), ct);

    public Task<List<ProfileRow>> ProfilesAsync(CancellationToken ct) => With(c => c.Query(Cimv2, "Win32_UserProfile", ct, "Special = FALSE")
        .Select(p => new ProfileRow(p.Str("LocalPath") ?? "?", p.Bool("Loaded"), p.Date("LastUseTime"), p.Str("SID") ?? string.Empty))
        .OrderByDescending(p => p.LastUsed).ToList(), ct);

    public Task<List<SessionRow>> SessionsAsync(CancellationToken ct) => With(c =>
    {
        // Win32_LoggedOnUser links accounts to logon sessions; read it once instead of one association call per session.
        var users = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var link in c.TryQuery(Cimv2, "Win32_LoggedOnUser", ct))
        {
            if (link.Get("Antecedent") is CimInstance acct && link.Get("Dependent") is CimInstance sess && sess.Str("LogonId") is { } id)
                users[id] = $@"{acct.Str("Domain")}\{acct.Str("Name")}";
        }
        return c.Query(Cimv2, "Win32_LogonSession", ct, "LogonType = 2 OR LogonType = 10 OR LogonType = 11")
            .Select(s => new SessionRow(users.GetValueOrDefault(s.Str("LogonId") ?? string.Empty, "?"), DeviceText.LogonType(s.Int("LogonType")), s.Date("StartTime")))
            .Where(s => s.User != "?")
            .OrderByDescending(s => s.Started).ToList();
    }, ct);

    public Task<List<LocalAdminRow>> LocalAdminsAsync(CancellationToken ct) => With(c =>
    {
        // Well-known SID, so this works on every OS language.
        var grp = c.Query(Cimv2, "Win32_Group", ct, "LocalAccount = TRUE AND SID = 'S-1-5-32-544'").FirstOrDefault()
            ?? throw new InvalidOperationException("The local Administrators group was not found.");
        return c.Associated(Cimv2, grp, "Win32_GroupUser", "GroupComponent", "PartComponent")
            .Select(m => new LocalAdminRow($@"{m.Str("Domain")}\{m.Str("Name")}", m.CimSystemProperties.ClassName.Replace("Win32_", string.Empty, StringComparison.Ordinal), m.Str("SID")))
            .OrderBy(m => m.Member, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    public Task<List<NetworkRow>> NetworkAsync(CancellationToken ct) => With(c => c.Query(Cimv2, "Win32_NetworkAdapterConfiguration", ct, "IPEnabled = TRUE")
        .Select(n => new NetworkRow(n.Str("Description") ?? "?", DeviceText.Join(n.Strs("IPAddress")), DeviceText.Join(n.Strs("DefaultIPGateway")),
            DeviceText.Join(n.Strs("DNSServerSearchOrder")), n.Str("MACAddress"), n.Bool("DHCPEnabled")))
        .ToList(), ct);

    // ---- actions ----

    public Task ServiceAsync(ServiceRow row, string method, CancellationToken ct) => With(c =>
    {
        var name = DeviceText.ServiceName(row.Name);
        var svc = c.Query(Cimv2, "Win32_Service", ct, $"Name = {DeviceText.WqlLiteral(name)}").FirstOrDefault() ?? throw new InvalidOperationException($"Service {name} was not found.");
        c.InvokeOn(Cimv2, svc, method);
    }, ct);

    public Task RestartServiceAsync(ServiceRow row, CancellationToken ct) => With(c =>
    {
        var name = DeviceText.ServiceName(row.Name);
        CimInstance Get() => c.Query(Cimv2, "Win32_Service", ct, $"Name = {DeviceText.WqlLiteral(name)}").FirstOrDefault() ?? throw new InvalidOperationException($"Service {name} was not found.");
        var svc = Get();
        if (svc.Str("State") == "Running")
        {
            c.InvokeOn(Cimv2, svc, "StopService");
            for (var i = 0; i < 30 && Get().Str("State") != "Stopped"; i++) Thread.Sleep(1000);
        }
        c.InvokeOn(Cimv2, Get(), "StartService");
    }, ct);

    public Task EndProcessAsync(ProcessRow row, CancellationToken ct) => With(c =>
    {
        if (row.ProcessId <= 4) throw new InvalidOperationException("System processes cannot be ended.");
        var p = c.Query(Cimv2, "Win32_Process", ct, $"ProcessId = {row.ProcessId}").FirstOrDefault() ?? throw new InvalidOperationException($"Process {row.ProcessId} is no longer running.");
        c.InvokeOn(Cimv2, p, "Terminate", [CimMethodParameter.Create("Reason", 0u, CimType.UInt32, CimFlags.In)]);
    }, ct);

    public Task DeleteProfileAsync(ProfileRow row, CancellationToken ct) => With(c =>
    {
        var sid = DeviceText.Sid(row.Sid);
        var p = c.Query(Cimv2, "Win32_UserProfile", ct, $"SID = {DeviceText.WqlLiteral(sid)}").FirstOrDefault() ?? throw new InvalidOperationException("The profile no longer exists.");
        if (p.Bool("Loaded")) throw new InvalidOperationException("The profile is in use; the user must sign out first.");
        if (p.Bool("Special")) throw new InvalidOperationException("System profiles cannot be deleted.");
        c.Delete(Cimv2, p);
    }, ct);

    public Task UninstallMsiAsync(SoftwareRow row, CancellationToken ct) => With(c =>
    {
        if (row.ProductCode is null) throw new InvalidOperationException($"{row.Name} is not an MSI product; remove it with its own uninstaller.");
        var win = c.Query(Cimv2, "Win32_OperatingSystem", ct).FirstOrDefault()?.Str("WindowsDirectory") ?? @"C:\Windows";
        c.StartProcess(DeviceText.MsiUninstallCommand(win, row.ProductCode));
    }, ct);
}
