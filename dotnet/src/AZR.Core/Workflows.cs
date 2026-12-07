using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>What a workflow step does on a device. Every kind is a plain remote call (CIM), with no agent.</summary>
public enum StepKind { ClientAction, RestartDevice, WaitForDevice, Wait, StartService, StopService, RestartService, RunCommand, CheckFreeDisk }

/// <summary>Whether a failed step ends the run for that device or lets the next step go on.</summary>
public enum OnFailure { Stop, Continue }

public sealed record WorkflowStep(
    [property: JsonPropertyName("kind")] StepKind Kind,
    [property: JsonPropertyName("parameter")] string Parameter = "",
    [property: JsonPropertyName("onFailure")] OnFailure OnFailure = OnFailure.Stop);

/// <summary>A named list of steps. Saved as one JSON file per workflow, so they can be copied, e-mailed or kept in source control.</summary>
public sealed record Workflow(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("steps")] IReadOnlyList<WorkflowStep> Steps);

public static partial class WorkflowText
{
    public const int MaxSteps = 50;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 _.()\-]{0,59}$")]
    private static partial Regex NameRx();

    [GeneratedRegex(@"^([A-Za-z]:)\s+(\d{1,6})$")]
    private static partial Regex DiskRx();

    private static readonly string[] Reserved = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

    public static string KindLabel(StepKind kind) => kind switch
    {
        StepKind.ClientAction => "Run client action",
        StepKind.RestartDevice => "Restart device",
        StepKind.WaitForDevice => "Wait for device to come back",
        StepKind.Wait => "Wait",
        StepKind.StartService => "Start service",
        StepKind.StopService => "Stop service",
        StepKind.RestartService => "Restart service",
        StepKind.RunCommand => "Run command",
        StepKind.CheckFreeDisk => "Check free disk space",
        _ => kind.ToString(),
    };

    public static IReadOnlyList<string> KindLabels { get; } = Enum.GetValues<StepKind>().Select(KindLabel).ToList();

    public static StepKind ParseKind(string label)
    {
        foreach (var k in Enum.GetValues<StepKind>())
            if (KindLabel(k).Equals(label, StringComparison.OrdinalIgnoreCase)) return k;
        throw new ArgumentException($"Unknown step '{label}'.");
    }

    /// <summary>What the person is asked for when adding or editing a step, or null when the step takes no value.</summary>
    public static string? ParameterPrompt(StepKind kind) => kind switch
    {
        StepKind.ClientAction => "Client action",
        StepKind.WaitForDevice => "Give up after (minutes, 1 to 120)",
        StepKind.Wait => "Seconds to wait (1 to 3600)",
        StepKind.StartService or StepKind.StopService or StepKind.RestartService => "Service name, for example CcmExec",
        StepKind.RunCommand => "Command line, started on the device with no window. Only use what you trust.",
        StepKind.CheckFreeDisk => "Drive and minimum free GB, for example C: 10",
        _ => null,
    };

    public static string DefaultParameter(StepKind kind) => kind switch
    {
        StepKind.ClientAction => ClientSchedules.All[0].ScheduleId,
        StepKind.WaitForDevice => "15",
        StepKind.Wait => "30",
        StepKind.StartService or StepKind.StopService or StepKind.RestartService => "CcmExec",
        StepKind.CheckFreeDisk => "C: 10",
        _ => string.Empty,
    };

    /// <summary>The value to store for a step, or an ArgumentException that says what is wrong. Nothing unchecked ever reaches a device.</summary>
    public static string Normalize(StepKind kind, string? value)
    {
        var v = (value ?? string.Empty).Trim();
        switch (kind)
        {
            case StepKind.ClientAction:
                var byName = ClientSchedules.All.FirstOrDefault(a => a.Action.Equals(v, StringComparison.OrdinalIgnoreCase));
                return byName?.ScheduleId ?? ClientSchedules.All.FirstOrDefault(a => a.ScheduleId.Equals(v, StringComparison.OrdinalIgnoreCase))?.ScheduleId
                    ?? throw new ArgumentException($"'{v}' is not a known client action.");
            case StepKind.RestartDevice:
                return string.Empty;
            case StepKind.WaitForDevice:
                return Number(v, 1, 120, "Minutes").ToString(CultureInfo.InvariantCulture);
            case StepKind.Wait:
                return Number(v, 1, 3600, "Seconds").ToString(CultureInfo.InvariantCulture);
            case StepKind.StartService or StepKind.StopService or StepKind.RestartService:
                return DeviceText.ServiceName(v);
            case StepKind.RunCommand:
                if (v.Length == 0) throw new ArgumentException("A command line is required.");
                if (v.Length > 1000) throw new ArgumentException("The command line is too long (1000 characters at most).");
                if (v.Any(char.IsControl)) throw new ArgumentException("The command line cannot contain line breaks or control characters.");
                return v;
            case StepKind.CheckFreeDisk:
                var m = DiskRx().Match(v);
                if (!m.Success) throw new ArgumentException("Use a drive and a number of GB, for example C: 10.");
                return $"{char.ToUpperInvariant(m.Groups[1].Value[0])}: {int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)}";
            default:
                throw new ArgumentException($"Unknown step kind '{kind}'.");
        }
    }

    private static int Number(string v, int min, int max, string what) =>
        int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max
            ? n : throw new ArgumentException($"{what} must be a whole number from {min} to {max}.");

    /// <summary>The value as shown to people, for example the schedule's name instead of its ID.</summary>
    public static string ParameterText(StepKind kind, string parameter) => kind switch
    {
        StepKind.ClientAction => ClientSchedules.All.FirstOrDefault(a => a.ScheduleId.Equals(parameter, StringComparison.OrdinalIgnoreCase))?.Action ?? parameter,
        StepKind.WaitForDevice => $"up to {parameter} min",
        StepKind.Wait => $"{parameter} s",
        StepKind.CheckFreeDisk => DiskText(parameter),
        _ => parameter,
    };

    private static string DiskText(string parameter)
    {
        var m = DiskRx().Match(parameter);
        return m.Success ? $"{m.Groups[1].Value} at least {m.Groups[2].Value} GB free" : parameter;
    }

    public static string Describe(WorkflowStep s)
    {
        var text = ParameterText(s.Kind, s.Parameter);
        return text.Length == 0 ? KindLabel(s.Kind) : $"{KindLabel(s.Kind)}: {text}";
    }

    public static Risk StepRisk(StepKind kind) => kind switch
    {
        StepKind.RestartDevice or StepKind.RunCommand => Risk.Destructive,
        StepKind.ClientAction or StepKind.StartService or StepKind.StopService or StepKind.RestartService => Risk.Change,
        _ => Risk.Read,
    };

    /// <summary>The highest risk of any step, so one restart makes the whole workflow ask for a typed confirmation.</summary>
    public static Risk WorkflowRisk(Workflow w) => w.Steps.Select(s => StepRisk(s.Kind)).DefaultIfEmpty(Risk.Read).Max();

    public static string ValidName(string? name)
    {
        var n = (name ?? string.Empty).Trim();
        if (!NameRx().IsMatch(n) || n.EndsWith('.') || Reserved.Contains(n.Split('.')[0], StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Use 1 to 60 letters, numbers, spaces and - _ . ( ) characters, starting with a letter or number.");
        return n;
    }

    /// <summary>Problems that stop a workflow from running. An empty list means it is safe to hand to the runner.</summary>
    public static IReadOnlyList<string> Problems(Workflow w)
    {
        var list = new List<string>();
        try { ValidName(w.Name); } catch (ArgumentException ex) { list.Add(ex.Message); }
        if (w.Steps.Count == 0) list.Add("The workflow has no steps.");
        if (w.Steps.Count > MaxSteps) list.Add($"A workflow can have {MaxSteps} steps at most.");
        for (var i = 0; i < w.Steps.Count; i++)
        {
            try
            {
                var s = w.Steps[i];
                if (Normalize(s.Kind, s.Parameter) != s.Parameter) list.Add($"Step {i + 1}: the value is not in its normal form.");
            }
            catch (ArgumentException ex) { list.Add($"Step {i + 1}: {ex.Message}"); }
        }
        return list;
    }

    /// <summary>The same steps with every value normalized; throws for a step that is not valid.</summary>
    public static Workflow Normalized(Workflow w) =>
        w with { Name = ValidName(w.Name), Description = (w.Description ?? string.Empty).Trim(), Steps = w.Steps.Select(s => s with { Parameter = Normalize(s.Kind, s.Parameter) }).ToList() };

    public static string FileName(string name) => ValidName(name) + ".json";
}

/// <summary>Built-in starting points, saved on request. They only use the same step kinds anyone can pick.</summary>
public static class WorkflowSamples
{
    private static WorkflowStep Action(string name) => new(StepKind.ClientAction, ClientSchedules.All.First(a => a.Action == name).ScheduleId);

    public static IReadOnlyList<Workflow> All { get; } =
    [
        new("Refresh client policy and inventory", "Pulls new policy, then sends fresh inventory and runs an update scan.",
        [
            Action("Machine Policy Retrieval & Evaluation"),
            new(StepKind.Wait, "30", OnFailure.Continue),
            Action("Hardware Inventory"),
            Action("Software Inventory"),
            Action("Software Updates Scan"),
        ]),
        new("Restart and check back in", "Restarts the device, waits for it to answer again, then refreshes policy.",
        [
            new(StepKind.RestartDevice),
            new(StepKind.WaitForDevice, "20"),
            Action("Machine Policy Retrieval & Evaluation"),
        ]),
        new("Restart the client service", "Restarts the Configuration Manager client service and re-evaluates policy.",
        [
            new(StepKind.RestartService, "CcmExec"),
            new(StepKind.Wait, "20", OnFailure.Continue),
            Action("Machine Policy Retrieval & Evaluation"),
        ]),
        new("Patch scan then restart", "Needs 10 GB free, scans for updates, evaluates deployments, then restarts the device.",
        [
            new(StepKind.CheckFreeDisk, "C: 10"),
            Action("Software Updates Scan"),
            Action("Software Updates Deployment Evaluation"),
            new(StepKind.Wait, "60", OnFailure.Continue),
            new(StepKind.RestartDevice),
            new(StepKind.WaitForDevice, "20", OnFailure.Continue),
        ]),
    ];
}

/// <summary>Where workflows live and how they are read and written.</summary>
public static class WorkflowStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>AZR_WORKFLOW_DIR, else %LOCALAPPDATA%\AZR-RightClickTools\Workflows.</summary>
    public static string Directory()
    {
        var env = Environment.GetEnvironmentVariable("AZR_WORKFLOW_DIR");
        if (!string.IsNullOrEmpty(env)) return env;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(local) ? Path.Combine(Path.GetTempPath(), "AZR-RightClickTools", "Workflows") : Path.Combine(local, "AZR-RightClickTools", "Workflows");
    }

    /// <summary>One JSON object per line, for the run history.</summary>
    public static readonly JsonSerializerOptions JsonLine = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(Workflow w) => JsonSerializer.Serialize(w, Json);

    /// <summary>Parses and normalizes one workflow; a file that is not valid is refused with the reason.</summary>
    public static Workflow Parse(string json)
    {
        Workflow? w;
        try { w = JsonSerializer.Deserialize<Workflow>(json, Json); }
        catch (JsonException ex) { throw new ArgumentException($"Not a workflow file: {ex.Message}"); }
        if (w is null) throw new ArgumentException("Not a workflow file.");
        w = w with { Steps = w.Steps ?? [], Description = w.Description ?? string.Empty };
        var normalized = WorkflowText.Normalized(w);
        return normalized;
    }

    public static string Save(Workflow w, string? directory = null)
    {
        var n = WorkflowText.Normalized(w);
        var dir = directory ?? Directory();
        System.IO.Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, WorkflowText.FileName(n.Name));
        File.WriteAllText(path, ToJson(n));
        return path;
    }

    public static bool Delete(string name, string? directory = null)
    {
        var path = Path.Combine(directory ?? Directory(), WorkflowText.FileName(name));
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    /// <summary>Every workflow in the folder, by name. A file that cannot be read is reported in Errors and does not stop the rest.</summary>
    public static (IReadOnlyList<(Workflow Workflow, DateTime Changed)> Workflows, IReadOnlyList<string> Errors) List(string? directory = null)
    {
        var dir = directory ?? Directory();
        var ok = new List<(Workflow, DateTime)>();
        var errors = new List<string>();
        if (!System.IO.Directory.Exists(dir)) return (ok, errors);
        foreach (var file in System.IO.Directory.EnumerateFiles(dir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try { ok.Add((Parse(File.ReadAllText(file)), File.GetLastWriteTime(file))); }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { errors.Add($"{Path.GetFileName(file)}: {ex.Message}"); }
        }
        return (ok.OrderBy(w => w.Item1.Name, StringComparer.OrdinalIgnoreCase).ToList(), errors);
    }

    public static Workflow? Find(string name, string? directory = null)
    {
        var path = Path.Combine(directory ?? Directory(), WorkflowText.FileName(name));
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
    }
}

public interface IWorkflowExecutor
{
    /// <summary>Runs one step on one device. Returns a short message, or throws to fail the step.</summary>
    Task<string?> ExecuteAsync(string device, WorkflowStep step, CancellationToken ct);
}

/// <summary>Reports what each step would do and changes nothing.</summary>
public sealed class DryRunExecutor : IWorkflowExecutor
{
    public Task<string?> ExecuteAsync(string device, WorkflowStep step, CancellationToken ct) => Task.FromResult<string?>("Dry run: not run.");
}

public sealed record StepResult(
    DateTime Time, string Workflow, string Device, int Step, string Action, string Outcome, string? Message, double Seconds, string Mode);

public static class WorkflowRunner
{
    public const string Succeeded = "Succeeded", Failed = "Failed", Skipped = "Skipped", Cancelled = "Cancelled";

    /// <summary>Device names from free text: one per line, or separated by commas, semicolons or spaces. Every name is validated.</summary>
    public static IReadOnlyList<string> ParseDevices(string? text, int max = 500)
    {
        var names = Regex.Split(text ?? string.Empty, @"[\s,;]+").Where(s => s.Length > 0).Select(s => Validation.ComputerName(s))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0) throw new ArgumentException("Enter at least one device name.");
        if (names.Count > max) throw new ArgumentException($"At most {max} devices can be used in one run.");
        return names;
    }

    /// <summary>
    /// Runs the steps in order on every device, up to <paramref name="parallel"/> devices at once. A failed step stops that
    /// device (or not, per step); later steps are recorded as skipped. Cancelling marks what has not run as cancelled.
    /// </summary>
    public static async Task<IReadOnlyList<StepResult>> RunAsync(Workflow workflow, IReadOnlyList<string> devices, IWorkflowExecutor executor, int parallel,
        bool dryRun, Action<StepResult>? progress, CancellationToken ct, Func<DateTime>? now = null)
    {
        var problems = WorkflowText.Problems(workflow);
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems));
        if (devices.Count == 0) throw new ArgumentException("Enter at least one device name.");
        var clock = now ?? (() => DateTime.Now);
        var mode = dryRun ? "Dry run" : "Live";
        using var gate = new SemaphoreSlim(Math.Clamp(parallel, 1, 50));

        async Task<List<StepResult>> RunDevice(string device)
        {
            var results = new List<StepResult>();
            void Add(int i, string outcome, string? message, double seconds)
            {
                var r = new StepResult(clock(), workflow.Name, device, i + 1, WorkflowText.Describe(workflow.Steps[i]), outcome, message, Math.Round(seconds, 1), mode);
                results.Add(r);
                progress?.Invoke(r);
            }
            string? stoppedBecause = null;
            await gate.WaitAsync(CancellationToken.None);
            try
            {
                for (var i = 0; i < workflow.Steps.Count; i++)
                {
                    if (stoppedBecause is not null) { Add(i, Skipped, stoppedBecause, 0); continue; }
                    if (ct.IsCancellationRequested) { Add(i, Cancelled, "The run was cancelled.", 0); continue; }
                    var step = workflow.Steps[i];
                    var started = DateTime.UtcNow;
                    try
                    {
                        var message = await executor.ExecuteAsync(device, step, ct);
                        Add(i, Succeeded, message, (DateTime.UtcNow - started).TotalSeconds);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        Add(i, Cancelled, "The run was cancelled.", (DateTime.UtcNow - started).TotalSeconds);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        Add(i, Failed, ex.Message, (DateTime.UtcNow - started).TotalSeconds);
                        if (step.OnFailure == OnFailure.Stop) stoppedBecause = $"Skipped because step {i + 1} failed.";
                    }
                }
            }
            finally { gate.Release(); }
            return results;
        }

        var all = await Task.WhenAll(devices.Select(RunDevice));
        return all.SelectMany(r => r).ToList();
    }

    /// <summary>Devices that finished every step without a failure, skip or cancel, and devices that did not.</summary>
    public static (int Devices, int Succeeded, int Failed) Summary(IEnumerable<StepResult> results)
    {
        var byDevice = results.GroupBy(r => r.Device, StringComparer.OrdinalIgnoreCase).ToList();
        var ok = byDevice.Count(g => g.All(r => r.Outcome == Succeeded));
        return (byDevice.Count, ok, byDevice.Count - ok);
    }

    public static Outcome AuditOutcome(IReadOnlyList<StepResult> results)
    {
        if (results.Any(r => r.Outcome == Cancelled)) return Outcome.Cancelled;
        var (_, ok, failed) = Summary(results);
        return failed == 0 ? Outcome.Success : ok == 0 ? Outcome.Failure : Outcome.Partial;
    }

    public static IReadOnlyList<ChartSpec> Charts(IReadOnlyCollection<StepResult> rows) =>
    [
        new("Steps",
        [
            new("Succeeded", rows.Count(r => r.Outcome == Succeeded), Palette.Green),
            new("Failed", rows.Count(r => r.Outcome == Failed), Palette.Red),
            new("Skipped or cancelled", rows.Count(r => r.Outcome is Skipped or Cancelled), Palette.Amber),
        ]),
    ];
}

