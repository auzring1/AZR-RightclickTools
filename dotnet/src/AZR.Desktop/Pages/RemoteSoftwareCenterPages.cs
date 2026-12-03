using System.Collections;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Shell;

namespace Azr.Desktop.Pages;

public static class RemoteSoftwareCenterPages
{
    public static ShellWindow CreateWindow(string computer, bool demo = false)
    {
        if (demo) return CreateDemo(computer);
        var svc = new RscService(computer);
        PageDefinition[] pages =
        [
            new("Applications", "", async ct => await svc.ApplicationsAsync(ct), Actions:
            [
                new RowAction("Install", Risk.Change, (row, ct) => svc.ApplicationActionAsync((RscApplication)row, true, ct)),
                new RowAction("Uninstall", Risk.Destructive, (row, ct) => svc.ApplicationActionAsync((RscApplication)row, false, ct)),
            ], EmptyText: "No applications are deployed to this device or its user."),
            new("Software Updates", "", async ct => await svc.UpdatesAsync(ct), Actions:
            [
                new RowAction("Install selected", Risk.Change, (row, ct) => svc.InstallUpdatesAsync([(RscUpdate)row], ct)),
            ], EmptyText: "No software updates are pending on this device."),
            new("Task Sequences and Packages", "", async ct => await svc.ProgramsAsync(ct), EmptyText: "No packages or task sequences are advertised to this device."),
            new("Compliance", "", async ct => await svc.BaselinesAsync(ct), EmptyText: "No configuration baselines are assigned to this device."),
        ];
        return new ShellWindow($"Remote Software Center - {computer}", $"Software Center of {computer}: applications, updates, task sequences and compliance", pages, [computer]);
    }

    private static ShellWindow CreateDemo(string computer)
    {
        static Task Pretend(object _, CancellationToken ct) => Task.Delay(400, ct);
        PageDefinition[] pages =
        [
            new("Applications", "\uE71D", _ => Task.FromResult<IList>(DemoData.Applications()), Actions:
                [new RowAction("Install", Risk.Change, Pretend), new RowAction("Uninstall", Risk.Destructive, Pretend)]),
            new("Software Updates", "\uE895", _ => Task.FromResult<IList>(DemoData.Updates()), Actions: [new RowAction("Install selected", Risk.Change, Pretend)]),
            new("Task Sequences and Packages", "\uE8FD", _ => Task.FromResult<IList>(DemoData.Programs())),
            new("Compliance", "\uE73E", _ => Task.FromResult<IList>(DemoData.Baselines())),
        ];
        return new ShellWindow($"Remote Software Center - {computer}", "Demo data: no device is contacted", pages, [computer]);
    }
}
