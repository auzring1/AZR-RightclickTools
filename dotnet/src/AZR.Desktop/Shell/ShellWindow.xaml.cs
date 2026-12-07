using System.Collections;
using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Azr.Core;
using Azr.Desktop.Controls;
using Azr.Desktop.Windows;
using Microsoft.Win32;

namespace Azr.Desktop.Shell;

/// <summary>
/// The AZR window: header band, left navigation of pages, search and action toolbar, optional charts, data grid and
/// status footer. Pages load asynchronously the first time they are shown and on Refresh.
/// </summary>
public partial class ShellWindow : Window
{
    private sealed class PageState(PageDefinition def)
    {
        public PageDefinition Def { get; } = def;
        public IList? Rows { get; set; }
        public ICollectionView? View { get; set; }
        public CancellationTokenSource? Cts { get; set; }
        public string? Error { get; set; }
    }

    private readonly List<PageState> _pages;
    private readonly IReadOnlyList<string> _targets;
    private readonly List<string> _errors = [];
    private PageState? _current;

    public ShellWindow(string title, string subtitle, IReadOnlyList<PageDefinition> pages, IReadOnlyList<string>? targets = null)
    {
        InitializeComponent();
        Title = title;
        HeaderTitle.Text = title;
        HeaderSub.Text = subtitle;
        _targets = targets ?? [];
        _pages = pages.Select(p => new PageState(p)).ToList();
        Nav.ItemsSource = pages;
        if (pages.Count < 2) NavHost.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => Nav.SelectedIndex = 0;
        Closed += (_, _) => { foreach (var p in _pages) p.Cts?.Cancel(); };
    }

