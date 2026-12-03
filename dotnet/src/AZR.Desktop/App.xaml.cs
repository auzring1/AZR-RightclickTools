using System.Windows;
using Azr.Core;
using Azr.Desktop.Pages;
using Azr.Desktop.Windows;

namespace Azr.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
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

        Window window = options.Page switch
        {
            AzrPage.RemoteSoftwareCenter => RemoteSoftwareCenterPages.CreateWindow(options.Computer!, options.Demo),
            AzrPage.Laps => LapsPages.CreateWindow(demo: options.Demo),
            _ => new HomeWindow(options.Demo),
        };
        MainWindow = window;
        window.Show();
    }
}
