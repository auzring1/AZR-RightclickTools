namespace Azr.Core;

/// <summary>Sample rows for --demo (previews and CI screenshots). Deterministic, no network.</summary>
public static class DemoData
{
    public static List<RscApplication> Applications() =>
    [
        new("Citrix Workspace 2203", "Citrix", "22.3.2000", "Installed", "None", null, "Device", "ScopeId_A/Application_1", "4"),
        new("Google Chrome 147", "Google", "147.0.7727", "Not installed", "Available", null, "Device", "ScopeId_A/Application_2", "12"),
        new("Adobe Acrobat Reader DC", "Adobe", "25.001", "Installed", "None", null, "Device", "ScopeId_A/Application_3", "7"),
        new("7-Zip 24.08", "Igor Pavlov", "24.08", "Not installed", "Available", null, "User", "ScopeId_A/Application_4", "2"),
        new("Microsoft 365 Apps", "Microsoft", "16.0.18227", "Installed", "None", null, "Device", "ScopeId_A/Application_5", "31"),
        new("Notepad++ 8.7", "Notepad++ Team", "8.7.1", "Not installed", "Error", new DateTime(2026, 12, 5, 18, 0, 0), "Device", "ScopeId_A/Application_6", "3"),
    ];

    public static List<RscUpdate> Updates() =>
    [
        new("2026-11 Cumulative Update for Windows 11 24H2 (KB5068861)", "5068861", "Microsoft", "Waiting to install", 0, new DateTime(2026, 12, 6, 22, 0, 0), "0b1f6f2c-1234-4c1a-9d3e-0123456789ab"),
        new("2026-11 .NET 10.0.1 Security Update", "5069101", "Microsoft", "Downloading", 45, null, "6f2c0b1f-1234-4c1a-9d3e-0123456789ac"),
        new("Security Intelligence Update for Microsoft Defender", "2267602", "Microsoft", "Available", 0, null, "2c0b1f6f-1234-4c1a-9d3e-0123456789ad"),
    ];

    public static List<RscProgram> Programs() =>
    [
        new("Windows 11 24H2 In-place Upgrade", "P0100042", "*", null, null, "Task sequence"),
        new("Dell Command Update", "P0100017", "Install", new DateTime(2026, 11, 20, 9, 12, 0), "Succeeded", "Package"),
    ];

    public static List<RscBaseline> Baselines() =>
    [
        new("Workstation Security Baseline", "12", "Compliant", new DateTime(2026, 12, 3, 6, 0, 0)),
        new("BitLocker Policy", "4", "Non-compliant", new DateTime(2026, 12, 3, 6, 0, 0)),
        new("Defender Exclusions", "2", "Compliant", new DateTime(2026, 12, 2, 6, 0, 0)),
    ];

    public static List<LapsRow> Laps(DateTime now)
    {
        var rows = new List<LapsRow>();
        string[] os = ["Windows 11 Enterprise", "Windows 10 Enterprise", "Windows Server 2022 Standard"];
        for (var i = 1; i <= 28; i++)
        {
            long? win = i % 4 == 0 ? null : now.AddDays(i % 7 == 0 ? 60 : (i % 5) * 6 + 1).ToFileTime();
            long? leg = i % 4 == 0 && i % 8 != 0 ? now.AddDays(i % 3 == 0 ? -3 : 12).ToFileTime() : null;
            var c = new LapsAdComputer($"WS-{i:D4}", $"CN=WS-{i:D4},OU=Workstations,DC=contoso,DC=com", win, leg,
                now.AddDays(-i), os[i % os.Length], "10.0");
            rows.Add(LapsDashboard.Classify(c, now));
        }
        return rows.OrderBy(r => r.State).ThenBy(r => r.Name).ToList();
    }
}
