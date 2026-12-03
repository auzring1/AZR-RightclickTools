using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>Readable text for ConfigMgr client SDK codes (root\ccm\ClientSDK, root\ccm\dcm).</summary>
public static partial class ClientSdkText
{
    private static readonly Dictionary<int, string> Evaluation = new()
    {
        [0] = "None", [1] = "Available", [2] = "Submitted", [3] = "Detecting", [4] = "Pre-download", [5] = "Downloading",
        [6] = "Waiting to install", [7] = "Installing", [8] = "Pending soft reboot", [9] = "Pending hard reboot",
        [10] = "Waiting for reboot", [11] = "Verifying", [12] = "Install complete", [13] = "Error", [14] = "Waiting retry",
        [15] = "Waiting for install window", [16] = "Waiting user logon", [17] = "Waiting user logoff",
        [18] = "Waiting job user logon", [19] = "Waiting user reconnect", [20] = "Pending user logoff",
        [21] = "Pending update", [22] = "Waiting retry", [23] = "Waiting for service window", [24] = "Waiting for update",
        [25] = "Waiting for retry", [26] = "Waiting for reboot", [27] = "Download complete",
    };

    public static string? EvaluationState(int? code) => code is null ? null : Evaluation.TryGetValue(code.Value, out var t) ? t : $"State {code}";

    [GeneratedRegex("([a-z])([A-Z])")]
    private static partial Regex CamelSplit();

    public static string InstallState(string? value) => string.IsNullOrEmpty(value) || value == "Unknown"
        ? "Unknown"
        : value == "NotInstalled" ? "Not installed" : CamelSplit().Replace(value, "$1 $2");

    /// <summary>SMS_DesiredConfiguration.Status; unknown codes stay visible.</summary>
    public static string BaselineStatus(int? code) => code switch
    {
        null => "Unknown",
        0 => "Non-compliant",
        1 => "Compliant",
        2 => "Submitted",
        3 => "Unknown",
        4 => "Detecting",
        5 => "Not evaluated",
        _ => $"Status {code}",
    };
}
