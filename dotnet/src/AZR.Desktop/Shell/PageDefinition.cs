using System.Collections;
using Azr.Core;

namespace Azr.Desktop.Shell;

/// <summary>
/// A row action button. Run is called once per selected row; failures are counted and audited. An action with Confirms set asks
/// for its own confirmation (for example after a dialog); it throws OperationCanceledException when the person says no.
/// </summary>
public sealed record RowAction(string Label, Risk Risk, Func<object, CancellationToken, Task> Run, bool NeedsSelection = true, bool Confirms = false);

/// <summary>One entry in the shell's left navigation: how to load rows, optional charts and row actions.</summary>
public sealed record PageDefinition(
    string Title,
    string Glyph,
    Func<CancellationToken, Task<IList>> Load,
    Func<IList, IReadOnlyList<ChartSpec>>? Charts = null,
    IReadOnlyList<RowAction>? Actions = null,
    string? EmptyText = null,
    Func<object, string>? Details = null);
