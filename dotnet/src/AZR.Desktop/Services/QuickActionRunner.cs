using Azr.Core;
using Azr.Desktop.Windows;

namespace Azr.Desktop.Services;

/// <summary>
/// Runs a right-click action that needs no window (a client cycle such as Hardware Inventory) and reports it in a small dialog.
/// Every real run is written to the audit log.
/// </summary>
public static class QuickActionRunner
{
    /// <summary>Returns the process exit code: 0 when the cycles were started, 1 when they were not.</summary>
    public static async Task<int> RunAsync(LaunchOptions options)
    {
        var action = QuickActions.Find(options.Action ?? "") ?? throw new ArgumentException("Unknown action.");
        var computer = options.Computer!;
        if (options.Demo) return 0;

        Outcome outcome;
        string? message = null;
        try
        {
            var device = new WorkflowDeviceService(computer);
            foreach (var id in action.ScheduleIds) await device.TriggerAsync(id, CancellationToken.None);
            outcome = Outcome.Success;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            outcome = Outcome.Failure;
            message = ex.Message;
        }

        var err = Audit.Write(Audit.Create(action.Title, [computer], Risk.Change, outcome, message));
        if (outcome == Outcome.Success)
        {
            AzrDialog.Info(null, action.Title, $"{action.Title} was started on {computer}.\nThe client runs it in the background; it can take a few minutes to finish."
                + (err is null ? "" : $"\n\nThe audit log could not be written: {err}"));
            return 0;
        }
        AzrDialog.Error(null, $"{action.Title} could not be started on {computer}.\n\n{message}");
        return 1;
    }
}
