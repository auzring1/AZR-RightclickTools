using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class WorkflowTextTests
{
    [Fact]
    public void Client_action_accepts_a_name_or_an_id_and_stores_the_id()
    {
        var id = ClientSchedules.All.First(a => a.Action == "Hardware Inventory").ScheduleId;
        Assert.Equal(id, WorkflowText.Normalize(StepKind.ClientAction, "hardware inventory"));
        Assert.Equal(id, WorkflowText.Normalize(StepKind.ClientAction, id.ToLowerInvariant()));
        Assert.Throws<ArgumentException>(() => WorkflowText.Normalize(StepKind.ClientAction, "{00000000-0000-0000-0000-000000000999}"));
    }

    [Theory]
    [InlineData(StepKind.Wait, "30", "30")]
    [InlineData(StepKind.Wait, " 3600 ", "3600")]
    [InlineData(StepKind.WaitForDevice, "120", "120")]
    [InlineData(StepKind.CheckFreeDisk, "c:   10", "C: 10")]
    [InlineData(StepKind.StartService, "CcmExec", "CcmExec")]
    [InlineData(StepKind.RestartDevice, "ignored", "")]
    public void Normalize_accepts_good_values(StepKind kind, string input, string expected) => Assert.Equal(expected, WorkflowText.Normalize(kind, input));

    [Theory]
    [InlineData(StepKind.Wait, "0")]
    [InlineData(StepKind.Wait, "3601")]
    [InlineData(StepKind.Wait, "-5")]
    [InlineData(StepKind.Wait, "ten")]
    [InlineData(StepKind.WaitForDevice, "121")]
    [InlineData(StepKind.CheckFreeDisk, "C:")]
    [InlineData(StepKind.CheckFreeDisk, "10 GB")]
    [InlineData(StepKind.StopService, "bad name; calc")]
    [InlineData(StepKind.RunCommand, "")]
    [InlineData(StepKind.RunCommand, "cmd /c dir\r\ndel x")]
    public void Normalize_refuses_bad_values(StepKind kind, string input) => Assert.Throws<ArgumentException>(() => WorkflowText.Normalize(kind, input));

    [Fact]
    public void Command_length_is_limited() =>
        Assert.Throws<ArgumentException>(() => WorkflowText.Normalize(StepKind.RunCommand, new string('a', 1001)));

    [Fact]
    public void Describe_uses_readable_names()
    {
        Assert.Equal("Run client action: Hardware Inventory", WorkflowText.Describe(new(StepKind.ClientAction, ClientSchedules.All.First(a => a.Action == "Hardware Inventory").ScheduleId)));
        Assert.Equal("Restart device", WorkflowText.Describe(new(StepKind.RestartDevice)));
        Assert.Equal("Wait: 30 s", WorkflowText.Describe(new(StepKind.Wait, "30")));
        Assert.Equal("Check free disk space: C: at least 10 GB free", WorkflowText.Describe(new(StepKind.CheckFreeDisk, "C: 10")));
    }

    [Fact]
    public void Every_kind_has_a_label_that_parses_back()
    {
        foreach (var kind in Enum.GetValues<StepKind>()) Assert.Equal(kind, WorkflowText.ParseKind(WorkflowText.KindLabel(kind)));
        Assert.Throws<ArgumentException>(() => WorkflowText.ParseKind("Format the disk"));
    }

    [Fact]
    public void Every_default_value_is_valid()
    {
        foreach (var kind in Enum.GetValues<StepKind>().Where(k => k != StepKind.RunCommand)) Assert.Equal(WorkflowText.DefaultParameter(kind), WorkflowText.Normalize(kind, WorkflowText.DefaultParameter(kind)));
    }

    [Fact]
    public void Workflow_risk_is_the_highest_step_risk()
    {
        Assert.Equal(Risk.Read, WorkflowText.WorkflowRisk(new("A", "", [new(StepKind.Wait, "5")])));
        Assert.Equal(Risk.Change, WorkflowText.WorkflowRisk(new("A", "", [new(StepKind.Wait, "5"), new(StepKind.StartService, "Spooler")])));
        Assert.Equal(Risk.Destructive, WorkflowText.WorkflowRisk(new("A", "", [new(StepKind.StartService, "Spooler"), new(StepKind.RestartDevice)])));
        Assert.Equal(Risk.Destructive, WorkflowText.StepRisk(StepKind.RunCommand));
    }

    [Theory]
    [InlineData("Refresh policy", true)]
    [InlineData("Patch (Tuesday) v2.1", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("..\\evil", false)]
    [InlineData("a/b", false)]
    [InlineData("CON", false)]
    [InlineData("nul.txt", false)]
    [InlineData("ends with dot.", false)]
    [InlineData("-starts with dash", false)]
    public void Names_are_safe_file_names(string name, bool ok)
    {
        if (ok) Assert.Equal(name.Trim(), WorkflowText.ValidName(name));
        else Assert.Throws<ArgumentException>(() => WorkflowText.ValidName(name));
    }

    [Fact]
    public void Problems_lists_every_issue()
    {
        var w = new Workflow("Bad/name", "", [new(StepKind.Wait, "0"), new(StepKind.StartService, "x;y")]);
        var problems = WorkflowText.Problems(w);
        Assert.Contains(problems, p => p.StartsWith("Use 1 to 60"));
        Assert.Contains(problems, p => p.StartsWith("Step 1:"));
        Assert.Contains(problems, p => p.StartsWith("Step 2:"));
        Assert.Contains("The workflow has no steps.", WorkflowText.Problems(new("Empty", "", [])));
        Assert.Empty(WorkflowText.Problems(new("Fine", "", [new(StepKind.Wait, "5")])));
    }

    [Fact]
    public void The_samples_are_all_valid()
    {
        foreach (var s in WorkflowSamples.All) Assert.Empty(WorkflowText.Problems(s));
        Assert.Equal(WorkflowSamples.All.Count, WorkflowSamples.All.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}

public class WorkflowStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "azr-wf-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Save_then_load_round_trips_and_uses_readable_json()
    {
        var w = new Workflow("Restart and check", "Why", [new(StepKind.RestartDevice), new(StepKind.WaitForDevice, "15", OnFailure.Continue)]);
        var path = WorkflowStore.Save(w, _dir);
        Assert.Equal("Restart and check.json", Path.GetFileName(path));
        var json = File.ReadAllText(path);
        Assert.Contains("\"kind\": \"RestartDevice\"", json);
        Assert.Contains("\"onFailure\": \"Continue\"", json);
        var back = WorkflowStore.Find("Restart and check", _dir)!;
        Assert.Equal("Why", back.Description);
        Assert.Equal(w.Steps, back.Steps);
    }

    [Fact]
    public void A_hand_edited_file_is_normalized_and_a_bad_one_is_reported()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "hand.json"), """{ "name": "Hand made", "steps": [ { "kind": "checkFreeDisk", "parameter": "d:  7" }, { "kind": "ClientAction", "parameter": "Hardware Inventory" } ] }""");
        File.WriteAllText(Path.Combine(_dir, "broken.json"), "{ not json");
        File.WriteAllText(Path.Combine(_dir, "evil.json"), """{ "name": "Evil", "steps": [ { "kind": "RunCommand", "parameter": "a\nb" } ] }""");
        var (list, errors) = WorkflowStore.List(_dir);
        var one = Assert.Single(list);
        Assert.Equal("Hand made", one.Workflow.Name);
        Assert.Equal("D: 7", one.Workflow.Steps[0].Parameter);
        Assert.StartsWith("{", one.Workflow.Steps[1].Parameter);
        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, e => e.StartsWith("broken.json"));
        Assert.Contains(errors, e => e.StartsWith("evil.json"));
    }

    [Fact]
    public void List_is_sorted_and_delete_removes_the_file()
    {
        WorkflowStore.Save(new("b flow", "", [new(StepKind.Wait, "1")]), _dir);
        WorkflowStore.Save(new("A flow", "", [new(StepKind.Wait, "1")]), _dir);
        Assert.Equal(["A flow", "b flow"], WorkflowStore.List(_dir).Workflows.Select(w => w.Workflow.Name));
        Assert.True(WorkflowStore.Delete("A flow", _dir));
        Assert.False(WorkflowStore.Delete("A flow", _dir));
        Assert.Single(WorkflowStore.List(_dir).Workflows);
    }

    [Fact]
    public void Saving_refuses_an_invalid_workflow_and_missing_folder_lists_nothing()
    {
        Assert.Throws<ArgumentException>(() => WorkflowStore.Save(new("x", "", [new(StepKind.Wait, "0")]), _dir));
        Assert.Throws<ArgumentException>(() => WorkflowStore.Save(new("../x", "", [new(StepKind.Wait, "1")]), _dir));
        Assert.Empty(WorkflowStore.List(Path.Combine(_dir, "nope")).Workflows);
    }

    [Fact]
    public void Parse_refuses_garbage() => Assert.Throws<ArgumentException>(() => WorkflowStore.Parse("[1,2,3]"));
}

