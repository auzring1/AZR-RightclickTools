using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Azr.Desktop;

public enum ThemeMode { Auto, Light, Dark }

/// <summary>Swaps the palette dictionary (Light.xaml / Dark.xaml). Auto follows the Windows app mode.</summary>
public static class ThemeManager
{
    public static ThemeMode Current { get; private set; } = ThemeMode.Light;

    /// <summary>Reads "Theme" from the same settings files as the PowerShell module (machine file wins).</summary>
    public static ThemeMode FromSettings()
    {
        var mode = ThemeMode.Auto;
        foreach (var path in SettingsPaths())
        {
            try
            {
                if (!File.Exists(path)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("Theme", out var t) && Enum.TryParse<ThemeMode>(t.GetString(), true, out var m)) mode = m;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { /* invalid settings are ignored, as in the module */ }
        }
        return mode;
    }

    internal static IEnumerable<string> SettingsPaths()
    {
        yield return Environment.GetEnvironmentVariable("AZR_SETTINGS_USER")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AZR-RightClickTools", "settings.json");
        yield return Environment.GetEnvironmentVariable("AZR_SETTINGS_MACHINE")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AZR-RightClickTools", "settings.json");
    }

    public static void Apply(ThemeMode mode)
    {
        if (mode == ThemeMode.Auto) mode = WindowsUsesDarkApps() ? ThemeMode.Dark : ThemeMode.Light;
        Current = mode;
        var dicts = Application.Current.Resources.MergedDictionaries;
        var uri = new Uri($"Themes/{mode}.xaml", UriKind.Relative);
        dicts[0] = new ResourceDictionary { Source = uri };
    }

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
    }
}
