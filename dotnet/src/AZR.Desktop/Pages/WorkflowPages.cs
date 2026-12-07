using System.Collections;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Shell;
using Azr.Desktop.Windows;

namespace Azr.Desktop.Pages;

/// <summary>
/// Workflow Builder and Runner. A workflow is a saved list of steps (client actions, restart, wait, services, a command, a disk check)
/// that runs on one device or a list of devices, with a dry run and a history of every step. Workflows are JSON files, so they can
/// be copied between machines and kept in source control.
/// </summary>
public static class WorkflowPages
{
    private static Func<CancellationToken, Task<IList>> Demo<T>(Func<List<T>> rows) => async ct => { await Task.Delay(150, ct); return rows(); };

    private static Task Pretend(CancellationToken ct) => Task.Delay(400, ct);

    /// <summary>Asks for the step's kind, what to do if it fails and (where the kind needs one) its value. Null when cancelled.</summary>
    internal static WorkflowStep? AskStep(string title, WorkflowStep? initial)
    {
        var first = FormDialog.Show(null, title, "Next",
        [
            new FormField("Step", WorkflowText.KindLabel(initial?.Kind ?? StepKind.ClientAction), WorkflowText.KindLabels),
            new FormField("If it fails", initial?.OnFailure == OnFailure.Continue ? WorkflowRows.FailureLabels[1] : WorkflowRows.FailureLabels[0], WorkflowRows.FailureLabels),
        ]);
        if (first is null) return null;
        var kind = WorkflowText.ParseKind(first[0]);
        var onFailure = WorkflowRows.ParseFailure(first[1]);
        var prompt = WorkflowText.ParameterPrompt(kind);
        if (prompt is null) return new WorkflowStep(kind, string.Empty, onFailure);
        var current = initial is { } i && i.Kind == kind ? i.Parameter : WorkflowText.DefaultParameter(kind);
        var field = kind == StepKind.ClientAction
            ? new FormField(prompt, WorkflowText.ParameterText(kind, current), ClientSchedules.All.Select(a => a.Action).ToList())
            : new FormField(prompt, current, Multiline: false);
        var value = FormDialog.Show(null, title, "Save", [field], v => WorkflowText.Normalize(kind, v[0]));
        return value is null ? null : new WorkflowStep(kind, WorkflowText.Normalize(kind, value[0]), onFailure);
    }

    private static int IndexOf(IReadOnlyList<WorkflowStep> steps, WorkflowStep step)
    {
        for (var i = 0; i < steps.Count; i++) if (ReferenceEquals(steps[i], step)) return i;
        throw new InvalidOperationException("That step is no longer in the workflow. Refresh the page.");
    }

