using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using Azr.Core;
using Azr.Desktop.Pages;
using Azr.Desktop.Services;
using AzrThemeMode = Azr.Desktop.ThemeMode;

namespace Azr.Desktop.Windows;

public sealed record DashboardTile(string Title, string Glyph, string Description, bool Ready, Func<Task<Window?>>? Open)
{
    public string ButtonText => Ready ? "Open" : "Planned";
}

public partial class HomeWindow : Window
{
    private readonly bool _demo;
    private readonly InstallInfo _install;
    private string? _savedServer, _savedCode;

    private void ShowInstallRows() => InstallRows.ItemsSource = _install.Rows(_savedServer, _savedCode);

    public HomeWindow(bool demo = false)
    {
        InitializeComponent();
        _demo = demo;
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";
        VersionText.Text = "Version " + version;
        _install = demo
            ? new InstallInfo(version, @"C:\Program Files\AZR-RightClickTools", @"C:\Program Files\Microsoft Endpoint Manager\AdminConsole", 2, true)
            : InstallInfo.Detect(version, AppContext.BaseDirectory);
        ThemeBox.ItemsSource = Enum.GetNames<AzrThemeMode>();
        ThemeBox.SelectedItem = (demo ? AzrThemeMode.Auto : ThemeManager.FromSettings()).ToString();
        (_savedServer, _savedCode) = demo ? ("SITE01", "ABC") : SiteSettings.Load();
        ServerBox.Text = _savedServer ?? string.Empty;
        CodeBox.Text = _savedCode ?? string.Empty;
        ShowInstallRows();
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

    /// <summary>Checks what the person typed, then writes it to the per-user settings file (the same one the dashboards read).</summary>
    private bool TrySave()
    {
        try
        {
            var server = ServerBox.Text.Trim();
            var code = CodeBox.Text.Trim();
            if (server.Length > 0) server = Validation.ComputerName(server);
            if (code.Length > 0) code = Validation.SiteCode(code);
            if (_demo) { SettingsStatus.Text = "Demo mode: nothing is saved."; return false; }
            SettingsFile.Merge(ThemeManager.SettingsPaths().First(), [new("SiteServer", server), new("SiteCode", code), new("Theme", ThemeBox.SelectedItem as string)]);
            _savedServer = server.Length > 0 ? server : null;
            _savedCode = code.Length > 0 ? code : null;
            if (Enum.TryParse<AzrThemeMode>(ThemeBox.SelectedItem as string, out var mode)) ThemeManager.Apply(mode);
            ShowInstallRows();
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            SettingsStatus.Text = ex.Message;
            return false;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (TrySave()) SettingsStatus.Text = "Saved. Dashboards use these settings the next time they open.";
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        if (_demo) { SettingsStatus.Text = "Demo mode: no connection is made."; return; }
        if (ServerBox.Text.Trim().Length == 0) { SettingsStatus.Text = "Enter the site server first."; return; }
        if (!TrySave()) return;
        TestButton.IsEnabled = false;
        SettingsStatus.Text = "Connecting...";
        try
        {
            var site = await SiteSettings.ResolveAsync(owner: this);
            SettingsStatus.Text = site is null ? "Cancelled." : $"Connected: SMS Provider {site.Server}, site {site.SiteCode}.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            SettingsStatus.Text = "Cannot connect: " + ex.Message;
        }
        finally { TestButton.IsEnabled = true; }
    }

    private void Link_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Hyperlink { Tag: string url } && url.StartsWith("https://github.com/auzring1/", StringComparison.Ordinal))
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { AzrDialog.Error(this, "Cannot open the browser: " + ex.Message); }
        }
    }
}
