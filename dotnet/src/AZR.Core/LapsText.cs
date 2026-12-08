namespace Azr.Core;

/// <summary>LAPS state of one computer as read from AD: the flavor and when the password expires. Never the password.</summary>
public sealed record LapsStatusInfo(LapsFlavor Flavor, DateTime? Expires)
{
    /// <summary>One sentence, e.g. "Windows LAPS, password expires 12/20/2026 10:00 (in 12 days)".</summary>
    public string Describe(DateTime now)
    {
        if (Flavor == LapsFlavor.None || Expires is null) return "No LAPS password is stored in AD for this computer.";
        var days = (Expires.Value - now).TotalDays;
        var when = days >= 0 ? $"in {Math.Floor(days):0} day(s)" : $"{Math.Floor(-days):0} day(s) ago, the client has not rotated it yet";
        return $"{LapsDashboard.FlavorText(Flavor)}, password {(days >= 0 ? "expires" : "expired")} {Expires.Value:g} ({when})";
    }

    /// <summary>Picks the flavor from the two expiry attributes (Windows LAPS wins when both are set).</summary>
    public static LapsStatusInfo From(long? windowsLapsExpiry, long? legacyLapsExpiry) =>
        windowsLapsExpiry is > 0 ? new(LapsFlavor.WindowsLaps, DateTime.FromFileTime(windowsLapsExpiry.Value))
        : legacyLapsExpiry is > 0 ? new(LapsFlavor.LegacyLaps, DateTime.FromFileTime(legacyLapsExpiry.Value))
        : new(LapsFlavor.None, null);
}
