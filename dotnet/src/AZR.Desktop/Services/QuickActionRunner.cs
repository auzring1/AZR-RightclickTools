using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Collections;
using System.Net;
using Azr.Core;
using Azr.Desktop.Shell;
using Azr.Desktop.Windows;
using Microsoft.Management.Infrastructure;

namespace Azr.Desktop.Services;

/// <summary>What the person typed before an action ran.</summary>
public sealed record ActionInput(string? Text = null, int CacheSizeMb = 0, string? CollectionId = null);

/// <summary>
/// Runs a right-click action that needs no window of its own (a client cycle, a restart, a tool opened on this computer) and reports it in a
/// small dialog. It asks first when the action changes something, and every run is written to the audit log. On a collection it runs the
/// action on every member, asks once, and shows the result per device.
/// </summary>
public static class QuickActionRunner
{
    private const int Parallel = 8;

    /// <summary>Returns the process exit code: 0 when the action ran or was cancelled, 1 when it failed.</summary>
    public static async Task<int> RunAsync(LaunchOptions options, SiteConnection? site)
    {
        var action = QuickActions.Find(options.Action ?? "") ?? throw new ArgumentException("Unknown action.");
        if (options.Demo) return 0;
        if (options.Collection is { } collection) return await RunOnCollectionAsync(action, collection, site!);
        if (options.User is { } user) return await RunOnUserAsync(action, user);
        if (options.DistributionPointName is { } dp) return await RunOnDistributionPointAsync(action, dp, site!);
        return await RunOnDeviceAsync(action, options.Computer!, site);
    }

    // ---------- one user ----------

    private static async Task<int> RunOnUserAsync(QuickAction action, string user)
    {
        if (!AzrDialog.ConfirmRisk(null, action.Title, action.Risk, 0, user)) return Cancelled(action, [user]);
        var ad = new UserService(user);
        Outcome outcome;
        string? failure = null;
        try
        {
            switch (action.Id)
            {
                case "UnlockUser": await ad.UnlockAsync(CancellationToken.None); break;
                case "EnableUser": await ad.SetEnabledAsync(true, CancellationToken.None); break;
                case "DisableUser": await ad.SetEnabledAsync(false, CancellationToken.None); break;
                case "ExpireUserPassword": await ad.ForcePasswordChangeAsync(CancellationToken.None); break;
                default: throw new ArgumentException($"Unknown user action '{action.Id}'.");
            }
            outcome = Outcome.Success;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            outcome = Outcome.Failure;
            failure = ex.Message;
        }
        var err = Audit.Write(Audit.Create(action.Title, [user], action.Risk, outcome, failure));
        if (outcome == Outcome.Success) AzrDialog.Info(null, action.Title, $"{action.Title} was done for {user}." + (err is null ? "" : $"\n\nThe audit log could not be written: {err}"));
        else AzrDialog.Error(null, $"{action.Title} could not be done for {user}.\n\n{failure}");
        return outcome == Outcome.Success ? 0 : 1;
    }

    // ---------- one distribution point ----------

