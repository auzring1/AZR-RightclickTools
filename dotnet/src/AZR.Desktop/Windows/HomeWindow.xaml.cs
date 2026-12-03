using System.Reflection;
using System.Windows;
using Azr.Desktop.Pages;

namespace Azr.Desktop.Windows;

public sealed record DashboardTile(string Title, string Glyph, string Description, bool Ready, Func<Window>? Open)
{
    public string ButtonText => Ready ? "Open" : "Planned";
}

public partial class HomeWindow : Window
{
    public HomeWindow(bool demo = false)
    {
        InitializeComponent();
        VersionText.Text = "Version " + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?");
        Tiles.ItemsSource = new DashboardTile[]
        {
            new("LAPS Dashboard", "", "Which computers have a LAPS password in AD, which LAPS flavor, and whether expiry is within policy.", true, () => LapsPages.CreateWindow(demo: demo)),
            new("BitLocker Compliance", "", "Missing recovery keys, unencrypted or wrongly encrypted devices, by key location.", false, null),
            new("Software Updates Status", "", "Update deployment compliance by device and by update category.", false, null),
            new("Active Directory Cleanup", "", "Devices only in ConfigMgr, only in AD, or in both, with stale and misplaced objects.", false, null),
            new("Content Distribution Monitor", "", "Distribution point health, failed and in-progress content, with redistribute.", false, null),
            new("Hardware and Firmware Audit", "", "Devices by chassis, manufacturer, model, Secure Boot, UEFI and BIOS.", false, null),
        };
    }

    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DashboardTile { Open: { } open } }) open().Show();
    }
}
