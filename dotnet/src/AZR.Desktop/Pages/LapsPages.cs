using System.Collections;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Shell;

namespace Azr.Desktop.Pages;

public static class LapsPages
{
    public static ShellWindow CreateWindow(string? searchBase = null, int maxDays = 30, bool demo = false)
    {
        Func<CancellationToken, Task<IList>> load = demo
            ? _ => Task.FromResult<IList>(DemoData.Laps(DateTime.Now))
            : async ct => await LapsService.LoadAsync(searchBase, maxDays, ct);
        PageDefinition page = new("Computers", Glyphs.Computer, load,
            Charts: rows => LapsDashboard.Charts(rows.Cast<LapsRow>().ToList()),
            EmptyText: "No enabled computer accounts were found.");
        var subtitle = demo ? "Demo data: Active Directory is not contacted"
            : "Windows LAPS and legacy LAPS password presence and expiry, read from Active Directory. Passwords are never read.";
        return new ShellWindow("LAPS Dashboard", subtitle, [page]);
    }
}
