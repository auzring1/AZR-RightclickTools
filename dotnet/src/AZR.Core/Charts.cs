namespace Azr.Core;

public sealed record ChartSlice(string Label, double Value, string Color);

public sealed record ChartSpec(string Title, IReadOnlyList<ChartSlice> Slices)
{
    public double Total => Slices.Sum(s => s.Value);
}

/// <summary>One drawable pie wedge. Points are on the circle; angles start at 12 o'clock and run clockwise.</summary>
public sealed record PieWedge(ChartSlice Slice, double Share, bool Full, double X0, double Y0, double X1, double Y1, bool LargeArc);

public static class PieGeometry
{
    /// <summary>Wedges for the non-zero slices. A lone 100 % slice is flagged Full (one arc cannot draw a full circle).</summary>
    public static IReadOnlyList<PieWedge> Wedges(IEnumerable<ChartSlice> slices, double radius, double cx, double cy)
    {
        var items = slices.Where(s => s.Value > 0).ToList();
        var total = items.Sum(s => s.Value);
        if (total <= 0) return [];
        var result = new List<PieWedge>(items.Count);
        var angle = -90.0;
        foreach (var s in items)
        {
            var share = s.Value / total;
            var sweep = 360.0 * share;
            double a0 = angle * Math.PI / 180, a1 = (angle + sweep) * Math.PI / 180;
            result.Add(new PieWedge(s, share, items.Count == 1,
                cx + radius * Math.Cos(a0), cy + radius * Math.Sin(a0),
                cx + radius * Math.Cos(a1), cy + radius * Math.Sin(a1),
                sweep > 180));
            angle += sweep;
        }
        return result;
    }
}
