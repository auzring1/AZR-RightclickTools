using System.Windows;
using Azr.Core;

namespace Azr.Desktop.Windows;

/// <summary>Themed message and confirmation dialog. Destructive actions need the target (or the row count) typed back.</summary>
public partial class AzrDialog : Window
{
    private string? _mustType;

    private AzrDialog(Window? owner, string title, string body)
    {
        InitializeComponent();
        if (owner is { IsLoaded: true }) Owner = owner; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Title = title;
        HeaderText.Text = title;
        Body.Text = body;
    }

    public static void Info(Window? owner, string title, string body)
    {
        var d = new AzrDialog(owner, title, body);
        d.CancelButton.Visibility = Visibility.Collapsed;
        d.ShowDialog();
    }

    public static void Error(Window? owner, string body)
    {
        var d = new AzrDialog(owner, "AZR Tools error", body);
        d.Accent.BorderBrush = (System.Windows.Media.Brush)d.FindResource("DangerBrush");
        d.CancelButton.Visibility = Visibility.Collapsed;
        d.ShowDialog();
    }

    /// <summary>Read: no prompt. Change: Yes/No. Destructive: type the device name (one row) or the row count.</summary>
    public static bool ConfirmRisk(Window? owner, string action, Risk risk, int count, string target, string noun = "item")
    {
        if (risk == Risk.Read) return true;
        var what = count > 1 ? $"{count} selected {noun}s" : count == 1 ? $"the selected {noun}" : target;
        var d = new AzrDialog(owner, action, count == 0 ? $"{action} on {target}?" : $"{action} on {what} ({target})?");
        d.OkButton.Content = action;
        if (risk == Risk.Destructive)
        {
            d._mustType = count > 1 ? count.ToString(System.Globalization.CultureInfo.InvariantCulture) : target;
            d.Accent.BorderBrush = (System.Windows.Media.Brush)d.FindResource("DangerBrush");
            d.OkButton.Style = (Style)d.FindResource("DangerButton");
            d.InputLabel.Text = count > 1 ? $"This cannot be undone. Type {d._mustType} to confirm." : $"This cannot be undone. Type {d._mustType} to confirm.";
            d.InputLabel.Visibility = Visibility.Visible;
            d.Input.Visibility = Visibility.Visible;
            d.OkButton.IsEnabled = false;
            d.Loaded += (_, _) => d.Input.Focus();
        }
        return d.ShowDialog() == true;
    }

    private void Input_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        OkButton.IsEnabled = _mustType is null || string.Equals(Input.Text.Trim(), _mustType, StringComparison.OrdinalIgnoreCase);

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
