namespace Azr.Core;

public enum LapsFlavor { None, WindowsLaps, LegacyLaps }

/// <summary>Raw AD values for one computer. Only expiration attributes are read, never a password.</summary>
public sealed record LapsAdComputer(
    string Name, string DistinguishedName, long? WindowsLapsExpiry, long? LegacyLapsExpiry,
    DateTime? PasswordLastSet, string? OperatingSystem, string? OperatingSystemVersion);

public sealed record LapsRow(
    string Name, string State, string Flavor, DateTime? Expires, DateTime? PasswordLastSet,
    string? OS, string? OSVersion, string DistinguishedName);

public static class LapsDashboard
{
    public const string Compliant = "Compliant", Overdue = "Overdue", TooFar = "Expires too far out", Missing = "No LAPS password";

    public static LapsRow Classify(LapsAdComputer c, DateTime now, int maxDays = 30)
    {
        var flavor = LapsFlavor.None;
        DateTime? expires = null;
        if (c.WindowsLapsExpiry is > 0) { flavor = LapsFlavor.WindowsLaps; expires = DateTime.FromFileTime(c.WindowsLapsExpiry.Value); }
        else if (c.LegacyLapsExpiry is > 0) { flavor = LapsFlavor.LegacyLaps; expires = DateTime.FromFileTime(c.LegacyLapsExpiry.Value); }
        var state = flavor == LapsFlavor.None ? Missing
            : expires < now ? Overdue
            : expires > now.AddDays(maxDays) ? TooFar
            : Compliant;
        return new LapsRow(c.Name, state, FlavorText(flavor), expires, c.PasswordLastSet, c.OperatingSystem, c.OperatingSystemVersion, c.DistinguishedName);
    }

    public static string FlavorText(LapsFlavor f) => f switch
    {
        LapsFlavor.WindowsLaps => "Windows LAPS",
        LapsFlavor.LegacyLaps => "Legacy LAPS",
        _ => "None",
    };

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<LapsRow> rows)
    {
        int Count(Func<LapsRow, bool> p) => rows.Count(p);
        return
        [
            new("LAPS password in Active Directory",
            [
                new("With LAPS password", Count(r => r.Flavor != "None"), Palette.Indigo),
                new("Without LAPS password", Count(r => r.Flavor == "None"), Palette.Red),
            ]),
            new("Compliance state",
            [
                new(Compliant, Count(r => r.State == Compliant), Palette.Green),
                new(Overdue, Count(r => r.State == Overdue), Palette.Amber),
                new(TooFar, Count(r => r.State == TooFar), Palette.Violet),
                new(Missing, Count(r => r.State == Missing), Palette.Red),
            ]),
            new("LAPS flavor",
            [
                new("Windows LAPS", Count(r => r.Flavor == "Windows LAPS"), Palette.Indigo),
                new("Legacy LAPS", Count(r => r.Flavor == "Legacy LAPS"), Palette.Blue),
                new("None", Count(r => r.Flavor == "None"), Palette.Slate),
            ]),
        ];
    }
}

/// <summary>AZR chart colours (shared by every dashboard).</summary>
public static class Palette
{
    public const string Indigo = "#6366F1", Green = "#16A34A", Amber = "#F59E0B", Violet = "#A855F7", Red = "#EF4444", Blue = "#3B82F6", Slate = "#94A3B8";
}
