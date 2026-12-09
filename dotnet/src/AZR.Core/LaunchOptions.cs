namespace Azr.Core;

/// <summary>Pages the desktop app can open.</summary>
public enum AzrPage { Home, Laps, RemoteSoftwareCenter, SystemInfo, ClientInfo, WindowsSecurity, BitLockerKey, LapsPassword, FileExplorer, Registry, EventViewer, BitLocker, UpdateStatus, AdCleanup, ContentDistribution, Hardware, User, Application, DistributionPoint, Kiosk, Workflows, Action }

/// <summary>
/// Command line of AZR.exe as written by the console extension XML, e.g.
/// <c>--page rsc --computer PC01 --server SITE01 --namespace root\sms\site_ABC</c>. Every value is validated.
/// <c>--screenshot x.png</c> renders the first window to a PNG and exits (CI and docs).
/// <c>--demo</c> shows sample data with no network access (previews, screenshots, training).
/// </summary>
public sealed record LaunchOptions(AzrPage Page, string? Computer, string? SiteServer, string? SiteCode, bool Demo = false, string? Screenshot = null, string? User = null, string? Application = null, string? DistributionPointName = null, string? Section = null, string? Action = null, string? Collection = null)
{
    public static LaunchOptions Parse(IReadOnlyList<string> args)
    {
        var page = AzrPage.Home;
        string? computer = null, server = null, siteCode = null;
        var demo = false;
        string? shot = null, user = null, app = null, dp = null, section = null, action = null, collection = null;
        for (var i = 0; i < args.Count; i++)
        {
            var key = args[i].TrimStart('-', '/').ToLowerInvariant();
            string Next() => i + 1 < args.Count ? args[++i] : throw new ArgumentException($"Missing value for --{key}");
            switch (key)
            {
                case "page": page = ParsePage(Next()); break;
                case "computer": computer = Validation.ComputerName(Next()); break;
                case "server": server = Validation.ComputerName(Next()); break;
                case "namespace": siteCode = Validation.SiteCodeFromNamespace(Next()); break;
                case "sitecode": siteCode = Validation.SiteCode(Next()); break;
                // user, app and dp may be repeated with different console placeholders; the first one the console filled in wins.
                case "user": { var v = Next(); if (user is null && !IsUnfilled(v)) user = ObjectNames.User(v); break; }
                case "app": { var v = Next(); if (app is null && !IsUnfilled(v)) app = ObjectNames.Application(v); break; }
                case "dp": { var v = Next(); if (dp is null && !IsUnfilled(v)) dp = Validation.ComputerName(v); break; }
                // The collection whose members an action runs on (--page action only).
                case "collection": { var v = Next(); if (IsUnfilled(v)) throw new ArgumentException("The console did not pass the collection ID (the placeholder was not replaced)."); collection = Validation.CollectionId(v); break; }
                case "demo": demo = true; break;
                // Opens the named page of the window (for example "Steps"), mostly for screenshots and docs.
                case "section": section = Next(); if (section.Length > 40 || section.Any(char.IsControl)) throw new ArgumentException("Invalid --section"); break;
                // The quick action to run for --page action (see QuickActions); unknown names are refused.
                case "action": { var v = Next(); action = QuickActions.Find(v)?.Id ?? throw new ArgumentException($"Unknown action '{v}'"); break; }
                case "screenshot":
                    shot = Next();
                    if (!shot.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("--screenshot needs a .png path");
                    break;
                default: throw new ArgumentException($"Unknown argument '{args[i]}'");
            }
        }
        if (NeedsComputer(page) && computer is null) throw new ArgumentException("--computer is required for this page.");
        if (page == AzrPage.Action)
        {
            var quick = action is null ? throw new ArgumentException("--action is required for --page action.") : QuickActions.Find(action)!;
            var given = new[] { computer, collection, user, dp }.Count(v => v is not null);
            if (given == 0) throw new ArgumentException("--computer, --collection, --user or --dp is required for --page action.");
            if (given > 1) throw new ArgumentException("Give one of --computer, --collection, --user or --dp, not several.");
            if (collection is not null && !quick.RunsOnCollections) throw new ArgumentException($"{quick.Title} does not run on a collection.");
            if (computer is not null && !quick.RunsOnDevices) throw new ArgumentException($"{quick.Title} does not run on a single device.");
            if (user is not null && !quick.RunsOnUsers) throw new ArgumentException($"{quick.Title} does not run on a user.");
            if (dp is not null && !quick.RunsOnDistributionPoints) throw new ArgumentException($"{quick.Title} does not run on a distribution point.");
        }
        if (page == AzrPage.User && user is null) throw new ArgumentException(Missing("--user", "user"));
        if (page == AzrPage.Application && app is null) throw new ArgumentException(Missing("--app", "application"));
        if (page == AzrPage.DistributionPoint && dp is null) throw new ArgumentException(Missing("--dp", "distribution point"));
        return new LaunchOptions(page, computer, server, siteCode, demo, shot, user, app, dp, section, action, collection);
    }

    /// <summary>True for a console placeholder the console did not replace, such as <c>##SUB:Name##</c>.</summary>
    public static bool IsUnfilled(string value) => value.Contains("##SUB:", StringComparison.Ordinal);

    private static string Missing(string option, string what) =>
        $"{option} is required for this page. When this was started from the console, the console did not pass the {what} (the placeholder names for this node are unconfirmed); open it with {option} instead.";

    /// <summary>Pages that act on one device and need --computer.</summary>
    public static bool NeedsComputer(AzrPage page) => page is not (AzrPage.Action or AzrPage.Home or AzrPage.Laps or AzrPage.Workflows or AzrPage.BitLocker or AzrPage.UpdateStatus or AzrPage.AdCleanup or AzrPage.ContentDistribution or AzrPage.Hardware or AzrPage.User or AzrPage.Application or AzrPage.DistributionPoint);

    /// <summary>Console dashboards read from the ConfigMgr site (--server, or SiteServer in settings.json).</summary>
    public static bool NeedsSite(AzrPage page) => page is AzrPage.BitLocker or AzrPage.UpdateStatus or AzrPage.AdCleanup or AzrPage.ContentDistribution or AzrPage.Hardware or AzrPage.User or AzrPage.Application or AzrPage.DistributionPoint;

    /// <summary>True when this launch reads from the ConfigMgr site: a dashboard, an action on a collection, or an action that uses the SMS Provider.</summary>
    public bool SiteNeeded => NeedsSite(Page) || (Page == AzrPage.Action && (Collection is not null || QuickActions.Find(Action ?? string.Empty)?.NeedsSite == true));

    public static AzrPage ParsePage(string value) => value.ToLowerInvariant() switch
    {
        "home" or "welcome" => AzrPage.Home,
        "laps" => AzrPage.Laps,
        "rsc" or "remotesoftwarecenter" => AzrPage.RemoteSoftwareCenter,
        "sysinfo" or "systeminfo" => AzrPage.SystemInfo,
        "client" or "clientinfo" => AzrPage.ClientInfo,
        "security" or "windowssecurity" => AzrPage.WindowsSecurity,
        "bitlocker-key" => AzrPage.BitLockerKey,
        "laps-password" => AzrPage.LapsPassword,
        "files" or "fileexplorer" => AzrPage.FileExplorer,
        "registry" => AzrPage.Registry,
        "events" or "eventviewer" => AzrPage.EventViewer,
        "bitlocker" => AzrPage.BitLocker,
        "updates" or "updatestatus" => AzrPage.UpdateStatus,
        "adcleanup" => AzrPage.AdCleanup,
        "content" or "contentdistribution" => AzrPage.ContentDistribution,
        "hardware" => AzrPage.Hardware,
        "user" => AzrPage.User,
        "app" or "application" => AzrPage.Application,
        "dp" or "distributionpoint" => AzrPage.DistributionPoint,
        "kiosk" => AzrPage.Kiosk,
        "workflows" or "workflow" => AzrPage.Workflows,
        "action" => AzrPage.Action,
        _ => throw new ArgumentException($"Unknown page '{value}'"),
    };
}