    public static ShellWindow CreateWindow(string? presetDevice, bool demo)
    {
        var dir = WorkflowStore.Directory();
        Workflow? open = demo ? WorkflowSamples.All[3] : null;
        var lastDevices = presetDevice ?? string.Empty;

        Workflow Open() => open ?? throw new InvalidOperationException("Open a workflow on the Workflows page first.");

        void Save(Workflow w)
        {
            open = WorkflowText.Normalized(w);
            if (!demo) WorkflowStore.Save(open, dir);
        }

        RowAction OnWorkflow(string label, Risk risk, Func<WorkflowRow, CancellationToken, Task> run, bool confirms = false) =>
            new(label, risk, (r, ct) => run((WorkflowRow)r, ct), Confirms: confirms);

        RowAction OnStep(string label, Func<WorkflowStepRow, CancellationToken, Task> run) =>
            new(label, Risk.Change, (r, ct) => demo ? Pretend(ct) : run((WorkflowStepRow)r, ct));

        Task<IList> LoadWorkflows(CancellationToken ct) => Task.Run<IList>(() =>
        {
            var (list, errors) = WorkflowStore.List(dir);
            return WorkflowRows.Rows(list, errors).ToList();
        }, ct);

        Task<IList> LoadSteps(CancellationToken ct) => Task.FromResult<IList>(open is null ? new List<WorkflowStepRow>() : WorkflowRows.StepRows(open).ToList());

        Task<IList> LoadRuns(CancellationToken ct) => Task.Run<IList>(() => WorkflowHistory.Read(), ct);

        Task OpenWorkflow(WorkflowRow row, CancellationToken ct)
        {
            if (demo) { open = WorkflowSamples.All.FirstOrDefault(w => w.Name == row.Name) ?? open; return Pretend(ct); }
            if (row.Unreadable) throw new InvalidOperationException($"{row.Name} cannot be read: {row.Description}");
            open = WorkflowStore.Find(row.Name, dir) ?? throw new InvalidOperationException($"{row.Name} no longer exists.");
            return Task.CompletedTask;
        }

        async Task NewWorkflow(CancellationToken ct)
        {
            var v = FormDialog.Show(null, "New workflow", "Create",
            [
                new FormField("Name"),
                new FormField("What it is for (optional)"),
            ], v =>
            {
                var name = WorkflowText.ValidName(v[0]);
                if (!demo && WorkflowStore.Find(name, dir) is not null) throw new ArgumentException("A workflow with that name already exists.");
            });
            if (v is null) throw new OperationCanceledException();
            if (demo) { await Pretend(ct); return; }
            Save(new Workflow(WorkflowText.ValidName(v[0]), v[1], []));
        }

        async Task Copy(WorkflowRow row, CancellationToken ct)
        {
            if (row.Unreadable) throw new InvalidOperationException("A workflow that cannot be read cannot be copied.");
            var suggestion = $"Copy of {row.Name}";
            var name = FormDialog.Show(null, "Copy workflow", "Copy", [new FormField("Name of the copy", suggestion.Length > 60 ? suggestion[..60].TrimEnd() : suggestion)], v =>
            {
                var n = WorkflowText.ValidName(v[0]);
                if (!demo && WorkflowStore.Find(n, dir) is not null) throw new ArgumentException("A workflow with that name already exists.");
            });
            if (name is null) throw new OperationCanceledException();
            if (demo) { await Pretend(ct); return; }
            var original = WorkflowStore.Find(row.Name, dir) ?? throw new InvalidOperationException($"{row.Name} no longer exists.");
            Save(original with { Name = name[0].Trim() });
        }

        async Task Delete(WorkflowRow row, CancellationToken ct)
        {
            if (!AzrDialog.ConfirmRisk(null, "Delete workflow", Risk.Destructive, 1, row.Name, "workflow")) throw new OperationCanceledException();
            if (demo) { await Pretend(ct); return; }
            if (!row.Unreadable) WorkflowStore.Delete(row.Name, dir);
            else File.Delete(Path.Combine(dir, Path.GetFileName(row.Name)));
            if (open is { } o && o.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase)) open = null;
        }

        async Task AddSamples(CancellationToken ct)
        {
            if (demo) { await Pretend(ct); return; }
            foreach (var s in WorkflowSamples.All)
                if (WorkflowStore.Find(s.Name, dir) is null) WorkflowStore.Save(s, dir);
        }

        async Task AddStep(CancellationToken ct)
        {
            var wf = Open();
            if (wf.Steps.Count >= WorkflowText.MaxSteps) throw new InvalidOperationException($"A workflow can have {WorkflowText.MaxSteps} steps at most.");
            var step = AskStep("Add step", null) ?? throw new OperationCanceledException();
            if (demo) { await Pretend(ct); return; }
            Save(wf with { Steps = [.. wf.Steps, step] });
        }

        Task EditStep(WorkflowStepRow row, CancellationToken ct)
        {
            var wf = Open();
            var at = IndexOf(wf.Steps, row.Source);
            var step = AskStep($"Edit step {at + 1}", row.Source) ?? throw new OperationCanceledException();
            var steps = wf.Steps.ToList();
            steps[at] = step;
            Save(wf with { Steps = steps });
            return Task.CompletedTask;
        }

        Task RemoveStep(WorkflowStepRow row, CancellationToken ct)
        {
            var wf = Open();
            var steps = wf.Steps.ToList();
            steps.RemoveAt(IndexOf(steps, row.Source));
            Save(wf with { Steps = steps });
            return Task.CompletedTask;
        }

        Task MoveStep(WorkflowStepRow row, int by, CancellationToken ct)
        {
            var wf = Open();
            var steps = wf.Steps.ToList();
            var at = IndexOf(steps, row.Source);
            var to = at + by;
            if (to < 0 || to >= steps.Count) return Task.CompletedTask;
            (steps[at], steps[to]) = (steps[to], steps[at]);
            Save(wf with { Steps = steps });
            return Task.CompletedTask;
        }