    /// <summary>Shows the page with this title (ignoring case), if there is one.</summary>
    public bool SelectPage(string title)
    {
        var at = _pages.FindIndex(p => p.Def.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
        if (at < 0) return false;
        Nav.SelectedIndex = at;
        return true;
    }

    public void AddHeaderButton(UIElement element) => HeaderRight.Children.Add(element);

    /// <summary>Adds a control (for example a filter) to the bar under the toolbar.</summary>
    public void AddFilter(UIElement element)
    {
        FilterBar.Children.Add(element);
        FilterBar.Visibility = Visibility.Visible;
    }

    /// <summary>Reloads the page that is showing (for example after a filter changed).</summary>
    public async Task ReloadCurrentAsync()
    {
        foreach (var p in _pages.Where(p => p != _current)) p.Rows = null;
        if (_current is not null) await LoadAsync(_current);
    }

    /// <summary>Raised on a double-click on a row; pages can use it to open the row.</summary>
    public event Action<PageDefinition, object>? RowOpened;

    private void Grid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_current is not null && Grid.SelectedItem is { } row && e.OriginalSource is FrameworkElement { DataContext: not null }) RowOpened?.Invoke(_current.Def, row);
    }

    private async void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedIndex < 0) return;
        _current = _pages[Nav.SelectedIndex];
        SearchBox.Text = string.Empty;
        BuildActionBar();
        if (_current.Rows is null) await LoadAsync(_current);
        else ShowPage(_current);
    }

    private async Task LoadAsync(PageState page)
    {
        page.Cts?.Cancel();
        page.Cts = new CancellationTokenSource();
        var token = page.Cts.Token;
        if (page == _current)
        {
            Overlay.Visibility = Visibility.Visible;
            OverlayText.Text = $"Loading {page.Def.Title}...";
            EmptyText.Visibility = Visibility.Collapsed;
        }
        try
        {
            page.Rows = await page.Def.Load(token);
            page.Error = null;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            page.Rows = Array.Empty<object>();
            page.Error = ex.Message;
            AddError($"{page.Def.Title}: {ex.Message}");
        }
        page.View = CollectionViewSource.GetDefaultView(page.Rows);
        if (page == _current) ShowPage(page);
    }

    private void ShowPage(PageState page)
    {
        Overlay.Visibility = Visibility.Collapsed;
        Grid.ItemsSource = page.View;
        if (page.View is not null) page.View.Filter = o => Tabular.Matches(o, SearchBox.Text);
        ChartHost.Children.Clear();
        if (page.Def.Charts is not null && page.Rows is { Count: > 0 })
            foreach (var spec in page.Def.Charts(page.Rows)) ChartHost.Children.Add(new PieChart(spec));
        ChartScroller.Visibility = ChartHost.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsHost.Visibility = page.Def.Details is null ? Visibility.Collapsed : Visibility.Visible;
        DetailsText.Text = "Select a row to see its details.";
        var count = page.Rows?.Count ?? 0;
        EmptyText.Text = page.Error is not null ? $"Could not load {page.Def.Title}.\n{page.Error}" : page.Def.EmptyText ?? "Nothing to show.";
        EmptyText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = page.Error is null ? $"{page.Def.Title}: {count:N0} item(s)" : $"{page.Def.Title}: failed to load";
        UpdateActionState();
    }

    private void BuildActionBar()
    {
        ActionBar.Children.Clear();
        if (_current?.Def.Actions is not { } actions) return;
        foreach (var a in actions)
        {
            var b = new Button { Content = a.Label, Margin = new Thickness(0, 0, 8, 0), Tag = a };
            b.Style = (Style)FindResource(a.Risk == Risk.Destructive ? "DangerButton" : "PrimaryButton");
            b.Click += Action_Click;
            ActionBar.Children.Add(b);
        }
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        foreach (var b in ActionBar.Children.OfType<Button>())
            b.IsEnabled = b.Tag is RowAction a && (!a.NeedsSelection || Grid.SelectedItems.Count > 0);
    }

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateActionState();
        if (_current?.Def.Details is { } details)
            DetailsText.Text = Grid.SelectedItem is { } row ? details(row) : "Select a row to see its details.";
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RowAction action } || _current is null) return;
        // Device-wide actions (NeedsSelection false) run once, whatever happens to be selected in the grid.
        var rows = action.NeedsSelection ? Grid.SelectedItems.Cast<object>().ToList() : [];
        if (action.NeedsSelection && rows.Count == 0) return;
        var target = _targets.FirstOrDefault() ?? "target";
        if (!action.Confirms && !AzrDialog.ConfirmRisk(this, action.Label, action.Risk, rows.Count, target))
        {
            WriteAudit(action, Outcome.Cancelled, null);
            StatusText.Text = "Cancelled.";
            return;
        }
        var failures = 0;
        var cancelled = false;
        Overlay.Visibility = Visibility.Visible;
        OverlayText.Text = $"{action.Label}...";
        foreach (var row in rows.DefaultIfEmpty(null!))
        {
            try { await action.Run(row, CancellationToken.None); }
            catch (OperationCanceledException) { cancelled = true; break; }
            catch (Exception ex) { failures++; AddError($"{action.Label}: {ex.Message}"); }
        }
        Overlay.Visibility = Visibility.Collapsed;
        if (cancelled && failures == 0)
        {
            WriteAudit(action, Outcome.Cancelled, null);
            StatusText.Text = "Cancelled.";
            await ReloadCurrentAsync();
            return;
        }
        var outcome = failures == 0 ? Outcome.Success : failures < Math.Max(rows.Count, 1) ? Outcome.Partial : Outcome.Failure;
        WriteAudit(action, outcome, failures > 0 ? $"{failures} of {rows.Count} failed" : null);
        StatusText.Text = failures == 0 ? $"{action.Label}: requested for {rows.Count} item(s)." : $"{action.Label}: {failures} of {rows.Count} failed. See errors.";
        // An action can change what the other pages show, so they load again the next time they are opened.
        await ReloadCurrentAsync();
    }

    private void WriteAudit(RowAction action, Outcome outcome, string? message)
    {
        var err = Audit.Write(Audit.Create($"{Title}: {action.Label}", _targets, action.Risk, outcome, message));
        if (err is not null) AddError($"Audit log: {err}");
    }

    private void AddError(string message)
    {
        _errors.Add($"{DateTime.Now:T}  {message}");
        ErrorButton.Content = _errors.Count == 1 ? "1 error" : $"{_errors.Count} errors";
        ErrorButton.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
    }

    private void ErrorButton_Click(object sender, RoutedEventArgs e) =>
        AzrDialog.Info(this, "Errors", _errors.Count == 0 ? "No errors." : string.Join(Environment.NewLine, _errors));

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _current?.View?.Refresh();
        if (_current?.Rows is { } rows && _current.View is { } view)
            StatusText.Text = $"{_current.Def.Title}: {view.Cast<object>().Count():N0} of {rows.Count:N0} item(s)";
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_current is not null) await LoadAsync(_current);
    }

    private List<object> VisibleRows() => _current?.View?.Cast<object>().ToList() ?? [];

    private void Csv_Click(object sender, RoutedEventArgs e)
    {
        var rows = VisibleRows();
        if (rows.Count == 0) { StatusText.Text = "Nothing to export."; return; }
        var safeTitle = string.Concat($"{Title}-{_current!.Def.Title}".Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '_'));
        var dlg = new SaveFileDialog { Filter = "CSV file (*.csv)|*.csv", FileName = $"{safeTitle}.csv" };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName, Tabular.ToCsv(rows), new UTF8Encoding(true));
        StatusText.Text = $"Saved {rows.Count:N0} row(s) to {dlg.FileName}";
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        var rows = Grid.SelectedItems.Count > 0 ? Grid.SelectedItems.Cast<object>().ToList() : VisibleRows();
        if (rows.Count == 0) return;
        Clipboard.SetText(Tabular.ToTsv(rows));
        StatusText.Text = $"Copied {rows.Count:N0} row(s).";
    }

    private void Grid_AutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.PropertyDescriptor is PropertyDescriptor pd && pd.Attributes[typeof(HiddenColumnAttribute)] is not null) { e.Cancel = true; return; }
        e.Column.Header = Tabular.Header(e.PropertyName);
        if (e.Column is DataGridTextColumn text && (e.PropertyType == typeof(DateTime) || e.PropertyType == typeof(DateTime?)))
            text.Binding = new Binding(e.PropertyName) { StringFormat = "g", ConverterCulture = System.Globalization.CultureInfo.CurrentCulture };
    }
}