    private static async Task<int> RunOnDistributionPointAsync(QuickAction action, string dp, SiteConnection site)
    {
        var sms = new SmsProviderService(site);
        List<ContentRow> failed;
        try { failed = (await sms.DistributionPointContentAsync(dp, CancellationToken.None)).Where(r => ContentDashboard.IsFailed(r.StateCode)).ToList(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AzrDialog.Error(null, $"The content of {dp} could not be read.\n\n{ex.Message}");
            return 1;
        }
        if (failed.Count == 0)
        {
            AzrDialog.Info(null, action.Title, $"No content on {dp} has failed.");
            return 0;
        }
        if (!AzrDialog.ConfirmRisk(null, action.Title, action.Risk, failed.Count, dp, "package")) return Cancelled(action, [dp]);

        var problems = new List<string>();
        foreach (var row in failed)
        {
            try { await sms.RedistributeAsync(row, CancellationToken.None); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { problems.Add($"{row.Package}: {ex.Message}"); }
        }
        var outcome = problems.Count == 0 ? Outcome.Success : problems.Count == failed.Count ? Outcome.Failure : Outcome.Partial;
        var err = Audit.Write(Audit.Create(action.Title, [dp], action.Risk, outcome, problems.Count == 0 ? null : $"{problems.Count} of {failed.Count} failed. {string.Join("; ", problems.Take(3))}"));
        var text = $"Redistribution was requested for {failed.Count - problems.Count} of {failed.Count} failed package(s) on {dp}." + (problems.Count == 0 ? "" : $"\n\nNot requested:\n{string.Join("\n", problems.Take(10))}") + (err is null ? "" : $"\n\nThe audit log could not be written: {err}");
        if (problems.Count == 0) AzrDialog.Info(null, action.Title, text); else AzrDialog.Error(null, text);
        return problems.Count == 0 ? 0 : 1;
    }

    // ---------- one device ----------

    private static async Task<int> RunOnDeviceAsync(QuickAction action, string computer, SiteConnection? site)
    {
        switch (action.Kind)
        {
            case QuickKind.Collections:
                return Show(action, computer, $"Collections of {computer}", "The collections the device is a member of",
                    new PageDefinition("Collections", Glyphs.List, Rows(ct => new SmsProviderService(site!).CollectionsOfDeviceAsync(computer, ct)), EmptyText: "The device is not a member of any collection."));
            case QuickKind.StatusMessages:
                return Show(action, computer, $"Status messages of {computer}", "Status messages from the last 24 hours, newest first (at most 500)",
                    new PageDefinition("Status messages", Glyphs.List, Rows(ct => new SmsProviderService(site!).StatusMessagesAsync(computer, 24, 500, ct)), EmptyText: "There are no status messages from the last 24 hours."));
        }

        var input = await AskAsync(action, computer, "device", site, computer);
        if (input is null) return Cancelled(action, [computer]);
        if (action.Confirm && !AzrDialog.ConfirmRisk(null, action.Title, action.Risk, 0, computer)) return Cancelled(action, [computer]);

        Outcome outcome;
        string? failure = null;
        string done = $"{action.Title} was started on {computer}.";
        try { done = await ExecuteAsync(action, computer, input, site, CancellationToken.None); outcome = Outcome.Success; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            outcome = Outcome.Failure;
            failure = ex.Message;
        }

        var err = action.Risk == Risk.Read && outcome == Outcome.Success ? null : Audit.Write(Audit.Create(action.Title, [computer], action.Risk, outcome, failure));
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

    private static Func<CancellationToken, Task<System.Collections.IList>> Rows<T>(Func<CancellationToken, Task<List<T>>> load) => async ct => await load(ct);

    private static int Show(QuickAction action, string target, string title, string subtitle, PageDefinition page)
    {
        new ShellWindow(title, subtitle, [page], [target]).ShowDialog();
        return 0;
    }

    /// <summary>Asks for what the action needs. Returns null when the person cancels.</summary>
    private static async Task<ActionInput?> AskAsync(QuickAction action, string target, string noun, SiteConnection? site, string? device)
    {
        switch (action.Input)
        {
            case QuickInput.Message:
                var text = FormDialog.Show(null, action.Title, "Send", [new FormField($"Message for the users of {target} (letters, digits and basic punctuation):", "", Multiline: true)], v => RemoteCommands.MessageText(v[0]))?[0].Trim();
                return text is null ? null : new ActionInput(Text: text);
            case QuickInput.CacheSizeMb:
                var value = FormDialog.Show(null, action.Title, "Set size", [new FormField($"New client cache size on {target} in MB (1 to 1048576):", "10240")], v => RemoteCommands.CacheSizeMb(v[0]));
                return value is null ? null : new ActionInput(CacheSizeMb: RemoteCommands.CacheSizeMb(value[0]));
            case QuickInput.CollectionToAdd or QuickInput.CollectionToRemove:
                var adding = action.Input == QuickInput.CollectionToAdd;
                List<DeviceCollectionRow> choices;
                try
                {
                    var sms = new SmsProviderService(site!);
                    choices = adding ? await sms.DeviceCollectionsAsync(CancellationToken.None) : (await sms.CollectionsOfDeviceAsync(device!, CancellationToken.None)).Where(c => c.Type == "Device").ToList();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    AzrDialog.Error(null, $"The collections could not be read.\n\n{ex.Message}");
                    return null;
                }
                if (choices.Count == 0)
                {
                    AzrDialog.Info(null, action.Title, adding ? "The site has no device collections." : $"{device} is not a member of any device collection.");
                    return null;
                }
                var labels = choices.Select(c => $"{c.Name} ({c.CollectionId})").ToList();
                var picked = FormDialog.Show(null, action.Title, adding ? "Add" : "Remove", [new FormField(adding ? $"Add {device} to this device collection (a direct rule is added):" : $"Remove the direct rule for {device} from this device collection:", labels[0], labels)]);
                return picked is null ? null : new ActionInput(CollectionId: choices[labels.IndexOf(picked[0])].CollectionId);
            default:
                return new ActionInput();
        }
    }

    private static int Cancelled(QuickAction action, IReadOnlyCollection<string> targets)
    {
        if (action.Risk != Risk.Read) Audit.Write(Audit.Create(action.Title, targets, action.Risk, Outcome.Cancelled));
        return 0;
    }

    // ---------- every member of a collection ----------

    private static async Task<int> RunOnCollectionAsync(QuickAction action, string collectionId, SiteConnection site)
    {
        var sms = new SmsProviderService(site);
        string name;
        List<CollectionMemberRow> members;
        try
        {
            var info = await sms.CollectionAsync(collectionId, CancellationToken.None);
            name = info.Name;
            members = await sms.MembersAsync(collectionId, CancellationToken.None);
            if (info.Type == 1 && action.Kind != QuickKind.CollectionSummary) throw new InvalidOperationException($"{name} is a collection of users. This action needs a collection of devices.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AzrDialog.Error(null, $"{action.Title}: the collection {collectionId} could not be read.\n\n{ex.Message}");
            return 1;
        }
        var label = $"{name} ({collectionId})";

        if (action.Kind == QuickKind.CollectionSummary) return CollectionSummary(action, sms, collectionId, label, members);
        if (action.Kind == QuickKind.ExportMembers) return ExportMembers(action, collectionId, members);

        if (members.Count == 0)
        {
            AzrDialog.Info(null, action.Title, $"{label} has no member devices.");
            return 0;
        }
        if (members.Count > BulkResults.MaxDevices)
        {
            AzrDialog.Error(null, $"{label} has {members.Count:N0} devices. One run is limited to {BulkResults.MaxDevices:N0}; use a smaller collection.");
            return 1;
        }

        var input = await AskAsync(action, $"the {members.Count} devices of {name}", "device", site, null);
        if (input is null) return Cancelled(action, [collectionId]);
        // A run over a collection always asks first, whatever the single-device menu does.
        if (action.Risk != Risk.Read && !AzrDialog.ConfirmRisk(null, action.Title, action.Risk, members.Count, collectionId, "device")) return Cancelled(action, [collectionId]);

        async Task<IList> Run(CancellationToken ct)
        {
            var rows = await RunAllAsync(action, members.Select(m => m.Name).ToList(), input, site, ct);
            if (action.Risk != Risk.Read)
                Audit.Write(Audit.Create(action.Title, members.Select(m => m.Name), action.Risk, BulkResults.OutcomeOf(rows), BulkResults.FailureSummary(rows)));
            return rows;
        }
        var page = new PageDefinition("Devices", Glyphs.Computer, Run, Charts: r => BulkResults.Charts(r.Cast<BulkRow>().ToList()), EmptyText: "Nothing ran.");
        new ShellWindow(action.Title, $"{label}: {members.Count} device(s), {Parallel} at a time. Devices that cannot be reached show Failed with the reason", [page], [collectionId]).ShowDialog();
        return 0;
    }

    /// <summary>Runs the action on every device, a few at a time, and returns one row per device in the order of the collection.</summary>
    internal static async Task<List<BulkRow>> RunAllAsync(QuickAction action, IReadOnlyList<string> devices, ActionInput input, SiteConnection? site, CancellationToken ct)
    {
        var rows = new BulkRow[devices.Count];
        using var gate = new SemaphoreSlim(Parallel);
        await Task.WhenAll(devices.Select(async (device, i) =>
        {
            await gate.WaitAsync(ct);
            try { rows[i] = BulkResults.Success(device, await ExecuteAsync(action, device, input, site, ct)); }
            catch (OperationCanceledException) { rows[i] = BulkResults.Failure(device, "Stopped before it ran."); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { rows[i] = BulkResults.Failure(device, ex.Message); }
            finally { gate.Release(); }
        }));
        return [.. rows];
    }

    private static int CollectionSummary(QuickAction action, SmsProviderService sms, string collectionId, string label, List<CollectionMemberRow> members)
    {
        var pages = new[]
        {
            new PageDefinition("Summary", Glyphs.Info, Rows<CollectionSummaryRow>(async ct => [await sms.CollectionSummaryAsync(collectionId, ct)]), EmptyText: "The collection was not found."),
            new PageDefinition("Members", Glyphs.Computer, ct => Task.FromResult<System.Collections.IList>(members), EmptyText: "The collection has no member devices."),
        };
        new ShellWindow(action.Title, label, pages, [collectionId]).ShowDialog();
        return 0;
    }

    private static int ExportMembers(QuickAction action, string collectionId, List<CollectionMemberRow> members)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = action.Title, Filter = "CSV file (*.csv)|*.csv", FileName = $"members-{collectionId}.csv",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), OverwritePrompt = true,
        };
        if (dialog.ShowDialog() != true) return 0;
        try
        {
            System.IO.File.WriteAllText(dialog.FileName, Tabular.ToCsv(members.Cast<object>()), new System.Text.UTF8Encoding(true));
            AzrDialog.Info(null, action.Title, $"Exported {members.Count:N0} member(s) to:\n{dialog.FileName}");
            return 0;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            AzrDialog.Error(null, $"The file could not be written.\n\n{ex.Message}");
            return 1;
        }
    }

    // ---------- the work on one device ----------

    /// <summary>Does the work on one device and returns the sentence to show on success.</summary>
    public static async Task<string> ExecuteAsync(QuickAction action, string computer, ActionInput input, SiteConnection? site, CancellationToken ct)
    {
        var device = new WorkflowDeviceService(computer);
        SmsProviderService Sms() => new(site ?? throw new InvalidOperationException("No ConfigMgr site is known for this action."));
        switch (action.Kind)
        {
            case QuickKind.Cycles:
                foreach (var id in action.ScheduleIds) await device.TriggerAsync(id, ct);
                return $"{action.Title} was started on {computer}.\nThe client runs it in the background; it can take a few minutes to finish.";
            case QuickKind.Command:
                await device.StartCommandAsync(win => RemoteCommands.Command(action.Id, win, input.Text), ct);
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
                await device.SetCacheSizeAsync(input.CacheSizeMb, ct);
                return $"The client cache size on {computer} is now {input.CacheSizeMb:N0} MB.";
            case QuickKind.Launch:
                var spec = RemoteCommands.Launch(action.Id, computer);
                var psi = new ProcessStartInfo(spec.File) { UseShellExecute = spec.ShellExecute };
                foreach (var a in spec.Arguments) psi.ArgumentList.Add(a);
                using (Process.Start(psi)) { }
                return $"{action.Title} was opened for {computer}.";
            case QuickKind.Ping:
                return await PingAsync(computer);
            case QuickKind.Wake:
                var macs = WakeOnLan.Usable(await Sms().MacAddressesAsync(computer, ct));
                if (macs.Count == 0) throw new InvalidOperationException($"ConfigMgr has no usable MAC address for {computer}.");
                using (var udp = new UdpClient { EnableBroadcast = true })
                    foreach (var mac in macs)
                    {
                        var packet = WakeOnLan.MagicPacket(mac);
                        await udp.SendAsync(packet, packet.Length, new IPEndPoint(IPAddress.Broadcast, 9));
                    }
                return $"A magic packet was sent for {macs.Count} MAC address(es) of {computer}.\nThe device wakes only if its network card allows it and the packet reaches its subnet.";
            case QuickKind.Membership:
                var add = action.Input == QuickInput.CollectionToAdd;
                await Sms().SetDirectRuleAsync(input.CollectionId!, computer, add, ct);
                return add ? $"{computer} was added to {input.CollectionId} with a direct rule. Membership updates after the next collection evaluation."
                           : $"The direct rule for {computer} was removed from {input.CollectionId}. Membership updates after the next collection evaluation.";
            case QuickKind.LapsStatus:
                return (await AdComputerService.LapsStatusAsync(computer, ct)).Describe(DateTime.Now);
            case QuickKind.LapsRotate:
                var flavor = await AdComputerService.LapsRotateAsync(computer, ct);
                return $"The {LapsDashboard.FlavorText(flavor)} expiry of {computer} was set to now. The client changes the password at its next policy processing.";
            case QuickKind.LocalAdmins:
                var admins = await new SystemInfoService(computer).LocalAdminsAsync(ct);
                return $"{admins.Count} member(s): {string.Join(", ", admins.Select(a => a.Member))}";
            case QuickKind.BitLockerCompliance:
                return await BitLockerComplianceAsync(computer, ct);
            default:
                throw new ArgumentException($"{action.Title} cannot run on a single device this way.");
        }
    }

    private static async Task<string> BitLockerComplianceAsync(string computer, CancellationToken ct)
    {
        List<BitLockerVolumeRow> volumes;
        try { volumes = await new SecurityService(computer).BitLockerAsync(ct); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { throw new InvalidOperationException($"Unreachable: {ex.Message}"); }
        var os = BitLockerCompliance.OsVolume(volumes);
        int? keys = null;
        try { keys = await AdComputerService.BitLockerKeyCountAsync(computer, ct); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* no AD answer: the key check is left out, as in the PowerShell module */ }
        var status = BitLockerCompliance.Status(true, os?.Protection == "On", os?.HasRecoveryPassword == true, keys);
        return $"{status}. OS volume {os?.Volume ?? "none"}: {os?.Protectors ?? "no protectors"}. Keys in AD: {(keys?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "not checked")}";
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