        // The device dialog and the confirmation run before the first await, so they are shown on the UI thread.
        async Task Run(bool dryRun, CancellationToken ct)
        {
            var wf = Open();
            var problems = WorkflowText.Problems(wf);
            if (problems.Count > 0) throw new InvalidOperationException(string.Join(" ", problems));
            var answers = FormDialog.Show(null, dryRun ? $"Dry run: {wf.Name}" : $"Run: {wf.Name}", dryRun ? "Dry run" : "Run",
            [
                new FormField("Devices, one per line or separated by commas", lastDevices, Multiline: true),
                new FormField("Devices at once", "5", ["1", "2", "5", "10", "25"]),
            ], v => WorkflowRunner.ParseDevices(v[0]));
            if (answers is null) throw new OperationCanceledException();
            var devices = WorkflowRunner.ParseDevices(answers[0]);
            lastDevices = answers[0].Trim();
            var parallel = int.Parse(answers[1], System.Globalization.CultureInfo.InvariantCulture);
            var risk = WorkflowText.WorkflowRisk(wf);
            if (!dryRun && !AzrDialog.ConfirmRisk(null, $"Run {wf.Name}", risk, devices.Count, wf.Name, "device")) throw new OperationCanceledException();
            if (demo) { await Pretend(ct); return; }

            IWorkflowExecutor executor = dryRun ? new DryRunExecutor() : new CimWorkflowExecutor();
            var results = await Task.Run(() => WorkflowRunner.RunAsync(wf, devices, executor, parallel, dryRun, null, ct), ct);
            var (total, ok, failed) = WorkflowRunner.Summary(results);
            var historyError = WorkflowHistory.Append(results);
            if (!dryRun)
            {
                Audit.Write(Audit.Create($"Workflow: {wf.Name}", devices, risk, WorkflowRunner.AuditOutcome(results), $"{ok} of {total} devices finished every step"));
            }
            if (historyError is not null) throw new InvalidOperationException($"The run finished but its history could not be saved: {historyError}");
            if (failed > 0) throw new InvalidOperationException($"{wf.Name}: {failed} of {total} devices did not finish every step. See the Runs page.");
        }

        PageDefinition[] pages =
        [
            new("Workflows", Glyphs.List, demo ? Demo(DemoData.Workflows) : LoadWorkflows, Actions:
            [
                OnWorkflow("Open", Risk.Read, OpenWorkflow),
                new RowAction("New...", Risk.Change, (_, ct) => NewWorkflow(ct), NeedsSelection: false, Confirms: true),
                OnWorkflow("Copy", Risk.Change, Copy, confirms: true),
                OnWorkflow("Delete", Risk.Destructive, Delete, confirms: true),
                new RowAction("Samples", Risk.Change, (_, ct) => AddSamples(ct), NeedsSelection: false, Confirms: true),
            ], EmptyText: "No workflows yet. Choose New, or Samples to add a few to start from."),
            new("Steps", Glyphs.Play, demo ? Demo(DemoData.WorkflowSteps) : LoadSteps, Actions:
            [
                new RowAction("Add...", Risk.Change, (_, ct) => AddStep(ct), NeedsSelection: false, Confirms: true),
                new RowAction("Edit...", Risk.Change, (r, ct) => demo ? Pretend(ct) : EditStep((WorkflowStepRow)r, ct), Confirms: true),
                OnStep("Remove", RemoveStep),
                OnStep("Up", (r, ct) => MoveStep(r, -1, ct)),
                OnStep("Down", (r, ct) => MoveStep(r, 1, ct)),
            ], EmptyText: "This workflow has no steps. Choose Add. If nothing is open, open a workflow on the Workflows page first."),
            new("Runs", Glyphs.Process, demo ? Demo(DemoData.WorkflowRuns) : LoadRuns,
                Charts: r => WorkflowRunner.Charts(r.Cast<StepResult>().ToList()),
                Actions:
                [
                    new RowAction("Run...", Risk.Destructive, (_, ct) => Run(false, ct), NeedsSelection: false, Confirms: true),
                    new RowAction("Dry run...", Risk.Read, (_, ct) => Run(true, ct), NeedsSelection: false),
                ],
                EmptyText: "Nothing has run yet. Open a workflow, then choose Run or Dry run. A dry run shows each step and changes nothing.",
                Details: r => r is StepResult s ? $"{s.Device}  step {s.Step}: {s.Action}\n{s.Outcome}{(string.IsNullOrEmpty(s.Message) ? string.Empty : " - " + s.Message)}" : string.Empty),
        ];
        var subtitle = demo ? "Demo data: nothing is contacted. Open a workflow, edit its steps, then run it on devices."
            : $"Saved in {dir}. Open a workflow on the first page, edit its steps, then run it on one or many devices.";
        return new ShellWindow("Workflow Builder and Runner", subtitle, pages, presetDevice is null ? [] : [presetDevice]);
    }
}
