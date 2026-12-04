using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Azr.Core;
using Azr.Desktop.Windows;

namespace Azr.Desktop.Browser;

/// <summary>
/// Explorer-style window for hierarchical remote data: places on the left, an address bar with back and up,
/// a searchable grid, and actions that are confirmed by risk and audited.
/// </summary>
public partial class BrowserWindow : Window
{
    private readonly IBrowserSource _source;
    private readonly Stack<string> _history = new();
    private readonly List<string> _errors = [];
    private CancellationTokenSource? _cts;
    private ICollectionView? _view;
    private string _path;
    private bool _placesLoaded;

    public BrowserWindow(IBrowserSource source)
    {
        InitializeComponent();
        _source = source;
        _path = source.StartPath;
        Title = source.Title;
        HeaderTitle.Text = source.Title;
        HeaderSub.Text = source.Subtitle;
        foreach (var a in source.Actions)
        {
            var b = new Button { Content = a.Label, Margin = new Thickness(0, 0, 8, 0), Tag = a };
            b.Style = (Style)FindResource(a.Risk == Risk.Destructive ? "DangerButton" : "PrimaryButton");
            b.Click += Action_Click;
            ActionBar.Children.Add(b);
        }
        Loaded += async (_, _) =>
        {
            await NavigateAsync(_path, addHistory: false);
            try
            {
                Places.ItemsSource = await _source.PlacesAsync(CancellationToken.None);
            }
            catch (Exception ex) { AddError($"Places: {ex.Message}"); }
            _placesLoaded = true;
        };
        Closed += (_, _) => { _cts?.Cancel(); (_source as IDisposable)?.Dispose(); };
    }

    private async Task NavigateAsync(string path, bool addHistory = true)
    {
        string target;
        try { target = _source.Normalize(path); }
        catch (ArgumentException ex) { AzrDialog.Info(this, "Address", ex.Message); PathBox.Text = _path; return; }
        if (addHistory && !string.Equals(target, _path, StringComparison.OrdinalIgnoreCase)) _history.Push(_path);
        _path = target;
        PathBox.Text = target;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        Overlay.Visibility = Visibility.Visible;
        OverlayText.Text = $"Loading {_path}...";
        EmptyText.Visibility = Visibility.Collapsed;
        BackButton.IsEnabled = _history.Count > 0;
        UpButton.IsEnabled = _source.Parent(_path) is not null;
        IList rows;
        string? error = null;
        try { rows = await _source.ListAsync(_path, token); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            rows = Array.Empty<object>();
            error = ex.Message;
            AddError($"{_path}: {ex.Message}");
        }
        if (token.IsCancellationRequested) return;
        _view = CollectionViewSource.GetDefaultView(rows);
        _view.Filter = o => Tabular.Matches(o, SearchBox.Text);
        Grid.ItemsSource = _view;
        Overlay.Visibility = Visibility.Collapsed;
        EmptyText.Text = error is not null ? $"Could not open {_path}.\n{error}" : _source.EmptyText;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = error is null ? $"{_path}: {rows.Count:N0} item(s)" : $"{_path}: failed to load";
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        foreach (var b in ActionBar.Children.OfType<Button>())
            b.IsEnabled = b.Tag is BrowserAction a && (!a.NeedsSelection || Grid.SelectedItems.Count > 0);
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BrowserAction action }) await RunAsync(action, Grid.SelectedItems.Cast<object>().ToList());
    }

    private async Task RunAsync(BrowserAction action, List<object> rows)
    {
        if (action.NeedsSelection && rows.Count == 0) return;
        var ctx = new BrowserContext(this, _path, rows);
        string? what;
        try { what = action.Prepare(ctx); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { AzrDialog.Info(this, action.Label, ex.Message); return; }
        if (what is null) return;
        if (action.Confirm && !AzrDialog.ConfirmRisk(this, action.Label, action.Risk, rows.Count, _source.Computer))
        {
            Audit(action, what, Outcome.Cancelled, null);
            return;
        }
        Overlay.Visibility = Visibility.Visible;
        OverlayText.Text = $"{action.Label}...";
        try
        {
            await action.Run(ctx, CancellationToken.None);
            Audit(action, what, Outcome.Success, null);
            StatusText.Text = $"{action.Label}: done.";
        }
        catch (Exception ex)
        {
            Audit(action, what, Outcome.Failure, ex.Message);
            AddError($"{action.Label}: {ex.Message}");
            StatusText.Text = $"{action.Label} failed. See errors.";
        }
        Overlay.Visibility = Visibility.Collapsed;
        if (action.Risk != Risk.Read) await LoadAsync();
    }

    private void Audit(BrowserAction action, string what, Outcome outcome, string? error)
    {
        var err = Core.Audit.Write(Core.Audit.Create($"{_source.Title}: {action.Label}", [_source.Computer], action.Risk, outcome,
            error is null ? what : $"{what}; {error}"));
        if (err is not null) AddError($"Audit log: {err}");
    }

    private async void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Grid.SelectedItem is not { } row || e.OriginalSource is not FrameworkElement { DataContext: not null }) return;
        await OpenAsync(row);
    }

    private async void Grid_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Grid.SelectedItem is { } row) { e.Handled = true; await OpenAsync(row); }
        else if (e.Key == Key.Back) { e.Handled = true; await GoBackAsync(); }
    }

    private async Task OpenAsync(object row)
    {
        if (_source.ChildPath(row) is { } child) await NavigateAsync(child);
        else if (_source.DefaultAction is { } a) await RunAsync(a, [row]);
    }

    private async Task GoBackAsync()
    {
        if (_history.Count > 0) await NavigateAsync(_history.Pop(), addHistory: false);
    }

    private async void Back_Click(object sender, RoutedEventArgs e) => await GoBackAsync();

    private async void Up_Click(object sender, RoutedEventArgs e)
    {
        if (_source.Parent(_path) is { } p) await NavigateAsync(p);
    }

    private async void Go_Click(object sender, RoutedEventArgs e) => await NavigateAsync(PathBox.Text);

    private async void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; await NavigateAsync(PathBox.Text); }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    private async void Places_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_placesLoaded && Places.SelectedItem is BrowserPlace p) await NavigateAsync(p.Path);
    }

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateActionState();

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => _view?.Refresh();

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        var rows = Grid.SelectedItems.Count > 0 ? Grid.SelectedItems.Cast<object>().ToList() : _view?.Cast<object>().ToList() ?? [];
        if (rows.Count == 0) return;
        Clipboard.SetText(Tabular.ToTsv(rows));
        StatusText.Text = $"Copied {rows.Count:N0} row(s).";
    }

    private void AddError(string message)
    {
        _errors.Add($"{DateTime.Now:T}  {message}");
        ErrorButton.Content = _errors.Count == 1 ? "1 error" : $"{_errors.Count} errors";
        ErrorButton.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
    }

    private void ErrorButton_Click(object sender, RoutedEventArgs e) =>
        AzrDialog.Info(this, "Errors", _errors.Count == 0 ? "No errors." : string.Join(Environment.NewLine, _errors));

    private void Grid_AutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.PropertyDescriptor is PropertyDescriptor pd && pd.Attributes[typeof(HiddenColumnAttribute)] is not null) { e.Cancel = true; return; }
        e.Column.Header = Tabular.Header(e.PropertyName);
        if (e.Column is DataGridTextColumn text && (e.PropertyType == typeof(DateTime) || e.PropertyType == typeof(DateTime?)))
            text.Binding = new Binding(e.PropertyName) { StringFormat = "g", ConverterCulture = System.Globalization.CultureInfo.CurrentCulture };
    }
}
