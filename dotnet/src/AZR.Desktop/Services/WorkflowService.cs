using System.Collections.Concurrent;
using System.Globalization;
using Azr.Core;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>The remote calls behind the workflow steps. Each call opens its own CIM session, like every other device service.</summary>
public sealed class WorkflowDeviceService(string computer) : DeviceService(computer)
{
    private const string Ccm = @"root\ccm";

    /// <summary>SMS_Client.TriggerSchedule is refused over WS-Man (0x8004101E) but works over DCOM, so DCOM goes first; WS-Man is the fallback.</summary>
    protected override bool PreferDcom => true;

    public Task TriggerAsync(string scheduleId, CancellationToken ct) => With(c =>
        c.InvokeStatic(Ccm, "SMS_Client", "TriggerSchedule",
            [CimMethodParameter.Create("sScheduleID", ClientSchedules.Validate(scheduleId), CimType.String, CimFlags.In)]), ct);

    public Task<DateTime?> BootTimeAsync(CancellationToken ct) => With(c => c.Query(Cimv2, "Win32_OperatingSystem", ct).FirstOrDefault()?.Date("LastBootUpTime"), ct);

    public Task RestartAsync(CancellationToken ct) => With(c =>
    {
        var os = c.Query(Cimv2, "Win32_OperatingSystem", ct).FirstOrDefault() ?? throw new InvalidOperationException("The operating system could not be queried.");
        c.InvokeOn(Cimv2, os, "Reboot");
    }, ct);

    /// <summary>Starts, stops or restarts a service and waits up to 30 seconds for the new state.</summary>
    public Task ServiceAsync(string name, string action, CancellationToken ct) => With(c =>
    {
        var svcName = DeviceText.ServiceName(name);
        CimInstance Get() => c.Query(Cimv2, "Win32_Service", ct, $"Name = {DeviceText.WqlLiteral(svcName)}").FirstOrDefault() ?? throw new InvalidOperationException($"Service {svcName} was not found.");
        void WaitFor(string state)
        {
            for (var i = 0; i < 30 && Get().Str("State") != state; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(1000); }
            if (Get().Str("State") != state) throw new InvalidOperationException($"Service {svcName} did not reach the {state} state in 30 seconds.");
        }
        void Stop()
        {
            if (Get().Str("State") == "Stopped") return;
            c.InvokeOn(Cimv2, Get(), "StopService");
            WaitFor("Stopped");
        }
        void Start()
        {
            if (Get().Str("State") == "Running") return;
            c.InvokeOn(Cimv2, Get(), "StartService");
            WaitFor("Running");
        }
        switch (action)
        {
            case "start": Start(); break;
            case "stop": Stop(); break;
            case "restart": Stop(); Start(); break;
            default: throw new ArgumentException($"Unknown service action '{action}'.");
        }
    }, ct);

    public Task<uint> RunAsync(string commandLine, CancellationToken ct) => With(c => c.StartProcess(commandLine), ct);

    /// <summary>Starts a command whose line is built from the device's Windows directory (see <see cref="RemoteCommands"/>).</summary>
    public Task<uint> StartCommandAsync(Func<string, string> build, CancellationToken ct) => With(c =>
    {
        var win = c.Query(Cimv2, "Win32_OperatingSystem", ct).FirstOrDefault()?.Str("WindowsDirectory") ?? @"C:\Windows";
        return c.StartProcess(build(win));
    }, ct);

    /// <summary>SMS_Client.RepairClient, or ccmrepair.exe when the client does not offer the method.</summary>
    public Task RepairClientAsync(CancellationToken ct) => With(c =>
    {
        try { c.InvokeStatic(Ccm, "SMS_Client", "RepairClient", []); }
        catch (CimException ex) when (!CimClient.IsProtocolRefusal(ex))
        {
            var win = c.Query(Cimv2, "Win32_OperatingSystem", ct).FirstOrDefault()?.Str("WindowsDirectory") ?? @"C:\Windows";
            c.StartProcess(RemoteCommands.Command("RepairClient", win));
        }
    }, ct);

