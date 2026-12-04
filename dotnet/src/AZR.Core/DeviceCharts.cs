namespace Azr.Core;

/// <summary>Charts for the device windows.</summary>
public static class DeviceCharts
{
    /// <summary>One used/free pie per fixed disk (sizes in GB).</summary>
    public static IReadOnlyList<ChartSpec> Disks(IEnumerable<DiskRow> disks) => disks
        .Where(d => d.SizeGB > 0)
        .Select(d => new ChartSpec($"{d.Drive} {d.Label}".Trim(),
        [
            new ChartSlice($"Used {d.SizeGB - d.FreeGB:0.#} GB", Math.Round(d.SizeGB - d.FreeGB), d.FreePercent < 10 ? Palette.Red : Palette.Indigo),
            new ChartSlice($"Free {d.FreeGB:0.#} GB", Math.Round(d.FreeGB), Palette.Slate),
        ]))
        .ToList();

    /// <summary>Services by state, and automatic services that are not running (usually the ones that matter).</summary>
    public static IReadOnlyList<ChartSpec> Services(IReadOnlyCollection<ServiceRow> services)
    {
        int Count(Func<ServiceRow, bool> f) => services.Count(f);
        return
        [
            new ChartSpec("Service state",
            [
                new ChartSlice("Running", Count(s => s.State == "Running"), Palette.Green),
                new ChartSlice("Stopped", Count(s => s.State == "Stopped"), Palette.Slate),
                new ChartSlice("Other", Count(s => s.State is not ("Running" or "Stopped")), Palette.Amber),
            ]),
            new ChartSpec("Automatic services",
            [
                new ChartSlice("Running", Count(s => s.StartMode == "Auto" && s.State == "Running"), Palette.Green),
                new ChartSlice("Not running", Count(s => s.StartMode == "Auto" && s.State != "Running"), Palette.Red),
            ]),
        ];
    }

    /// <summary>BitLocker protection across volumes.</summary>
    public static IReadOnlyList<ChartSpec> BitLocker(IReadOnlyCollection<BitLockerVolumeRow> volumes) =>
    [
        new ChartSpec("Volume protection",
        [
            new ChartSlice("Protected", volumes.Count(v => v.Protection == "On"), Palette.Green),
            new ChartSlice("Not protected", volumes.Count(v => v.Protection != "On"), Palette.Red),
        ]),
    ];
}
