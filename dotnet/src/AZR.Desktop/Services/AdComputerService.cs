using System.DirectoryServices;
using System.Globalization;
using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>Per-computer Active Directory work for right-click actions: LAPS status and rotation, and BitLocker key escrow counts. No password is ever read.</summary>
public static class AdComputerService
{
    private const string WindowsLaps = "msLAPS-PasswordExpirationTime", LegacyLaps = "ms-Mcs-AdmPwdExpirationTime";

    /// <summary>Finds the computer account by name (the host part of a fully qualified name). Exactly one must match.</summary>
    private static SearchResult Find(DirectorySearcher searcher, string computer)
    {
        var host = computer.Split('.')[0];
        if (host.Length == 0 || host.All(c => char.IsDigit(c))) throw new InvalidOperationException($"'{computer}' is not a computer name, so it cannot be looked up in Active Directory.");
        searcher.Filter = $"(&(objectCategory=computer)(sAMAccountName={ObjectNames.LdapEscape(host)}$))";
        using var results = searcher.FindAll();
        var list = results.Cast<SearchResult>().ToList();
        return list.Count switch
        {
            0 => throw new InvalidOperationException($"{host} was not found in Active Directory."),
            1 => list[0],
            _ => throw new InvalidOperationException($"{host} matches {list.Count} computer accounts in Active Directory."),
        };
    }

    private static long? Long(SearchResult r, string name) => r.Properties[name] is { Count: > 0 } v ? v[0] switch
    {
        long l => l,
        string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) => p,
        _ => null,
    } : null;

    public static Task<LapsStatusInfo> LapsStatusAsync(string computer, CancellationToken ct) => Task.Run(() =>
    {
        using var root = AdDirectory.Root();
        using var searcher = new DirectorySearcher(root) { SearchScope = SearchScope.Subtree };
        searcher.PropertiesToLoad.AddRange([WindowsLaps, LegacyLaps]);
        var r = Find(searcher, computer);
        return LapsStatusInfo.From(Long(r, WindowsLaps), Long(r, LegacyLaps));
    }, ct);

    /// <summary>Sets the expiry to now so the client changes the password at its next policy processing. Returns the flavor that was changed.</summary>
    public static Task<LapsFlavor> LapsRotateAsync(string computer, CancellationToken ct) => Task.Run(() =>
    {
        using var root = AdDirectory.Root();
        using var searcher = new DirectorySearcher(root) { SearchScope = SearchScope.Subtree };
        searcher.PropertiesToLoad.AddRange([WindowsLaps, LegacyLaps, "distinguishedName"]);
        var r = Find(searcher, computer);
        var status = LapsStatusInfo.From(Long(r, WindowsLaps), Long(r, LegacyLaps));
        if (status.Flavor == LapsFlavor.None) throw new InvalidOperationException($"No LAPS configuration was found for {computer}.");
        var attribute = status.Flavor == LapsFlavor.WindowsLaps ? WindowsLaps : LegacyLaps;
        using var entry = r.GetDirectoryEntry();
        // Large integer attributes are written as text.
        entry.Properties[attribute].Value = DateTime.Now.ToFileTime().ToString(CultureInfo.InvariantCulture);
        entry.CommitChanges();
        return status.Flavor;
    }, ct);

    /// <summary>How many BitLocker recovery objects AD holds for the computer. Only the objects are counted, never read.</summary>
    public static Task<int> BitLockerKeyCountAsync(string computer, CancellationToken ct) => Task.Run(() =>
    {
        using var root = AdDirectory.Root();
        using var searcher = new DirectorySearcher(root) { SearchScope = SearchScope.Subtree };
        searcher.PropertiesToLoad.Add("distinguishedName");
        var dn = Find(searcher, computer).Properties["distinguishedName"][0]?.ToString() ?? throw new InvalidOperationException("The computer has no distinguished name.");
        using var computerEntry = new DirectoryEntry("LDAP://" + dn.Replace("/", "\\/", StringComparison.Ordinal));
        using var keys = new DirectorySearcher(computerEntry, "(objectClass=msFVE-RecoveryInformation)", ["distinguishedName"], SearchScope.OneLevel);
        using var found = keys.FindAll();
        return found.Count;
    }, ct);
}
