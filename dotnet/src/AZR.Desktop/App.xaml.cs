using System.Windows;
using Azr.Core;
using Azr.Desktop.Pages;
using Azr.Desktop.Services;
using Azr.Desktop.Windows;

namespace Azr.Desktop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeManager.Apply(ThemeManager.FromSettings());
        DispatcherUnhandledException += (_, ex) =>
        {
            AzrDialog.Error(null, ex.Exception.Message);
            ex.Handled = true;
        };

        LaunchOptions options;
        try { options = LaunchOptions.Parse(e.Args); }
        catch (ArgumentException ex)
        {
            AzrDialog.Error(null, ex.Message);
            Shutdown(2);
            return;
        }

        if (options.Page == AzrPage.Action)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(await QuickActionRunner.RunAsync(options));
            return;
        }

        SiteConnection? site = null;
        if (LaunchOptions.NeedsSite(options.Page) && !options.Demo)
        {
            try { site = await SiteSettings.ResolveAsync(options.SiteServer, options.SiteCode); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                AzrDialog.Error(null, "Cannot connect to the ConfigMgr site: " + ex.Message);
                Shutdown(3);
                return;
            }
            if (site is null) { Shutdown(0); return; }
        }

        Window window = options.Page switch
        {
            AzrPage.RemoteSoftwareCenter => RemoteSoftwareCenterPages.CreateWindow(options.Computer!, options.Demo),
            AzrPage.Laps => LapsPages.CreateWindow(demo: options.Demo),
            AzrPage.SystemInfo => DevicePages.SystemInfo(options.Computer!, options.Demo),
            AzrPage.ClientInfo => DevicePages.ClientInfo(options.Computer!, options.Demo),
            AzrPage.WindowsSecurity => DevicePages.WindowsSecurity(options.Computer!, options.Demo),
            AzrPage.FileExplorer => new Browser.BrowserWindow(new Browser.FileSource(options.Computer!, options.Demo)),
            AzrPage.Registry => new Browser.BrowserWindow(new Browser.RegistrySource(options.Computer!, options.Demo)),
            AzrPage.EventViewer => EventViewerPages.CreateWindow(options.Computer!, options.Demo),
            AzrPage.BitLocker => ConsoleDashboardPages.BitLocker(site),
            AzrPage.UpdateStatus => ConsoleDashboardPages.UpdateStatus(site),
            AzrPage.AdCleanup => ConsoleDashboardPages.AdCleanup(site),
            AzrPage.ContentDistribution => ConsoleDashboardPages.ContentDistribution(site),
            AzrPage.Hardware => ConsoleDashboardPages.Hardware(site),
            AzrPage.User => ObjectPages.User(options.User!, site, options.Demo),
            AzrPage.Application => ObjectPages.Application(options.Application!, site, options.Demo),
            AzrPage.DistributionPoint => ObjectPages.DistributionPoint(options.DistributionPointName!, site, options.Demo),
            AzrPage.Kiosk => ObjectPages.Kiosk(options.Computer!, options.Demo),
            AzrPage.Workflows => WorkflowPages.CreateWindow(options.Computer, options.Demo),
            AzrPage.BitLockerKey => Secret(DevicePages.BitLockerKey(options.Computer!, options.Demo), options.Demo),
            AzrPage.LapsPassword => Secret(DevicePages.LapsPassword(options.Computer!, options.Demo), options.Demo),
            _ => new HomeWindow(options.Demo),
        };
        MainWindow = window;
        if (options.Section is { } section && window is Shell.ShellWindow shell) shell.Loaded += (_, _) => shell.SelectPage(section);
        if (options.Screenshot is { } shot)
        {
            window.Width = 1280;
            window.Height = 780;
            window.ContentRendered += async (_, _) =>
            {
                await Task.Delay(2500);
                Screenshot.Save((FrameworkElement)window.Content, shot);
                Shutdown(0);
            };
        }
        window.Show();
    }

    private static SecretWindow Secret(SecretWindow w, bool demo)
    {
        if (demo) w.Prefill("Demo: INC0012345");
        return w;
    }
}
