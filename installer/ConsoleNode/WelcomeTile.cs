// The AZR Tools welcome page that the console shows under Assets and Compliance > AZR Tools (experimental node).
// The console's HomePageView only accepts tile controls that derive from its HomepageTileControlBase (AdminUI.ViewCommon.dll); a plain
// UserControl made it throw a NullReferenceException and close the console (SmsAdminUI.log, 2026-12-10). The rest is plain WPF.
// The setup compiles this with csc.exe (C# 5, so no newer syntax here) against the console's own AdminUI.ViewCommon.dll into
// <console>\bin\AZRNode.dll; tools\New-AZRConsoleNode.ps1 does that.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.ConfigurationManagement.AdminConsole.Views.Common;

namespace AZR.ConsoleNode
{
    public class WelcomeTile : HomepageTileControlBase
    {
        private const string Indigo = "#1E1B4B";
        private const string Dark = "#0B0A1F";
        private const string Accent = "#6D28D9";
        private const string Amber = "#FBBF24";

        private readonly Dictionary<string, string> _install = new Dictionary<string, string>();

        public WelcomeTile()
        {
            ReadInstallInfo();
            Content = Build();
        }

        private static Brush Hex(string color)
        {
            return (Brush)new BrushConverter().ConvertFromString(color);
        }

        // %ProgramData%\AZR-RightClickTools\install.txt, written by the setup: InstallDir=..., ConsoleDir=..., Version=...
        private void ReadInstallInfo()
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AZR-RightClickTools", "install.txt");
                if (!File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) _install[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private string AppPath()
        {
            string dir;
            if (!_install.TryGetValue("InstallDir", out dir) || dir.Length == 0) return null;
            string exe = Path.Combine(Path.Combine(dir, "App"), "AZR.exe");
            return File.Exists(exe) ? exe : null;
        }

        private static TextBlock Text(string text, double size, FontWeight weight, string color)
        {
            return new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = Hex(color), TextWrapping = TextWrapping.Wrap };
        }

        private UIElement Build()
        {
            var root = new DockPanel { Background = Hex("#F5F4FB") };

            var header = new Border { Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(Dark), (Color)ColorConverter.ConvertFromString(Indigo), 0), Padding = new Thickness(28, 22, 28, 22) };
            var headerText = new StackPanel();
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(new TextBlock { Text = "AZR", FontSize = 30, FontWeight = FontWeights.Bold, Foreground = Hex(Amber) });
            title.Children.Add(new TextBlock { Text = "  Tools", FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            headerText.Children.Add(title);
            headerText.Children.Add(Text("Right-click tools, dashboards and remote management for Configuration Manager", 13, FontWeights.Normal, "#C4C0F0"));
            header.Child = headerText;
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var grid = new Grid { Margin = new Thickness(28, 22, 28, 22) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });

            string exe = AppPath();

            var left = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
            left.Children.Add(Text("Welcome to AZR Tools", 22, FontWeights.SemiBold, "#17153B"));
            var intro = Text("Right-click a device, a device collection, a user, an application or a distribution point in the console and open AZR Tools. The dashboards open from here too.", 13, FontWeights.Normal, "#5B5880");
            intro.Margin = new Thickness(0, 4, 0, 18);
            left.Children.Add(intro);
            left.Children.Add(Text("Getting started", 18, FontWeights.SemiBold, "#17153B"));
            var cards = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            cards.Children.Add(Card(exe, "LAPS Dashboard", "Which computers have a LAPS password in AD, and whether the expiry is within policy.", "laps"));
            cards.Children.Add(Card(exe, "BitLocker Compliance", "Missing recovery keys, unencrypted or wrongly encrypted devices.", "bitlocker"));
            cards.Children.Add(Card(exe, "Software Updates Status", "Update deployment compliance by device and by update category.", "updates"));
            cards.Children.Add(Card(exe, "Active Directory Cleanup", "Devices only in ConfigMgr, only in AD, or in both, with stale objects.", "adcleanup"));
            cards.Children.Add(Card(exe, "Content Distribution", "Distribution point health and failed content, with redistribute.", "content"));
            cards.Children.Add(Card(exe, "Hardware and Firmware Audit", "Devices by manufacturer, model, chassis, BIOS and Secure Boot.", "hardware"));
            cards.Children.Add(Card(exe, "Workflow Automation", "Build and run multi-step workflows on devices, with a dry run.", "workflows"));
            left.Children.Add(cards);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var right = new StackPanel();
            right.Children.Add(Text("Installation information", 18, FontWeights.SemiBold, "#17153B"));
            var info = new StackPanel();
            AddInfo(info, "Version", Value("Version"));
            AddInfo(info, "Install folder", Value("InstallDir"));
            AddInfo(info, "ConfigMgr console", Value("ConsoleDir"));
            AddInfo(info, "AZR.exe", exe ?? "Not found, run the setup again");
            right.Children.Add(Boxed(info));
            right.Children.Add(Text("Settings", 18, FontWeights.SemiBold, "#17153B"));
            var settings = new StackPanel();
            var note = Text("Site server, site code and theme are set on the AZR Tools home page.", 13, FontWeights.Normal, "#5B5880");
            note.Margin = new Thickness(0, 0, 0, 10);
            settings.Children.Add(note);
            settings.Children.Add(OpenButton(exe, "Configure AZR Tools", "home"));
            right.Children.Add(Boxed(settings));
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);

            scroll.Content = grid;
            root.Children.Add(scroll);
            return root;
        }

        private string Value(string key)
        {
            string value;
            return _install.TryGetValue(key, out value) && value.Length > 0 ? value : "Unknown";
        }

        private static Border Boxed(UIElement content)
        {
            return new Border
            {
                Background = Brushes.White, BorderBrush = Hex("#DDDAF2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 10, 0, 22), Child = content
            };
        }

        private static void AddInfo(Panel parent, string label, string value)
        {
            parent.Children.Add(Text(label, 12, FontWeights.Normal, "#5B5880"));
            var v = Text(value, 13, FontWeights.Normal, "#17153B");
            v.Margin = new Thickness(0, 0, 0, 8);
            parent.Children.Add(v);
        }

        private UIElement Card(string exe, string title, string description, string page)
        {
            var body = new StackPanel();
            body.Children.Add(Text(title, 16, FontWeights.SemiBold, "#17153B"));
            var d = Text(description, 13, FontWeights.Normal, "#5B5880");
            d.Margin = new Thickness(0, 8, 0, 12);
            body.Children.Add(d);
            body.Children.Add(OpenButton(exe, "Open", page));
            var card = Boxed(body);
            card.Width = 260;
            card.Margin = new Thickness(0, 0, 14, 14);
            return card;
        }

        private UIElement OpenButton(string exe, string text, string page)
        {
            var button = new Button
            {
                Content = text, Padding = new Thickness(18, 7, 18, 7), HorizontalAlignment = HorizontalAlignment.Left, Foreground = Brushes.White,
                Background = Hex(Accent), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, IsEnabled = exe != null
            };
            button.Click += delegate { Launch(exe, page); };
            return button;
        }

        private static void Launch(string exe, string page)
        {
            try
            {
                var start = new ProcessStartInfo(exe, "--page " + page) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) };
                Process.Start(start);
            }
            catch (Exception ex)
            {
                MessageBox.Show("AZR Tools could not be started: " + ex.Message, "AZR Tools", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
