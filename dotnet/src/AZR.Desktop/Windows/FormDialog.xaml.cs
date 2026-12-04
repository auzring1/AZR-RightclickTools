using System.Windows;
using System.Windows.Controls;

namespace Azr.Desktop.Windows;

/// <summary>A field in a FormDialog. Options makes it a drop-down; Multiline a tall text box.</summary>
public sealed record FormField(string Label, string Initial = "", IReadOnlyList<string>? Options = null, bool Multiline = false, bool ReadOnly = false);

/// <summary>Themed input form. Validate may throw ArgumentException; its message is shown and the form stays open.</summary>
public partial class FormDialog : Window
{
    private readonly List<Control> _inputs = [];
    private readonly Action<string[]>? _validate;

    private FormDialog(Window? owner, string title, string okText, IReadOnlyList<FormField> fields, Action<string[]>? validate)
    {
        InitializeComponent();
        if (owner is { IsLoaded: true }) Owner = owner; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Title = title;
        HeaderText.Text = title;
        OkButton.Content = okText;
        _validate = validate;
        foreach (var f in fields)
        {
            var label = new TextBlock { Text = f.Label, Margin = new Thickness(0, 8, 0, 4) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            Fields.Children.Add(label);
            Control input;
            if (f.Options is { Count: > 0 } opts)
            {
                var cb = new ComboBox { ItemsSource = opts, SelectedItem = opts.Contains(f.Initial) ? f.Initial : opts[0], IsEnabled = !f.ReadOnly, Padding = new Thickness(8, 5, 8, 5) };
                input = cb;
            }
            else
            {
                input = new TextBox
                {
                    Text = f.Initial, IsReadOnly = f.ReadOnly, AcceptsReturn = f.Multiline, TextWrapping = f.Multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    Height = f.Multiline ? 120 : double.NaN, VerticalContentAlignment = f.Multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
                    VerticalScrollBarVisibility = f.Multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
                };
            }
            _inputs.Add(input);
            Fields.Children.Add(input);
        }
        Loaded += (_, _) => (_inputs.FirstOrDefault(i => i.IsEnabled && i is not TextBox { IsReadOnly: true }) ?? _inputs.FirstOrDefault())?.Focus();
    }

    private string[] Values() => _inputs.Select(i => i switch { TextBox t => t.Text, ComboBox c => c.SelectedItem as string ?? string.Empty, _ => string.Empty }).ToArray();

    /// <summary>Shows the form; returns the values in field order, or null when cancelled.</summary>
    public static string[]? Show(Window? owner, string title, string okText, IReadOnlyList<FormField> fields, Action<string[]>? validate = null)
    {
        var d = new FormDialog(owner, title, okText, fields, validate);
        return d.ShowDialog() == true ? d.Values() : null;
    }

    /// <summary>One text field.</summary>
    public static string? Ask(Window? owner, string title, string label, string initial = "", string okText = "OK") =>
        Show(owner, title, okText, [new FormField(label, initial)], v => { if (string.IsNullOrWhiteSpace(v[0])) throw new ArgumentException("A value is required."); })?[0].Trim();

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _validate?.Invoke(Values());
            DialogResult = true;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
