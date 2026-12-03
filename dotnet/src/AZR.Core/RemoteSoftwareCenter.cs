namespace Azr.Core;

public sealed record RscApplication(string? Name, string? Publisher, string? Version, string InstallState, string? Evaluation,
    DateTime? Deadline, string Scope, [property: HiddenColumn] string Id, [property: HiddenColumn] string Revision)
{
    [HiddenColumn] public bool IsMachineTarget => Scope == "Device";
}

public sealed record RscUpdate(string? Name, string? Article, string? Publisher, string? State, int? Percent, DateTime? Deadline, [property: HiddenColumn] string UpdateId);

public sealed record RscProgram(string? Name, string? PackageId, string? Program, DateTime? LastRun, string? LastResult, string? Description);

public sealed record RscBaseline(string? Name, string? Version, string Status, DateTime? LastEvaluated);

/// <summary>Checks the identifiers that are passed back to CCM_Application / CCM_SoftwareUpdatesManager.</summary>
public static class RscIds
{
    public static string ApplicationId(string id) =>
        id.Length is > 0 and <= 200 && id.All(ch => char.IsAsciiLetterOrDigit(ch) || "_-./{}".Contains(ch)) ? id : throw new ArgumentException($"Invalid application id '{id}'");

    public static string Revision(string revision) =>
        revision.Length is > 0 and <= 9 && revision.All(char.IsAsciiDigit) ? revision : throw new ArgumentException($"Invalid revision '{revision}'");

    public static string UpdateId(string id) => Guid.TryParse(id, out _) ? id : throw new ArgumentException($"Invalid update id '{id}'");
}