/// <summary>Step results, one JSON line each, next to the audit log.</summary>
public static class WorkflowHistory
{
    private static string File_(string dir, DateTime when) => Path.Combine(dir, $"workflow-runs-{when:yyyyMM}.jsonl");

    /// <summary>Appends the results. A failure is returned for the status bar and never stops a run.</summary>
    public static string? Append(IEnumerable<StepResult> results, string? directory = null)
    {
        try
        {
            var dir = directory ?? Audit.LogDirectory();
            Directory.CreateDirectory(dir);
            var lines = results.Select(r => JsonSerializer.Serialize(r, WorkflowStore.JsonLine));
            File.AppendAllLines(File_(dir, DateTime.Now), lines);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>The newest results first, from the latest month files, at most <paramref name="max"/> rows.</summary>
    public static List<StepResult> Read(string? directory = null, int max = 1000)
    {
        var dir = directory ?? Audit.LogDirectory();
        var rows = new List<StepResult>();
        if (!Directory.Exists(dir)) return rows;
        var options = WorkflowStore.JsonLine;
        foreach (var file in Directory.EnumerateFiles(dir, "workflow-runs-*.jsonl").OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string[] lines;
            try { lines = File.ReadAllLines(file); }
            catch (IOException) { continue; }
            // Within a run the steps are in order; keep that while putting the newest run first.
            var fileRows = new List<StepResult>();
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try { if (JsonSerializer.Deserialize<StepResult>(line, options) is { } r) fileRows.Add(r); }
                catch (JsonException) { /* a damaged line is skipped */ }
            }
            rows.AddRange(fileRows.OrderByDescending(r => r.Time).ThenBy(r => r.Device, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Step));
            if (rows.Count >= max) break;
        }
        return rows.Take(max).ToList();
    }
}

/// <summary>One line of the Workflows page.</summary>
public sealed record WorkflowRow(string Name, int Steps, string Risk, string Description, DateTime? Changed, [property: HiddenColumn] bool Unreadable = false);

/// <summary>One line of the Steps page. Step is the step itself, so a row can be found again by reference after the list changed.</summary>
public sealed record WorkflowStepRow(int Number, string Step, string Value, string IfItFails, string Risk, [property: HiddenColumn] WorkflowStep Source);

public static class WorkflowRows
{
    public static string RiskText(Risk r) => r switch { Risk.Destructive => "Restarts or runs commands", Risk.Change => "Changes settings", _ => "Read only" };

