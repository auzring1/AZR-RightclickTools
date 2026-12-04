using System.Collections;
using System.Windows;
using Azr.Core;

namespace Azr.Desktop.Browser;

/// <summary>An entry in the browser's left navigation.</summary>
public sealed record BrowserPlace(string Label, string Glyph, string Path);

/// <summary>What an action sees: the window (for dialogs), the folder or key on screen and the selected rows.</summary>
public sealed record BrowserContext(Window Owner, string CurrentPath, IReadOnlyList<object> Rows);

/// <summary>
/// A toolbar action. Prepare runs on the UI thread before the confirmation (ask for names, pick files) and returns
/// a short description for the audit log, or null to cancel. Run does the work.
/// </summary>
public sealed record BrowserAction(string Label, Risk Risk, bool NeedsSelection,
    Func<BrowserContext, string?> Prepare, Func<BrowserContext, CancellationToken, Task> Run, bool Confirm = true);

/// <summary>A hierarchical data source shown by BrowserWindow (remote files, remote registry).</summary>
public interface IBrowserSource
{
    string Title { get; }
    string Subtitle { get; }
    string Computer { get; }
    string StartPath { get; }
    string EmptyText { get; }

    Task<IReadOnlyList<BrowserPlace>> PlacesAsync(CancellationToken ct);

    /// <summary>Validates and normalises a path typed into the address box (throws ArgumentException).</summary>
    string Normalize(string path);

    string? Parent(string path);

    Task<IList> ListAsync(string path, CancellationToken ct);

    /// <summary>The path to open when a row is double-clicked, or null when the row is not a container.</summary>
    string? ChildPath(object row);

    /// <summary>Called when a non-container row is double-clicked (open a file, edit a value).</summary>
    BrowserAction? DefaultAction { get; }

    IReadOnlyList<BrowserAction> Actions { get; }
}
