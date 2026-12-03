using System.Text.Json;
using System.Text.Json.Serialization;

namespace Azr.Core;

public enum Risk { Read, Change, Destructive, Secret }

public enum Outcome { Success, Failure, Cancelled, Partial }

/// <summary>One audit line, same JSON-lines format and file as the PowerShell module (audit-yyyyMM.jsonl).</summary>
public sealed record AuditEntry(
    [property: JsonPropertyName("time")] string Time,
    [property: JsonPropertyName("user")] string User,
    [property: JsonPropertyName("machine")] string Machine,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("risk")] string Risk,
    [property: JsonPropertyName("outcome")] string Outcome,
    [property: JsonPropertyName("targetCount")] int TargetCount,
    [property: JsonPropertyName("targets")] IReadOnlyList<string> Targets,
    [property: JsonPropertyName("message"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message);

public static class Audit
{
    /// <summary>Directory shared with the PowerShell module: AZR_LOG_DIR, else %LOCALAPPDATA%\AZR-RightClickTools\Logs.</summary>
    public static string LogDirectory()
    {
        var env = Environment.GetEnvironmentVariable("AZR_LOG_DIR");
        if (!string.IsNullOrEmpty(env)) return env;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(local) ? Path.Combine(Path.GetTempPath(), "AZR-RightClickTools") : Path.Combine(local, "AZR-RightClickTools", "Logs");
    }

    public static AuditEntry Create(string action, IEnumerable<string> targets, Risk risk, Outcome outcome, string? message = null, DateTime? utcNow = null)
    {
        var t = targets.Where(s => !string.IsNullOrEmpty(s)).ToList();
        return new AuditEntry((utcNow ?? DateTime.UtcNow).ToString("o"), $@"{Environment.UserDomainName}\{Environment.UserName}", Environment.MachineName,
            action, risk.ToString(), outcome.ToString(), t.Count, t, message);
    }

    public static string ToJsonLine(AuditEntry e) => JsonSerializer.Serialize(e);

    /// <summary>Appends the entry. Audit failures never stop the action; they are returned for the status bar.</summary>
    public static string? Write(AuditEntry e, string? directory = null)
    {
        try
        {
            var dir = directory ?? LogDirectory();
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, $"audit-{DateTime.Now:yyyyMM}.jsonl"), ToJsonLine(e) + Environment.NewLine);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }
}
