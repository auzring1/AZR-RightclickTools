using System.DirectoryServices;
using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>Active Directory reads and the one write the cleanup dashboard needs (disable a computer account).</summary>
public static class AdDirectory
{
    private const int AccountDisabled = 0x2;

    public static DirectoryEntry Root(string? searchBase = null)
    {
        if (searchBase is not null) return new DirectoryEntry("LDAP://" + searchBase);
        using var rootDse = new DirectoryEntry("LDAP://RootDSE");
        var nc = rootDse.Properties["defaultNamingContext"].Value as string ?? throw new InvalidOperationException("No Active Directory domain found for this computer.");
        return new DirectoryEntry("LDAP://" + nc);
    }

    /// <summary>Names of computers that have at least one BitLocker recovery object. Only the object name is read, never the password.</summary>
    public static Task<HashSet<string>> BitLockerKeyHostsAsync(CancellationToken ct) => Task.Run(() =>
    {
        using var root = Root();
        using var searcher = new DirectorySearcher(root, "(objectClass=msFVE-RecoveryInformation)", ["distinguishedName"], SearchScope.Subtree) { PageSize = 1000 };
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var results = searcher.FindAll();
        foreach (SearchResult r in results)
        {
            ct.ThrowIfCancellationRequested();
            if (r.Properties["distinguishedName"] is { Count: > 0 } v && DistinguishedNames.ParentComputerName(v[0]?.ToString()) is { } name) hosts.Add(name);
        }
        return hosts;
    }, ct);

    public static Task<List<AdComputer>> ComputersAsync(CancellationToken ct) => Task.Run(() =>
    {
        using var root = Root();
        using var searcher = new DirectorySearcher(root, "(objectCategory=computer)",
            ["name", "distinguishedName", "userAccountControl", "lastLogonTimestamp", "pwdLastSet", "operatingSystem"], SearchScope.Subtree) { PageSize = 1000 };
        var list = new List<AdComputer>();
        using var results = searcher.FindAll();
        foreach (SearchResult r in results)
        {
            ct.ThrowIfCancellationRequested();
            var uac = Num(r, "userAccountControl") ?? 0;
            list.Add(new(Text(r, "name") ?? "?", (uac & AccountDisabled) == 0, FileTime(Num(r, "lastLogonTimestamp")), FileTime(Num(r, "pwdLastSet")),
                Text(r, "distinguishedName") ?? string.Empty, Text(r, "operatingSystem")));
        }
        return list;
    }, ct);

    /// <summary>Disables one computer account. The DN must be a computer object found by ComputersAsync.</summary>
    public static Task DisableComputerAsync(string distinguishedName, CancellationToken ct) => Task.Run(() =>
    {
        if (string.IsNullOrWhiteSpace(distinguishedName) || distinguishedName.Contains('/') || distinguishedName.Contains('\n'))
            throw new ArgumentException("Not a valid distinguished name.");
        using var entry = new DirectoryEntry("LDAP://" + distinguishedName);
        if (!entry.Properties["objectCategory"].Value?.ToString()?.StartsWith("CN=Computer,", StringComparison.OrdinalIgnoreCase) ?? true)
            throw new InvalidOperationException("That object is not a computer account.");
        var uac = Convert.ToInt32(entry.Properties["userAccountControl"].Value ?? 0, System.Globalization.CultureInfo.InvariantCulture);
        if ((uac & AccountDisabled) != 0) return;
        entry.Properties["userAccountControl"].Value = uac | AccountDisabled;
        entry.CommitChanges();
    }, ct);

    private static string? Text(SearchResult r, string name) => r.Properties[name] is { Count: > 0 } v ? v[0]?.ToString() : null;

    private static long? Num(SearchResult r, string name) => r.Properties[name] is { Count: > 0 } v ? v[0] switch
    {
        long l => l,
        int i => i,
        string s when long.TryParse(s, out var p) => p,
        _ => null,
    } : null;

    private static DateTime? FileTime(long? ft) => ft is > 0 and < long.MaxValue ? DateTime.FromFileTime(ft.Value) : null;
}
