using System.DirectoryServices;
using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>Reads LAPS expiration attributes for enabled computers from AD. Password attributes are never requested.</summary>
public static class LapsService
{
    private static readonly string[] Props =
        ["name", "distinguishedName", "msLAPS-PasswordExpirationTime", "ms-Mcs-AdmPwdExpirationTime", "pwdLastSet", "operatingSystem", "operatingSystemVersion"];

    public static Task<List<LapsRow>> LoadAsync(string? searchBase, int maxDays, CancellationToken ct) => Task.Run(() =>
    {
        using var root = searchBase is null ? DefaultNamingContext() : new DirectoryEntry("LDAP://" + searchBase);
        using var searcher = new DirectorySearcher(root,
            "(&(objectCategory=computer)(!(userAccountControl:1.2.840.113556.1.4.803:=2)))", Props, SearchScope.Subtree) { PageSize = 1000 };
        var now = DateTime.Now;
        var rows = new List<LapsRow>();
        using var results = searcher.FindAll();
        foreach (SearchResult r in results)
        {
            ct.ThrowIfCancellationRequested();
            long? pwd = Long(r, "pwdLastSet");
            var c = new LapsAdComputer(Str(r, "name") ?? "?", Str(r, "distinguishedName") ?? string.Empty,
                Long(r, "msLAPS-PasswordExpirationTime"), Long(r, "ms-Mcs-AdmPwdExpirationTime"),
                pwd is > 0 ? DateTime.FromFileTime(pwd.Value) : null, Str(r, "operatingSystem"), Str(r, "operatingSystemVersion"));
            rows.Add(LapsDashboard.Classify(c, now, maxDays));
        }
        return rows.OrderBy(x => x.State).ThenBy(x => x.Name).ToList();
    }, ct);

    private static DirectoryEntry DefaultNamingContext()
    {
        using var rootDse = new DirectoryEntry("LDAP://RootDSE");
        var nc = rootDse.Properties["defaultNamingContext"].Value as string ?? throw new InvalidOperationException("No Active Directory domain found for this computer.");
        return new DirectoryEntry("LDAP://" + nc);
    }

    private static string? Str(SearchResult r, string name) => r.Properties[name] is { Count: > 0 } v ? v[0]?.ToString() : null;

    private static long? Long(SearchResult r, string name) => r.Properties[name] is { Count: > 0 } v ? v[0] switch
    {
        long l => l,
        string s when long.TryParse(s, out var p) => p,
        _ => null,
    } : null;
}