public class WorkflowRunnerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "azr-wfh-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private sealed class Fake(Func<string, WorkflowStep, Task<string?>> run) : IWorkflowExecutor
    {
        public List<string> Calls { get; } = [];
        public async Task<string?> ExecuteAsync(string device, WorkflowStep step, CancellationToken ct)
        {
            lock (Calls) Calls.Add($"{device}:{step.Kind}");
            ct.ThrowIfCancellationRequested();
            return await run(device, step);
        }
    }

    private static Workflow Flow(IReadOnlyList<WorkflowStep> steps) => new("Flow", "", steps);

    [Fact]
    public void Devices_are_parsed_validated_and_deduplicated()
    {
        Assert.Equal(["PC01", "PC02", "pc03.contoso.com"], WorkflowRunner.ParseDevices("PC01, PC02;\r\npc03.contoso.com  pc01"));
        Assert.Throws<ArgumentException>(() => WorkflowRunner.ParseDevices(""));
        Assert.Throws<ArgumentException>(() => WorkflowRunner.ParseDevices("PC01 bad$name"));
        Assert.Throws<ArgumentException>(() => WorkflowRunner.ParseDevices("A1 B1 C1", max: 2));
    }

    [Fact]
    public async Task Steps_run_in_order_on_every_device()
    {
        var fake = new Fake((_, _) => Task.FromResult<string?>("ok"));
        var wf = Flow([new(StepKind.Wait, "1"), new(StepKind.RestartService, "Spooler")]);
        var results = await WorkflowRunner.RunAsync(wf, ["PC01", "PC02"], fake, 1, false, null, default);
        Assert.Equal(4, results.Count);
        Assert.All(results, r => Assert.Equal(WorkflowRunner.Succeeded, r.Outcome));
        Assert.Equal(["PC01:Wait", "PC01:RestartService", "PC02:Wait", "PC02:RestartService"], fake.Calls);
        Assert.Equal([1, 2, 1, 2], results.Select(r => r.Step));
        Assert.Equal("Live", results[0].Mode);
        Assert.Equal((2, 2, 0), WorkflowRunner.Summary(results));
        Assert.Equal(Outcome.Success, WorkflowRunner.AuditOutcome(results));
    }

    [Fact]
    public async Task A_failure_skips_the_rest_for_that_device_only()
    {
        var fake = new Fake((d, s) => d == "PC01" && s.Kind == StepKind.StopService ? throw new InvalidOperationException("Access is denied.") : Task.FromResult<string?>(null));
        var wf = Flow([new(StepKind.StopService, "Spooler"), new(StepKind.StartService, "Spooler"), new(StepKind.Wait, "1")]);
        var results = await WorkflowRunner.RunAsync(wf, ["PC01", "PC02"], fake, 2, false, null, default);
        var pc01 = results.Where(r => r.Device == "PC01").ToList();
        Assert.Equal([WorkflowRunner.Failed, WorkflowRunner.Skipped, WorkflowRunner.Skipped], pc01.Select(r => r.Outcome));
        Assert.Equal("Access is denied.", pc01[0].Message);
        Assert.Equal("Skipped because step 1 failed.", pc01[1].Message);
        Assert.All(results.Where(r => r.Device == "PC02"), r => Assert.Equal(WorkflowRunner.Succeeded, r.Outcome));
        Assert.DoesNotContain("PC01:StartService", fake.Calls);
        Assert.Equal((2, 1, 1), WorkflowRunner.Summary(results));
        Assert.Equal(Outcome.Partial, WorkflowRunner.AuditOutcome(results));
    }

    [Fact]
    public async Task Continue_lets_the_next_step_run_after_a_failure()
    {
        var fake = new Fake((_, s) => s.Kind == StepKind.CheckFreeDisk ? throw new InvalidOperationException("Only 2 GB free.") : Task.FromResult<string?>(null));
        var wf = Flow([new(StepKind.CheckFreeDisk, "C: 10", OnFailure.Continue), new(StepKind.Wait, "1")]);
        var results = await WorkflowRunner.RunAsync(wf, ["PC01"], fake, 1, false, null, default);
        Assert.Equal([WorkflowRunner.Failed, WorkflowRunner.Succeeded], results.Select(r => r.Outcome));
        Assert.Equal((1, 0, 1), WorkflowRunner.Summary(results));
        Assert.Equal(Outcome.Failure, WorkflowRunner.AuditOutcome(results));
    }

    [Fact]
    public async Task Cancelling_marks_what_has_not_run()
    {
        using var cts = new CancellationTokenSource();
        var fake = new Fake((_, s) => { if (s.Kind == StepKind.Wait) cts.Cancel(); return Task.FromResult<string?>(null); });
        var wf = Flow([new(StepKind.Wait, "1"), new(StepKind.StartService, "Spooler")]);
        var results = await WorkflowRunner.RunAsync(wf, ["PC01", "PC02"], fake, 1, false, null, cts.Token);
        Assert.Equal(WorkflowRunner.Succeeded, results[0].Outcome);
        Assert.Equal(WorkflowRunner.Cancelled, results[1].Outcome);
        Assert.Equal([WorkflowRunner.Cancelled, WorkflowRunner.Cancelled], results.Where(r => r.Device == "PC02").Select(r => r.Outcome));
        Assert.Equal(Outcome.Cancelled, WorkflowRunner.AuditOutcome(results));
    }

    [Fact]
    public async Task Parallelism_is_limited()
    {
        var running = 0;
        var peak = 0;
        var fake = new Fake(async (_, _) =>
        {
            var n = Interlocked.Increment(ref running);
            lock (this) peak = Math.Max(peak, n);
            await Task.Delay(40);
            Interlocked.Decrement(ref running);
            return null;
        });
        var devices = Enumerable.Range(1, 8).Select(i => $"PC{i:00}").ToList();
        await WorkflowRunner.RunAsync(Flow([new(StepKind.Wait, "1")]), devices, fake, 3, false, null, default);
        Assert.InRange(peak, 2, 3);
    }

    [Fact]
    public async Task Dry_run_changes_nothing_and_says_so()
    {
        var wf = Flow([new(StepKind.RestartDevice), new(StepKind.RunCommand, "cmd /c del C:\\x")]);
        var results = await WorkflowRunner.RunAsync(wf, ["PC01"], new DryRunExecutor(), 1, true, null, default);
        Assert.All(results, r => { Assert.Equal("Dry run", r.Mode); Assert.Equal(WorkflowRunner.Succeeded, r.Outcome); Assert.StartsWith("Dry run", r.Message); });
    }

    [Fact]
    public async Task An_invalid_workflow_or_no_devices_never_reaches_the_executor()
    {
        var fake = new Fake((_, _) => Task.FromResult<string?>(null));
        await Assert.ThrowsAsync<ArgumentException>(() => WorkflowRunner.RunAsync(Flow([new(StepKind.Wait, "0")]), ["PC01"], fake, 1, false, null, default));
        await Assert.ThrowsAsync<ArgumentException>(() => WorkflowRunner.RunAsync(Flow([new(StepKind.Wait, "1")]), [], fake, 1, false, null, default));
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task Progress_is_reported_for_every_step()
    {
        var seen = new List<StepResult>();
        var fake = new Fake((_, _) => Task.FromResult<string?>(null));
        await WorkflowRunner.RunAsync(Flow([new(StepKind.Wait, "1"), new(StepKind.Wait, "2")]), ["PC01"], fake, 1, false, r => { lock (seen) seen.Add(r); }, default);
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void Charts_count_outcomes()
    {
        var t = DateTime.Now;
        StepResult R(string o) => new(t, "F", "PC", 1, "a", o, null, 0, "Live");
        var chart = Assert.Single(WorkflowRunner.Charts([R("Succeeded"), R("Succeeded"), R("Failed"), R("Skipped"), R("Cancelled")]));
        Assert.Equal([2, 1, 2], chart.Slices.Select(s => s.Value));
    }

    [Fact]
    public void History_is_newest_first_and_survives_a_damaged_line()
    {
        var t = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Local);
        StepResult R(string device, int step, DateTime when) => new(when, "Flow", device, step, "Wait: 1 s", "Succeeded", "ok", 1.5, "Live");
        Assert.Null(WorkflowHistory.Append([R("PC01", 1, t), R("PC01", 2, t)], _dir));
        Assert.Null(WorkflowHistory.Append([R("PC02", 1, t.AddHours(1))], _dir));
        File.AppendAllText(Directory.GetFiles(_dir, "workflow-runs-*.jsonl").Single(), "garbage line" + Environment.NewLine);
        var rows = WorkflowHistory.Read(_dir);
        Assert.Equal(["PC02", "PC01", "PC01"], rows.Select(r => r.Device));
        Assert.Equal([1, 1, 2], rows.Select(r => r.Step));
        Assert.Equal(1.5, rows[0].Seconds);
        Assert.Single(WorkflowHistory.Read(_dir, max: 1));
        Assert.Empty(WorkflowHistory.Read(Path.Combine(_dir, "missing")));
    }
}

