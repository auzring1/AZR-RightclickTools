using System.DirectoryServices;
using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>User Information: account details and groups from AD, and the account actions that need no password.</summary>
public sealed class UserService(string user)
{
    private readonly string _user = ObjectNames.User(user);

    private DirectoryEntry Find()
    {
        var esc = ObjectNames.LdapEscape(ObjectNames.SamName(_user));
        var filter = _user.Contains('@', StringComparison.Ordinal)
            ? $"(&(objectCategory=person)(objectClass=user)(userPrincipalName={ObjectNames.LdapEscape(_user)}))"
            : $"(&(objectCategory=person)(objectClass=user)(sAMAccountName={esc}))";
        using var root = AdDirectory.Root();
        using var searcher = new DirectorySearcher(root, filter, ["distinguishedName"]) { SizeLimit = 2 };
        using var results = searcher.FindAll();
        if (results.Count == 0) throw new InvalidOperationException($"{_user} was not found in Active Directory.");
        if (results.Count > 1) throw new InvalidOperationException($"{_user} matches more than one account. Use DOMAIN\\name or the UPN.");
        return new DirectoryEntry("LDAP://" + results[0].Properties["distinguishedName"][0]);
    }

    private static string? Str(DirectoryEntry e, string name) => e.Properties[name] is { Count: > 0 } v ? v[0]?.ToString() : null;

    private static long Ticks(DirectoryEntry e, string name) => e.Properties[name] is { Count: > 0 } v ? ToLong(v[0]) : 0;

    // AD returns 64-bit times as an IADsLargeInteger COM object.
    private static long ToLong(object? o) => o switch
    {
        long l => l,
        int i => i,
        null => 0,
        _ => ((long)(int)o.GetType().InvokeMember("HighPart", System.Reflection.BindingFlags.GetProperty, null, o, null)! << 32)
             | (uint)(int)o.GetType().InvokeMember("LowPart", System.Reflection.BindingFlags.GetProperty, null, o, null)!,
    };

    private static DateTime? Time(long ft) => ft is > 0 and < long.MaxValue ? DateTime.FromFileTime(ft) : null;

    public Task<List<InfoRow>> OverviewAsync(CancellationToken ct) => Task.Run(() =>
    {
        using var e = Find();
        var uac = Convert.ToInt32(e.Properties["userAccountControl"].Value ?? 0, System.Globalization.CultureInfo.InvariantCulture);
        var lockout = Ticks(e, "lockoutTime");
        return new List<InfoRow>
        {
            new("Account", "Name", Str(e, "displayName")),
            new("Account", "Sign-in name", Str(e, "sAMAccountName")),
            new("Account", "UPN", Str(e, "userPrincipalName")),
            new("Account", "State", UserAccount.State(uac, lockout)),
            new("Account", "Options", UserAccount.Flags(uac)),
            new("Account", "Distinguished name", Str(e, "distinguishedName")),
            new("Sign-in", "Last logon (replicated)", Time(Ticks(e, "lastLogonTimestamp"))?.ToString("g")),
            new("Sign-in", "Password last set", Time(Ticks(e, "pwdLastSet"))?.ToString("g") ?? "Must change at next logon"),
            new("Sign-in", "Account expires", Time(Ticks(e, "accountExpires"))?.ToString("g") ?? "Never"),
            new("Sign-in", "Locked out since", Time(lockout)?.ToString("g")),
            new("Contact", "Email", Str(e, "mail")),
            new("Contact", "Phone", Str(e, "telephoneNumber")),
            new("Contact", "Title", Str(e, "title")),
            new("Contact", "Department", Str(e, "department")),
            new("Contact", "Manager", Str(e, "manager") is { } m ? DistinguishedNames.Split(m)[0].Replace("CN=", string.Empty, StringComparison.OrdinalIgnoreCase) : null),
        };
    }, ct);

    public Task<List<InfoRow>> GroupsAsync(CancellationToken ct) => Task.Run(() =>
    {
        using var e = Find();
        return e.Properties["memberOf"].Cast<object>().Select(o => o.ToString() ?? string.Empty).Where(s => s.Length > 0)
            .Select(dn => new InfoRow("Member of", DistinguishedNames.Split(dn)[0].Replace("CN=", string.Empty, StringComparison.OrdinalIgnoreCase), dn))
            .OrderBy(r => r.Item, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    public Task UnlockAsync(CancellationToken ct) => Task.Run(() =>
    {
        using var e = Find();
        e.Properties["lockoutTime"].Value = 0;
        e.CommitChanges();
    }, ct);

    public Task SetEnabledAsync(bool enabled, CancellationToken ct) => Task.Run(() =>
    {
        using var e = Find();
        var uac = Convert.ToInt32(e.Properties["userAccountControl"].Value ?? 0, System.Globalization.CultureInfo.InvariantCulture);
        e.Properties["userAccountControl"].Value = UserAccount.WithEnabled(uac, enabled);
        e.CommitChanges();
    }, ct);

    /// <summary>Sets pwdLastSet to 0 so the person must choose a new password at the next sign-in.</summary>
    public Task ForcePasswordChangeAsync(CancellationToken ct) => Task.Run(() =>
    {
        using var e = Find();
        e.Properties["pwdLastSet"].Value = 0;
        e.CommitChanges();
    }, ct);
}