    public static WorkflowRow Row(Workflow w, DateTime? changed) =>
        new(w.Name, w.Steps.Count, RiskText(WorkflowText.WorkflowRisk(w)), w.Description, changed);

    public static IReadOnlyList<WorkflowRow> Rows(IReadOnlyList<(Workflow Workflow, DateTime Changed)> workflows, IReadOnlyList<string> errors) =>
        workflows.Select(w => Row(w.Workflow, w.Changed))
            .Concat(errors.Select(e =>
            {
                var at = e.IndexOf(": ", StringComparison.Ordinal);
                return new WorkflowRow(at > 0 ? e[..at] : e, 0, "Cannot be read", at > 0 ? e[(at + 2)..] : e, null, true);
            }))
            .ToList();

    public static IReadOnlyList<WorkflowStepRow> StepRows(Workflow w) =>
        w.Steps.Select((s, i) => new WorkflowStepRow(i + 1, WorkflowText.KindLabel(s.Kind), WorkflowText.ParameterText(s.Kind, s.Parameter),
            s.OnFailure == OnFailure.Stop ? "Stop this device" : "Carry on", WorkflowRows.RiskText(WorkflowText.StepRisk(s.Kind)), s)).ToList();

    public static IReadOnlyList<string> FailureLabels { get; } = ["Stop this device", "Carry on"];

    public static OnFailure ParseFailure(string label) => label == FailureLabels[1] ? OnFailure.Continue : OnFailure.Stop;
}