public class WorkflowPageTests
{
    [Fact]
    public void Workflows_page_needs_no_computer_or_site()
    {
        var o = LaunchOptions.Parse(["--page", "workflows"]);
        Assert.Equal(AzrPage.Workflows, o.Page);
        Assert.Null(o.Computer);
        Assert.False(LaunchOptions.NeedsComputer(AzrPage.Workflows));
        Assert.False(LaunchOptions.NeedsSite(AzrPage.Workflows));
        Assert.Equal("PC01", LaunchOptions.Parse(["--page", "workflow", "--computer", "PC01"]).Computer);
    }

    [Fact]
    public void Section_is_parsed_and_checked()
    {
        Assert.Equal("Steps", LaunchOptions.Parse(["--page", "workflows", "--section", "Steps"]).Section);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", "workflows", "--section", new string('x', 41)]));
    }

    [Fact]
    public void Rows_show_name_steps_and_risk()
    {
        var w = WorkflowSamples.All.Single(s => s.Name == "Restart and check back in");
        var row = WorkflowRows.Row(w, null);
        Assert.Equal(3, row.Steps);
        Assert.Equal("Restarts or runs commands", row.Risk);
        Assert.Equal("Read only", WorkflowRows.Row(new("R", "", [new(StepKind.Wait, "5")]), null).Risk);
    }

