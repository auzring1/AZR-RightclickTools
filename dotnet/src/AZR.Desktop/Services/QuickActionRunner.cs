using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Azr.Core;
using Azr.Desktop.Windows;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>
/// Runs a right-click action that needs no window of its own (a client cycle, a restart, a tool opened on this computer) and reports it in a
/// small dialog. It asks first when the action changes something, and every run is written to the audit log.
/// </summary>
public static class QuickActionRunner
{
    /// <summary>Returns the process exit code: 0 when the action ran or was cancelled, 1 when it failed.</summary>
    public static async Task<int> RunAsync(LaunchOptions options)
    {
        var action = QuickActions.Find(options.Action ?? "") ?? throw new ArgumentException("Unknown action.");
        var computer = options.Computer!;
        if (options.Demo) return 0;

        // Ask first: a value for the actions that need one, then the yes/no (or the device name for destructive ones).
        string? text = null;
        var size = 0;
        switch (action.Input)
        {
            case QuickInput.Message:
                text = FormDialog.Show(null, action.Title, "Send", [new FormField($"Message for the users of {computer} (letters, digits and basic punctuation):", "", Multiline: true)], v => RemoteCommands.MessageText(v[0]))?[0].Trim();
                if (text is null) return Cancelled(action, computer);
                break;
            case QuickInput.CacheSizeMb:
                var value = FormDialog.Show(null, action.Title, "Set size", [new FormField($"New client cache size on {computer} in MB (1 to 1048576):", "10240")], v => RemoteCommands.CacheSizeMb(v[0]));
                if (value is null) return Cancelled(action, computer);
                size = RemoteCommands.CacheSizeMb(value[0]);
                break;
        }
        if (action.Confirm && !AzrDialog.ConfirmRisk(null, action.Title, action.Risk, 0, computer)) return Cancelled(action, computer);

        Outcome outcome;
        string? failure = null;
        string done = $"{action.Title} was started on {computer}.";
        try { done = await ExecuteAsync(action, computer, text, size); outcome = Outcome.Success; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            outcome = Outcome.Failure;
            failure = ex.Message;
        }

        var err = Audit.Write(Audit.Create(action.Title, [computer], action.Risk, outcome, failure));
        if (outcome == Outcome.Success)
        {
            // Tools opened on this computer speak for themselves; everything else gets a one-line confirmation.
            if (action.Kind != QuickKind.Launch || err is not null)
                AzrDialog.Info(null, action.Title, done + (err is null ? "" : $"\n\nThe audit log could not be written: {err}"));
            return 0;
        }
        AzrDialog.Error(null, $"{action.Title} could not be done on {computer}.\n\n{failure}");
        return 1;
    }

    private static int Cancelled(QuickAction action, string computer)
    {
        if (action.Risk != Risk.Read) Audit.Write(Audit.Create(action.Title, [computer], action.Risk, Outcome.Cancelled));
        return 0;
    }

    /// <summary>Does the work and returns the sentence to show on success.</summary>
    public static async Task<string> ExecuteAsync(QuickAction action, string computer, string? text, int cacheSizeMb)
    {
        var ct = CancellationToken.None;
        var device = new WorkflowDeviceService(computer);
        switch (action.Kind)
        {
            case QuickKind.Cycles:
                foreach (var id in action.ScheduleIds) await device.TriggerAsync(id, ct);
                return $"{action.Title} was started on {computer}.\nThe client runs it in the background; it can take a few minutes to finish.";
            case QuickKind.Command:
                await device.StartCommandAsync(win => RemoteCommands.Command(action.Id, win, text), ct);
                return action.Id switch
                {
                    "Restart" => $"{computer} will restart in 60 seconds. Use Cancel Pending Restart/Shutdown to stop it.",
                    "Shutdown" => $"{computer} will shut down in 60 seconds. Use Cancel Pending Restart/Shutdown to stop it.",
                    "SendNotification" => $"The message was sent to the users of {computer}.",
                    _ => $"{action.Title} was started on {computer}.",
                };
            case QuickKind.Service:
                var restart = action.Id == "RestartCcmExec";
                await device.ServiceAsync("CcmExec", restart ? "restart" : "stop", ct);
                return restart ? $"The ConfigMgr client service was restarted on {computer}." : $"The ConfigMgr client service was stopped on {computer}. Nothing is managed until it is started again.";
            case QuickKind.Repair:
                await device.RepairClientAsync(ct);
                return $"The ConfigMgr client repair was started on {computer}.";
            case QuickKind.CacheSize:
                await device.SetCacheSizeAsync(cacheSizeMb, ct);
                return $"The client cache size on {computer} is now {cacheSizeMb:N0} MB.";
            case QuickKind.Launch:
                var spec = RemoteCommands.Launch(action.Id, computer);
                var psi = new ProcessStartInfo(spec.File) { UseShellExecute = spec.ShellExecute };
                foreach (var a in spec.Arguments) psi.ArgumentList.Add(a);
                using (Process.Start(psi)) { }
                return $"{action.Title} was opened for {computer}.";
            case QuickKind.Ping:
                return await PingAsync(computer);
            default:
                throw new ArgumentException($"Unknown action kind '{action.Kind}'.");
        }
    }

    /// <summary>One ping, then the two ports the other actions depend on: WinRM (5985) and RPC (135, for DCOM).</summary>
    private static async Task<string> PingAsync(string computer)
    {
        string reply;
        try
        {
            using var ping = new Ping();
            var r = await ping.SendPingAsync(computer, 3000);
            reply = r.Status == IPStatus.Success ? $"replied in {r.RoundtripTime} ms ({r.Address})" : $"no reply ({r.Status})";
        }
        catch (PingException ex) { reply = "no reply (" + (ex.InnerException?.Message ?? ex.Message) + ")"; }
        var winrm = await PortOpenAsync(computer, 5985);
        var rpc = await PortOpenAsync(computer, 135);
        return $"{computer}\n\nPing: {reply}\nWinRM (port 5985): {(winrm ? "open" : "closed or filtered")}\nRPC (port 135, used for DCOM): {(rpc ? "open" : "closed or filtered")}";
    }

    private static async Task<bool> PortOpenAsync(string computer, int port)
    {
        try
        {
            using var tcp = new TcpClient();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await tcp.ConnectAsync(computer, port, timeout.Token);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException) { return false; }
    }
}
