using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using Azr.Core;

namespace Azr.Desktop.Windows;

/// <summary>
/// Shows BitLocker recovery keys or LAPS passwords for one device. Asks for a reason first, audits the access
/// (never the value), masks values until revealed and clears copied values from the clipboard after 30 seconds.
/// </summary>
public partial class SecretWindow : Window
{
    public sealed class Entry(SecretItem item) : INotifyPropertyChanged
    {
        private bool _shown;
        internal SecretItem Item { get; } = item;
        public string Title => Item.Source;
        public string Detail => string.Join("   |   ", new[]
        {
            Item.Label,
            Item.Created is { } c ? $"Set {c:g}" : null,
            Item.Expires is { } e ? $"Expires {e:g}" : null,
        }.Where(s => s is not null));
        public string Display => _shown ? Item.Value : new string('•', Math.Min(Item.Value.Length, 24));
        public string RevealText => _shown ? "Hide" : "Reveal";
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Toggle() { _shown = !_shown; Raise(nameof(Display)); Raise(nameof(RevealText)); }
        private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    private readonly string _computer;
    private readonly string _action;
    private readonly Func<CancellationToken, Task<List<SecretItem>>> _load;
    private readonly CancellationTokenSource _cts = new();
    private DispatcherTimer? _clipTimer;

    public SecretWindow(string title, string computer, string action, Func<CancellationToken, Task<List<SecretItem>>> load)
    {
        InitializeComponent();
        Title = $"{title} - {computer}";
        HeaderTitle.Text = Title;
        HeaderSub.Text = "Sensitive. Do not paste into tickets or chat.";
        _computer = computer;
        _action = action;
        _load = load;
        Loaded += (_, _) => ReasonBox.Focus();
        Closed += (_, _) =>
        {
            _cts.Cancel();
            ClearClipboardIfOurs();
            Items.ItemsSource = null;
        };
    }

    /// <summary>Opens straight to the results with the given reason (used for --demo screenshots).</summary>
    public void Prefill(string reason)
    {
        ReasonBox.Text = reason;
        Loaded += (_, _) => Fetch_Click(this, new RoutedEventArgs());
    }

    private void ReasonBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => FetchButton.IsEnabled = ReasonBox.Text.Trim().Length >= 3;

    private async void Fetch_Click(object sender, RoutedEventArgs e)
    {
        var reason = ReasonBox.Text.Trim();
        if (reason.Length < 3) return;
        ReasonPanel.Visibility = Visibility.Collapsed;
        Overlay.Visibility = Visibility.Visible;
        List<SecretItem> items;
        try { items = await _load(_cts.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            WriteAudit(Outcome.Failure, $"reason: {reason}; {ex.Message}");
            Overlay.Visibility = Visibility.Collapsed;
            AzrDialog.Error(this, ex.Message);
            Close();
            return;
        }
        WriteAudit(Outcome.Success, $"reason: {reason}; {items.Count} item(s) from {string.Join(", ", items.Select(i => i.Source).Distinct())}");
        Overlay.Visibility = Visibility.Collapsed;
        if (items.Count == 0)
        {
            AzrDialog.Info(this, Title, $"Nothing was found for {_computer}.");
            Close();
            return;
        }
        Items.ItemsSource = items.Select(i => new Entry(i)).ToList();
        ResultPanel.Visibility = Visibility.Visible;
    }

    private void WriteAudit(Outcome outcome, string message)
    {
        var err = Audit.Write(Audit.Create(_action, [_computer], Risk.Secret, outcome, message));
        if (err is not null) StatusText.Text = $"Audit log could not be written: {err}";
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Entry entry }) entry.Toggle();
    }

    private string? _copied;

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: Entry entry }) return;
        Clipboard.SetText(entry.Item.Value);
        _copied = entry.Item.Value;
        StatusText.Text = "Copied. The clipboard is cleared in 30 seconds.";
        _clipTimer?.Stop();
        _clipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clipTimer.Tick += (_, _) => { _clipTimer.Stop(); ClearClipboardIfOurs(); StatusText.Text = "Clipboard cleared."; };
        _clipTimer.Start();
    }

    private void ClearClipboardIfOurs()
    {
        try { if (_copied is not null && Clipboard.ContainsText() && Clipboard.GetText() == _copied) Clipboard.Clear(); }
        catch (System.Runtime.InteropServices.ExternalException) { /* clipboard busy; nothing else to do */ }
        _copied = null;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