    [Fact]
    public void Unreadable_files_become_rows_with_the_reason()
    {
        var rows = WorkflowRows.Rows([], ["broken.json: Not a workflow file: oops"]);
        var r = Assert.Single(rows);
        Assert.True(r.Unreadable);
        Assert.Equal("broken.json", r.Name);
        Assert.Equal("Not a workflow file: oops", r.Description);
    }

    [Fact]
    public void Step_rows_are_numbered_and_keep_the_step()
    {
        var w = WorkflowSamples.All[0];
        var rows = WorkflowRows.StepRows(w);
        Assert.Equal(Enumerable.Range(1, w.Steps.Count), rows.Select(r => r.Number));
        Assert.Same(w.Steps[1], rows[1].Source);
        Assert.Equal("Carry on", rows[1].IfItFails);
        Assert.Equal(OnFailure.Continue, WorkflowRows.ParseFailure("Carry on"));
        Assert.Equal(OnFailure.Stop, WorkflowRows.ParseFailure("Stop this device"));
    }

    [Fact]
    public void Demo_data_is_consistent()
    {
        Assert.Equal(WorkflowSamples.All.Count, DemoData.Workflows().Count);
        Assert.Equal(WorkflowSamples.All[3].Steps.Count, DemoData.WorkflowSteps().Count);
        var runs = DemoData.WorkflowRuns();
        Assert.Equal((3, 2, 1), WorkflowRunner.Summary(runs));
        Assert.Contains(runs, r => r.Outcome == WorkflowRunner.Failed);
    }
}
