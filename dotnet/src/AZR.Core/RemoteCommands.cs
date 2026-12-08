using System.Text;
using System.Text.RegularExpressions;

namespace Azr.Core;

/// <summary>A tool to start on this computer: the file, its arguments, and whether Windows should pick the program (for .msc files).</summary>
public sealed record LaunchSpec(string File, IReadOnlyList<string> Arguments, bool ShellExecute = false);

/// <summary>
/// The fixed command lines the quick actions start on a device and the tools they open locally. Free text only enters through a value that is
/// checked here first, so no quoting, expansion or pipe syntax can get into a command. Same templates as the PowerShell module.
/// </summary>
public static partial class RemoteCommands
{
    [GeneratedRegex(@"^[\p{L}\p{N} .,:;!?()\-_'/]+$")]
    private static partial Regex MessageRx();

    /// <summary>Message text for msg.exe and shutdown /c: letters, digits, spaces and . , : ; ! ? ( ) - _ ' / only.</summary>
    public static string MessageText(string? text, int maxLength = 250)
    {
        var t = (text ?? string.Empty).Trim();
        if (t.Length < 1 || t.Length > maxLength) throw new ArgumentException($"Message must be 1 to {maxLength} characters.");
        if (!MessageRx().IsMatch(t)) throw new ArgumentException("Message may only contain letters, digits, spaces and . , : ; ! ? ( ) - _ ' /");
        return t;
    }

    public static int CacheSizeMb(string? text) =>
        int.TryParse((text ?? string.Empty).Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 1_048_576
            ? n : throw new ArgumentException($"'{text}' is not a valid cache size (1 to 1048576 MB).");

    /// <summary>The command line for a <see cref="QuickKind.Command"/> action (or ccmrepair.exe for the repair fallback). <paramref name="text"/> is the message for SendNotification.</summary>
    public static string Command(string id, string windowsDirectory, string? text = null, int delaySeconds = 60)
    {
        var win = DeviceText.TrimDirectory(windowsDirectory);
        if (delaySeconds is < 0 or > 86400) throw new ArgumentException("The delay must be between 0 and 86400 seconds.");
        switch (id)
        {
            case "ClientHealthCheck":
                return $"\"{win}\\System32\\schtasks.exe\" /Run /TN \"\\Microsoft\\Configuration Manager\\Configuration Manager Health Evaluation\"";
            case "ClearClientCache":
            {
                // Fixed script with no inputs: deletes every cache element the client allows to be deleted.
                const string script = "$m = New-Object -ComObject UIResource.UIResourceMgr; $c = $m.GetCacheInfo(); $c.GetCacheElements() | ForEach-Object { $c.DeleteCacheElement($_.CacheElementID) }";
                return $"\"{win}\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\" -NoProfile -NonInteractive -EncodedCommand {Convert.ToBase64String(Encoding.Unicode.GetBytes(script))}";
            }
            case "UninstallClient": return $"\"{win}\\ccmsetup\\ccmsetup.exe\" /uninstall";
            case "RepairClient": return $"\"{win}\\CCM\\ccmrepair.exe\"";
            case "GpUpdate": return $"\"{win}\\System32\\gpupdate.exe\" /force";
            case "AbortShutdown": return $"\"{win}\\System32\\shutdown.exe\" /a";
            case "SendNotification": return $"\"{win}\\System32\\msg.exe\" * /TIME:300 \"{MessageText(text)}\"";
            case "Restart": return $"\"{win}\\System32\\shutdown.exe\" /r /t {delaySeconds} /c \"{MessageText(text ?? "This computer will restart for maintenance", 120)}\" /d p:4:1";
            case "Shutdown": return $"\"{win}\\System32\\shutdown.exe\" /s /t {delaySeconds} /c \"{MessageText(text ?? "This computer will shut down for maintenance", 120)}\" /d p:4:1";
            default: throw new ArgumentException($"'{id}' does not start a command on the device.");
        }
    }

    /// <summary>The tool a <see cref="QuickKind.Launch"/> action opens for a device. The name must be a plain hostname.</summary>
    public static LaunchSpec Launch(string id, string computer)
    {
        var name = Validation.ComputerName(computer);
        return id switch
        {
            "Rdp" => new("mstsc.exe", [$"/v:{name}"]),
            "RdpAdmin" => new("mstsc.exe", [$"/v:{name}", "/admin"]),
            "BrowseC" => new("explorer.exe", [$"\\\\{name}\\C$"]),
            "ClientLogs" => new("explorer.exe", [$"\\\\{name}\\C$\\Windows\\CCM\\Logs"]),
            // The one tool that is PowerShell by nature: an interactive remoting session. The name was validated above, so embedding it is safe.
            "RemoteShell" => new("powershell.exe", ["-NoExit", "-NoProfile", "-Command", $"Enter-PSSession -ComputerName '{name}'"]),
            "ComputerManagement" => new("compmgmt.msc", [$"/computer:{name}"], ShellExecute: true),
            _ => throw new ArgumentException($"'{id}' does not open a local tool."),
        };
    }
}