    public Task SetCacheSizeAsync(int megabytes, CancellationToken ct) => With(c =>
    {
        const string ns = @"root\ccm\SoftMgmtAgent";
        var cfg = c.TryQuery(ns, "CacheConfig", ct).FirstOrDefault() ?? throw new InvalidOperationException("CacheConfig was not found; is the ConfigMgr client installed?");
        c.SetProperty(ns, cfg, "Size", (uint)megabytes);
    }, ct);

    /// <summary>Free space in GB on a drive such as "C:".</summary>
    public Task<double> FreeGbAsync(string drive, CancellationToken ct) => With(c =>
    {
        var d = c.Query(Cimv2, "Win32_LogicalDisk", ct, $"DeviceID = {DeviceText.WqlLiteral(drive)}").FirstOrDefault() ?? throw new InvalidOperationException($"Drive {drive} was not found.");
        return DeviceText.Gb(d.ULong("FreeSpace"));
    }, ct);

    /// <summary>True when the device answers a CIM query; the boot time comes with it.</summary>
    public async Task<(bool Reachable, DateTime? Boot)> ProbeAsync(CancellationToken ct)
    {
        try { return (true, await BootTimeAsync(ct)); }
        catch (Exception ex) when (ex is InvalidOperationException or CimException or TimeoutException) { return (false, null); }
    }
}

/// <summary>Runs workflow steps on real devices. After a restart step it remembers the old boot time so the wait step can tell a rebooted device from one that has not gone down yet.</summary>
public sealed class CimWorkflowExecutor : IWorkflowExecutor
{
    private readonly ConcurrentDictionary<string, DateTime?> _bootBeforeRestart = new(StringComparer.OrdinalIgnoreCase);

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(10);

    public async Task<string?> ExecuteAsync(string device, WorkflowStep step, CancellationToken ct)
    {
        var svc = new WorkflowDeviceService(device);
        var value = WorkflowText.Normalize(step.Kind, step.Parameter);
        switch (step.Kind)
        {
            case StepKind.ClientAction:
                await svc.TriggerAsync(value, ct);
                return "Requested.";
            case StepKind.RestartDevice:
                _bootBeforeRestart[device] = await svc.BootTimeAsync(ct);
                await svc.RestartAsync(ct);
                return "Restart requested.";
            case StepKind.WaitForDevice:
                return await WaitForDeviceAsync(svc, device, int.Parse(value, CultureInfo.InvariantCulture), ct);
            case StepKind.Wait:
                await Task.Delay(TimeSpan.FromSeconds(int.Parse(value, CultureInfo.InvariantCulture)), ct);
                return null;
            case StepKind.StartService:
                await svc.ServiceAsync(value, "start", ct);
                return "Running.";
            case StepKind.StopService:
                await svc.ServiceAsync(value, "stop", ct);
                return "Stopped.";
            case StepKind.RestartService:
                await svc.ServiceAsync(value, "restart", ct);
                return "Restarted.";
            case StepKind.RunCommand:
                var pid = await svc.RunAsync(value, ct);
                return pid == 0 ? "Started." : $"Started as process {pid}.";
            case StepKind.CheckFreeDisk:
                var parts = value.Split(' ');
                var free = await svc.FreeGbAsync(parts[0], ct);
                var need = int.Parse(parts[1], CultureInfo.InvariantCulture);
                return free >= need ? $"{free:0.#} GB free on {parts[0]}." : throw new InvalidOperationException($"Only {free:0.#} GB free on {parts[0]}; {need} GB needed.");
            default:
                throw new ArgumentException($"Unknown step kind '{step.Kind}'.");
        }
    }

    private async Task<string?> WaitForDeviceAsync(WorkflowDeviceService svc, string device, int minutes, CancellationToken ct)
    {
        _bootBeforeRestart.TryGetValue(device, out var before);
        var deadline = DateTime.UtcNow.AddMinutes(minutes);
        // Give a device that was just told to restart time to go down before the first look.
        if (before is not null) await Task.Delay(PollInterval, ct);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var (reachable, boot) = await svc.ProbeAsync(ct);
            if (reachable && (before is null || boot is null || boot > before.Value.AddSeconds(1)))
            {
                _bootBeforeRestart.TryRemove(device, out _);
                return boot is { } b ? $"Back online, started {b:g}." : "Back online.";
            }
            await Task.Delay(PollInterval, ct);
        }
        throw new InvalidOperationException($"{device} did not come back within {minutes} minute(s).");
    }
}
