using System.Reflection;
using System.Windows;
using Azr.Desktop.Pages;
using Azr.Desktop.Services;

namespace Azr.Desktop.Windows;

public sealed record DashboardTile(string Title, string Glyph, string Description, bool Ready, Func<Task<Window?>>? Open)
{
    public string ButtonText => Ready ? "Open" : "Planned";
}

public partial class HomeWindow : Window
{
    public HomeWindow(bool demo = false)
    {
        InitializeComponent();
        VersionText.Text = "Version " + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?");
        Task<Window?> Site(Func<SiteConnection?, Window> create) => SiteWindow(demo, create);
        Tiles.ItemsSource = new DashboardTile[]
        {
            new("LAPS Dashboard", "", "Which computers have a LAPS password in AD, which LAPS flavor, and whether expiry is within policy.", true, () => Task.FromResult<Window?>(LapsPages.CreateWindow(demo: demo))),
            new("BitLocker Compliance", "", "Missing recovery keys, unencrypted or wrongly encrypted devices, by key location.", true, () => Site(ConsoleDashboardPages.BitLocker)),
            new("Software Updates Status", "", "Update deployment compliance by device and by update category.", true, () => Site(ConsoleDashboardPages.UpdateStatus)),
            new("Active Directory Cleanup", "", "Devices only in ConfigMgr, only in AD, or in both, with stale and misplaced objects.", true, () => Site(ConsoleDashboardPages.AdCleanup)),
            new("Content Distribution Monitor", "", "Distribution point health, failed and in-progress content, with redistribute.", true, () => Site(ConsoleDashboardPages.ContentDistribution)),
            new("Hardware and Firmware Audit", "", "Devices by chassis, manufacturer, model, Secure Boot, UEFI and BIOS.", true, () => Site(ConsoleDashboardPages.Hardware)),
        };
    }

    /// <summary>Finds the ConfigMgr site (settings, or asks once) and creates a dashboard window for it.</summary>
    private async Task<Window?> SiteWindow(bool demo, Func<SiteConnection?, Window> create)
    {
        if (demo) return create(null);
        try
        {
            var site = await SiteSettings.ResolveAsync(owner: this);
            return site is null ? null : create(site);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AzrDialog.Error(this, "Cannot connect to the ConfigMgr site: " + ex.Message);
            return null;
        }
    }

    private async void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DashboardTile { Open: { } open } } && await open() is { } window) window.Show();
    }
}
