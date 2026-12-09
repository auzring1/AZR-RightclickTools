using System.Text;
using System.Text.RegularExpressions;

namespace Azr.Core;

// ---------- names and query escaping ----------

public static partial class ObjectNames
{
    [GeneratedRegex(@"^([A-Za-z0-9][A-Za-z0-9._\-]{0,62}\\)?[A-Za-z0-9][A-Za-z0-9._\-$]{0,63}$|^[A-Za-z0-9._%+\-]{1,64}@[A-Za-z0-9.\-]{1,253}$")]
    private static partial Regex UserRx();

    /// <summary>A user as ConfigMgr and AD name one: <c>DOMAIN\sam</c>, <c>sam</c> or a UPN.</summary>
    public static string User(string? v)
    {
        var name = WithoutDisplayName(v);
        return name is not null && UserRx().IsMatch(name) ? name : throw new ArgumentException($"'{v}' is not a valid user name.");
    }

    /// <summary>
    /// The console shows users as <c>DOMAIN\sam (Last, First)</c>; the display name in brackets is not part of the account name.
    /// The brackets are only removed after a space, so a real account name is never cut.
    /// </summary>
    public static string? WithoutDisplayName(string? v)
    {
        var name = v?.Trim();
        if (name is null || !name.EndsWith(')')) return name;
        var open = name.IndexOf(" (", StringComparison.Ordinal);
        return open > 0 ? name[..open].TrimEnd() : name;
    }

    /// <summary>The account name without the domain: <c>CONTOSO\jdoe</c> becomes <c>jdoe</c>. A UPN is returned unchanged.</summary>
    public static string SamName(string user)
    {
        var i = user.IndexOf('\\', StringComparison.Ordinal);
        return i >= 0 ? user[(i + 1)..] : user;
    }

    /// <summary>An application name for a WQL filter. Quotes and control characters are refused.</summary>
    public static string Application(string? v)
    {
        if (string.IsNullOrWhiteSpace(v) || v.Length > 256 || v.Any(char.IsControl)) throw new ArgumentException("Not a valid application name.");
        if (v.IndexOfAny(['\'', '"', '\\']) >= 0) throw new ArgumentException("Application names with quotes or backslashes cannot be looked up from the command line. Open the application from the console instead.");
        return v.Trim();
    }

    /// <summary>A WQL string literal that may contain backslashes (doubled). Quotes are refused.</summary>
    public static string WqlWithBackslashes(string v) =>
        v.IndexOfAny(['\'', '"', '\n', '\r']) < 0 ? "'" + v.Replace("\\", "\\\\", StringComparison.Ordinal) + "'" : throw new ArgumentException($"'{v}' cannot be used in a query.");

    /// <summary>Escapes a value for an LDAP filter (RFC 4515).</summary>
    public static string LdapEscape(string v)
    {
        var sb = new StringBuilder(v.Length);
        foreach (var c in v)
        {
            switch (c)
            {
                case '\\': sb.Append("\\5c"); break;
                case '*': sb.Append("\\2a"); break;
                case '(': sb.Append("\\28"); break;
                case ')': sb.Append("\\29"); break;
                case '\0': sb.Append("\\00"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}

// ---------- users ----------

public sealed record UserDeviceRow(string Device, string Relationship, string Active, DateTime? Since, [property: HiddenColumn] string? ResourceId);

public sealed record UserCollectionRow(string Collection, string Member, int Members, [property: HiddenColumn] string CollectionId);

public static class UserAccount
{
    public const int Disabled = 0x2, PasswordNotRequired = 0x20, NeverExpires = 0x10000, SmartCardRequired = 0x40000;

    public static string State(int userAccountControl, long lockoutTime) =>
        (userAccountControl & Disabled) != 0 ? "Disabled" : lockoutTime > 0 ? "Locked out" : "Enabled";

    public static string Flags(int uac)
    {
        var flags = new List<string>();
        if ((uac & NeverExpires) != 0) flags.Add("Password never expires");
        if ((uac & SmartCardRequired) != 0) flags.Add("Smart card required");
        if ((uac & PasswordNotRequired) != 0) flags.Add("Password not required");
        return flags.Count == 0 ? "None" : string.Join(", ", flags);
    }

    public static int WithEnabled(int uac, bool enabled) => enabled ? uac & ~Disabled : uac | Disabled;

    public static string Relationship(int? types) => types switch
    {
        1 => "Primary device",
        2 => "Primary device (automatic)",
        _ => "Device",
    };
}

// ---------- applications ----------

public sealed record AppDeploymentRow(string Collection, string Purpose, int Targeted, int Compliant, int InProgress, int Errors, int Unknown, double CompliancePercent, DateTime? Deadline);

public static class AppDeployments
{
    public static string Purpose(int? intent) => intent switch { 1 => "Required", 2 => "Available", 3 => "Simulated", _ => "Other" };

    public static AppDeploymentRow Build(string collection, int? intent, int targeted, int ok, int progress, int errors, int unknown, DateTime? deadline)
    {
        var total = Math.Max(targeted, ok + progress + errors + unknown);
        return new(collection, Purpose(intent), total, ok, progress, errors, unknown, total <= 0 ? 0 : Math.Round(100.0 * ok / total, 1), deadline);
    }

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<AppDeploymentRow> rows) =>
    [
        new("Devices by install state",
        [
            new("Installed", rows.Sum(r => r.Compliant), Palette.Green),
            new("In progress", rows.Sum(r => r.InProgress), Palette.Amber),
            new("Error", rows.Sum(r => r.Errors), Palette.Red),
            new("Unknown", rows.Sum(r => r.Unknown), Palette.Slate),
        ]),
        new("Deployment purpose",
        [
            new("Required", rows.Count(r => r.Purpose == "Required"), Palette.Indigo),
            new("Available", rows.Count(r => r.Purpose == "Available"), Palette.Blue),
            new("Other", rows.Count(r => r.Purpose is not ("Required" or "Available")), Palette.Slate),
        ]),
    ];
}

// ---------- distribution point content ----------

public static class DpContent
{
    /// <summary>True when a ServerNALPath belongs to the named DP (short name or FQDN, either way round).</summary>
    public static bool IsServer(string nal, string dp)
    {
        var host = ContentDashboard.ServerName(nal);
        return string.Equals(host, dp, StringComparison.OrdinalIgnoreCase)
            || host.StartsWith(dp + ".", StringComparison.OrdinalIgnoreCase)
            || dp.StartsWith(host + ".", StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<ContentRow> rows) =>
    [
        new("Content on this distribution point",
        [
            new("Installed", rows.Count(r => r.StateCode == 0), Palette.Green),
            new("Pending or updating", rows.Count(r => ContentDashboard.IsPending(r.StateCode)), Palette.Amber),
            new("Failed or retrying", rows.Count(r => ContentDashboard.IsFailed(r.StateCode)), Palette.Red),
        ]),
    ];
}
