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

    public static List<InfoRow> SystemOverview() =>
    [
        new("Device", "Name", "DEMO-PC01"), new("Device", "Manufacturer", "Contoso Devices"), new("Device", "Model", "ProBook 640 G11"),
        new("Device", "Serial number", "5CG41207QX"), new("Device", "Signed-in user", @"CONTOSO\jdoe"),
        new("Windows", "Edition", "Microsoft Windows 11 Enterprise"), new("Windows", "Build", "26100.7171"), new("Windows", "Last boot", "12/1/2026 7:58 AM"),
        new("Windows", "Uptime", "2d 3h 44m"), new("Hardware", "Processor", "Intel(R) Core(TM) Ultra 7 165U"), new("Hardware", "Memory", "32 GB"),
        new("Network", "IP address", "10.20.14.87"), new("Network", "MAC address", "3C:52:82:11:9A:0F"),
    ];

    public static List<DiskRow> Disks() => [new("C:", "Windows", "NTFS", 475.8, 211.4), new("D:", "Data", "NTFS", 931.5, 102.6)];

    public static List<SoftwareRow> Software() =>
    [
        new("7-Zip 24.08 (x64)", "24.08", "Igor Pavlov", "native", null),
        new("Google Chrome", "147.0.7727.56", "Google LLC", "native", "{4E1A0C2B-9A47-3F2E-8C0D-6B3F1E2A9C71}"),
        new("Microsoft 365 Apps for enterprise", "16.0.18227.20162", "Microsoft Corporation", "native", null),
        new("Microsoft Visual C++ 2015-2022 Redistributable (x86)", "14.44.35211", "Microsoft Corporation", "x86", "{0A9C1E7B-5D3F-4B2A-8E6C-1F7D9B3A2C05}"),
        new("Notepad++ (64-bit x64)", "8.7.1", "Notepad++ Team", "native", null),
    ];

    public static List<ServiceRow> Services() =>
    [
        new("BITS", "Background Intelligent Transfer Service", "Running", "Manual", "LocalSystem"),
        new("CcmExec", "SMS Agent Host", "Running", "Auto", "LocalSystem"),
        new("Spooler", "Print Spooler", "Stopped", "Disabled", "LocalSystem"),
        new("WinDefend", "Microsoft Defender Antivirus Service", "Running", "Auto", "LocalSystem"),
        new("wuauserv", "Windows Update", "Running", "Manual", "LocalSystem"),
    ];

    public static List<ClientActionRow> ClientActions() => ClientSchedules.All.ToList();

    public static List<InfoRow> ClientOverview() =>
    [
        new("Client", "Version", "5.00.9132.1011"), new("Client", "Client ID", "GUID:6B2E1F0A-3C4D-4E5F-8A9B-0C1D2E3F4A5B"),
        new("Client", "Site", "ABC"), new("Client", "Management point", "SCCM01.contoso.com"), new("Client", "Pending restart", "No"),
        new("Cache", "Location", @"C:\Windows\ccmcache"), new("Cache", "Size", "10,240 MB"), new("Cache", "In use", "3,412 MB"),
    ];

    public static List<CacheItemRow> CacheItems() =>
    [
        new(@"C:\Windows\ccmcache\1", "Content_8c1d1e0f-1d2b-4b7d-9e3c-5a0e9d1f2b3c", "1", 1240.5, 0, new DateTime(2026, 11, 28, 10, 2, 0)),
        new(@"C:\Windows\ccmcache\2", "Content_0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "4", 2048.0, 1, new DateTime(2026, 12, 2, 16, 40, 0)),
        new(@"C:\Windows\ccmcache\3", "Content_1a2b3c4d-5e6f-7081-92a3-b4c5d6e7f809", "2", 123.9, 0, new DateTime(2026, 11, 14, 8, 15, 0)),
    ];

    public static List<InfoRow> SecurityOverview() =>
    [
        new("Defender", "Antivirus", "On"), new("Defender", "Real-time protection", "On"), new("Defender", "Tamper protection", "On"),
        new("Defender", "Signatures", "1.441.512.0 (12/3/2026 6:12 AM)"), new("Defender", "Last quick scan", "0 day(s) ago"),
        new("Firewall", "Domain", "True"), new("Firewall", "Private", "True"), new("Firewall", "Public", "True"),
        new("Boot", "Firmware", "UEFI"), new("Boot", "Secure Boot", "On"), new("Boot", "TPM", "Present, enabled, version 2.0"),
        new("Device Guard", "Virtualization-based security", "Running"), new("Device Guard", "Running services", "Credential Guard, Memory integrity (HVCI)"),
        new("BitLocker", "C:", "On, fully encrypted, XTS-AES 128"),
    ];

    public static List<BitLockerVolumeRow> BitLockerVolumes() =>
    [
        new("C:", "On", "Fully encrypted", 100, "XTS-AES 128", "TPM, Recovery password", true),
        new("D:", "Off", "Fully decrypted", 0, "None", "", false),
    ];

    public static List<FirewallProfileRow> FirewallProfiles() =>
    [
        new("Domain", "True", "Block", "Allow"), new("Private", "True", "Block", "Allow"), new("Public", "True", "Block", "Allow"),
    ];

    public static List<SecretItem> Secrets(string kind) => kind == "laps"
        ? [new("Windows LAPS (AD)", "Account LocalAdmin", new DateTime(2026, 11, 26, 3, 14, 0), new DateTime(2026, 12, 26, 3, 14, 0), "Demo-Only-Not-A-Real-Password-7Q!")]
        : [new("Active Directory", "Key ID 4F2C9A71-0B3D-4E6F-8A1C-2D3E4F5A6B7C", new DateTime(2026, 3, 9, 14, 2, 0), null, "000000-111111-222222-333333-444444-555555-666666-777777")];

    public static List<FileRow> Files(string path)
    {
        var t = new DateTime(2026, 12, 3, 9, 41, 0);
        FileRow F(string name, long bytes, int minutes) =>
            new(name, name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) ? "LOG file" : "File", RemotePaths.Size(bytes), t.AddMinutes(-minutes), "A", RemotePaths.Combine(path, name), false, bytes);
        return
        [
            new("SMSCache", "Folder", "", t.AddDays(-12), "", RemotePaths.Combine(path, "SMSCache"), true, 0),
            F("AppDiscovery.log", 1_245_184, 3), F("AppEnforce.log", 884_736, 9), F("CAS.log", 512_000, 41), F("ccmexec.log", 2_621_440, 1),
            F("ContentTransferManager.log", 331_776, 41), F("DataTransferService.log", 1_048_576, 40), F("execmgr.log", 204_800, 120),
            F("LocationServices.log", 716_800, 15), F("PolicyAgent.log", 1_572_864, 6), F("UpdatesDeployment.log", 942_080, 25),
            F("WUAHandler.log", 286_720, 26),
        ];
    }

    public static List<RegistryRow> Registry(string path)
    {
        var p = RegPath.Parse(path);
        RegistryRow K(string name) => new(name, "Key", "", p.Child(name).ToString(), true, null);
        RegistryRow V(string name, RegKind kind, object value) =>
            new(name, RegistryText.KindName(kind), RegistryText.Format(kind, value), p.ToString(), false, kind, RegistryText.EditText(kind, value));
        return
        [
            K("Compliance"), K("Inventory"), K("Software Distribution"), K("Status"),
            V("(Default)", RegKind.String, "") with { Data = "(value not set)" },
            V("AssignedSiteCode", RegKind.String, "ABC"),
            V("ClientAlwaysOnInternet", RegKind.DWord, 0u),
            V("LastInstallTime", RegKind.QWord, 134088211200000000UL),
            V("ProductVersion", RegKind.String, "5.00.9132.1011"),
            V("SmsSlp", RegKind.MultiString, new[] { "SCCM01.contoso.com", "SCCM02.contoso.com" }),
            V("Signature", RegKind.Binary, new byte[] { 0x41, 0x5a, 0x52, 0x00, 0x01, 0x02, 0xfe }),
        ];
    }

    public static List<EventRow> Events(string log)
    {
        var t = new DateTime(2026, 12, 3, 9, 30, 0);
        EventRow E(int min, string level, string source, int id, string msg) => new(t.AddMinutes(-min), level, source, id, EventQueryBuilder.FirstLine(msg), msg, log);
        return
        [
            E(2, "Error", "Service Control Manager", 7031, "The Print Spooler service terminated unexpectedly. It has done this 1 time(s). The following corrective action will be taken in 5000 milliseconds: Restart the service."),
            E(14, "Warning", "Microsoft-Windows-Time-Service", 129, "NtpClient was unable to set a domain peer to use as a time source because of discovery error."),
            E(31, "Error", "Microsoft-Windows-WindowsUpdateClient", 20, "Installation Failure: Windows failed to install the following update with error 0x80070643: 2026-11 .NET 10.0.1 Security Update."),
            E(58, "Warning", "Microsoft-Windows-DNS-Client", 1014, "Name resolution for the name wpad timed out after none of the configured DNS servers responded."),
            E(75, "Critical", "Microsoft-Windows-Kernel-Power", 41, "The system has rebooted without cleanly shutting down first. This error could be caused if the system stopped responding, crashed, or lost power unexpectedly."),
            E(122, "Warning", "Microsoft-Windows-DNS-Client", 1014, "Name resolution for the name contoso.com timed out after none of the configured DNS servers responded."),
            E(190, "Error", "Service Control Manager", 7000, "The Contoso Agent service failed to start due to the following error: The system cannot find the file specified."),
            E(260, "Warning", "Microsoft-Windows-GroupPolicy", 1085, "Windows failed to apply the Group Policy Drive Maps settings."),
            E(300, "Warning", "Microsoft-Windows-DNS-Client", 1014, "Name resolution for the name sccm01.contoso.com timed out."),
        ];
    }

    public static List<EventLogInfoRow> EventLogs() =>
    [
        new("System", 41_208, "20 MB", new DateTime(2026, 12, 3, 9, 28, 0), true),
        new("Application", 18_904, "20 MB", new DateTime(2026, 12, 3, 9, 27, 0), true),
        new("Security", 120_334, "128 MB", new DateTime(2026, 12, 3, 9, 30, 0), true),
        new("Microsoft-Windows-TaskScheduler/Operational", 9_812, "10 MB", new DateTime(2026, 12, 3, 9, 15, 0), true),
        new("Microsoft-Windows-WindowsUpdateClient/Operational", 2_115, "1 MB", new DateTime(2026, 12, 3, 8, 59, 0), true),
    ];

    // ---------- console dashboards ----------

    private static readonly string[] DemoOs = ["Windows 11 Enterprise", "Windows 10 Enterprise", "Windows 11 Enterprise"];

    public static List<BitLockerRow> BitLocker()
    {
        var rows = new List<BitLockerRow>();
        for (var i = 1; i <= 40; i++)
        {
            InventoryVolume[] vols = i switch
            {
                _ when i % 13 == 0 => [],
                _ when i % 9 == 0 => [new("C:", 0, 0, 0)],
                _ when i % 11 == 0 => [new("C:", 0, 2, 7)],
                _ when i % 4 == 0 => [new("C:", 1, 1, 6)],
                _ => [new("C:", 1, 1, 7), new("D:", 0, 0, 0)],
            };
            rows.Add(BitLockerDashboard.Classify($"WS-{i:D4}", DemoOs[i % DemoOs.Length], vols, keyInAd: i % 7 != 0));
        }
        return rows.OrderBy(r => r.State).ThenBy(r => r.Name).ToList();
    }

    public static List<UpdateDeploymentRow> UpdateDeployments() =>
    [
        UpdateStatusDashboard.Deployment("Workstations: 2026-11 Security Updates", "All Workstations", 1240, 1189, 22, 6, 23, new DateTime(2026, 12, 8, 22, 0, 0), "{DEMO-1}"),
        UpdateStatusDashboard.Deployment("Servers: 2026-11 Cumulative Updates", "Servers - Patch Window A", 86, 70, 9, 2, 5, new DateTime(2026, 12, 6, 2, 0, 0), "{DEMO-2}"),
        UpdateStatusDashboard.Deployment("Windows 11 24H2 Feature Update", "Pilot Group", 120, 82, 31, 3, 4, new DateTime(2026, 12, 15, 18, 0, 0), "{DEMO-3}"),
        UpdateStatusDashboard.Deployment("Defender Definition Updates (ADR)", "All Systems", 1410, 1398, 1, 0, 11, null, "{DEMO-4}"),
        UpdateStatusDashboard.Deployment("Office 365 Updates", "Office Users", 960, 701, 120, 15, 124, new DateTime(2026, 12, 10, 12, 0, 0), "{DEMO-5}"),
    ];

    public static List<UpdateDeviceRow> UpdateDevices() =>
    [
        new("WS-0012", "Workstations: 2026-11 Security Updates", "Error", new DateTime(2026, 12, 3, 22, 41, 0), "16777301"),
        new("WS-0044", "Workstations: 2026-11 Security Updates", "Error", new DateTime(2026, 12, 3, 22, 55, 0), "16777333"),
        new("WS-0107", "Workstations: 2026-11 Security Updates", "In progress", new DateTime(2026, 12, 4, 6, 2, 0), "16777390"),
        new("WS-0210", "Workstations: 2026-11 Security Updates", "Unknown", null, "16777512"),
        new("SRV-0007", "Servers: 2026-11 Cumulative Updates", "Error", new DateTime(2026, 12, 4, 2, 10, 0), "16777811"),
        new("SRV-0011", "Servers: 2026-11 Cumulative Updates", "In progress", new DateTime(2026, 12, 4, 2, 31, 0), "16777815"),
        new("PILOT-014", "Windows 11 24H2 Feature Update", "In progress", new DateTime(2026, 12, 4, 7, 5, 0), "16778001"),
        new("PILOT-022", "Windows 11 24H2 Feature Update", "Requirements not met", new DateTime(2026, 12, 3, 15, 0, 0), "16778009"),
        new("WS-0301", "Office 365 Updates", "Unknown", null, "16777600"),
        new("WS-0388", "Office 365 Updates", "Error", new DateTime(2026, 12, 2, 11, 20, 0), "16777611"),
    ];

    public static List<CleanupRow> AdCleanup(DateTime now)
    {
        var ad = new List<AdComputer>();
        var cm = new List<CmDevice>();
        for (var i = 1; i <= 36; i++)
        {
            var name = $"WS-{i:D4}";
            var last = now.AddDays(-(i % 5 == 0 ? 120 + i : i % 17));
            if (i % 9 != 0) ad.Add(new(name, i % 11 != 0, last, last.AddDays(-30), $"CN={name},OU=Workstations,DC=contoso,DC=com", DemoOs[i % DemoOs.Length]));
            if (i % 8 != 0) cm.Add(new(name, 16777000 + i, i % 6 != 0, last, DemoOs[i % DemoOs.Length]));
        }
        ad.Add(new("OLD-LAB-01", true, now.AddDays(-400), now.AddDays(-410), "CN=OLD-LAB-01,OU=Lab,DC=contoso,DC=com", "Windows 10 Enterprise"));
        cm.Add(new("RETIRED-77", 16778800, false, now.AddDays(-300), "Windows 10 Enterprise"));
        return AdCleanupDashboard.Compare(ad, cm, now, 90);
    }

    public static List<DistributionPointRow> DistributionPoints()
    {
        DistributionPointRow[] raw =
    [
        new("DP01.contoso.com", "ABC", 412, 0, 0, 0, "Healthy"),
        new("DP02.contoso.com", "ABC", 398, 6, 3, 1, "Errors"),
        new("DP-BRANCH-NYC.contoso.com", "ABC", 244, 31, 0, 0, "In progress"),
        new("DP-BRANCH-LON.contoso.com", "ABC", 240, 0, 0, 4, "Unknown content"),
        new("DP-BRANCH-SYD.contoso.com", "ABC", 120, 2, 7, 0, "Errors"),
    ];
        return raw.Select(d => d with { Health = ContentDashboard.Health(d.Errors, d.InProgress, d.Unknown) }).ToList();
    }

    public static List<ContentRow> Content() =>
    [
        new("DP02.contoso.com", "ABC00102", "Windows 11 24H2 Feature Update", "Install failed", "Hash mismatch for the package", new DateTime(2026, 12, 3, 4, 10, 0), "demo-1", 3),
        new("DP02.contoso.com", "ABC00311", "Google Chrome 147", "Install retrying", "Waiting for the source", new DateTime(2026, 12, 4, 6, 0, 0), "demo-1", 2),
        new("DP02.contoso.com", "ABC00044", "Boot Image x64", "Install failed", "Content transfer manager failed", new DateTime(2026, 12, 2, 22, 30, 0), "demo-1", 3),
        new("DP-BRANCH-SYD.contoso.com", "ABC00102", "Windows 11 24H2 Feature Update", "Install pending", "Queued, 14 GB", new DateTime(2026, 12, 4, 5, 15, 0), "demo-2", 1),
        new("DP-BRANCH-SYD.contoso.com", "ABC00205", "Microsoft 365 Apps", "Install failed", "Source not accessible", new DateTime(2026, 12, 4, 1, 12, 0), "demo-2", 3),
        new("DP-BRANCH-NYC.contoso.com", "ABC00102", "Windows 11 24H2 Feature Update", "Install pending", "Queued, 14 GB", new DateTime(2026, 12, 4, 5, 15, 0), "demo-3", 1),
    ];

    public static List<HardwareRow> Hardware(DateTime now)
    {
        var rows = new List<HardwareRow>();
        (string Man, string Model, int Chassis)[] models =
        [
            ("Dell Inc.", "Latitude 7440", 10), ("Dell Inc.", "OptiPlex 7010", 3), ("Lenovo", "ThinkPad T14 Gen 4", 10),
            ("HP", "EliteBook 840 G9", 10), ("Microsoft Corporation", "Surface Pro 9", 31), ("Lenovo", "ThinkCentre M70q", 35), ("VMware, Inc.", "VMware20,1", 1),
        ];
        for (var i = 1; i <= 48; i++)
        {
            var m = models[i % models.Length];
            var uefi = i % 10 != 0;
            rows.Add(HardwareDashboard.Build(new($"WS-{i:D4}", DemoOs[i % DemoOs.Length], m.Man, m.Model, [m.Chassis], $"{(i % 4) + 1}.{i % 20}.0",
                now.AddDays(-(i * 53 % 2800)), uefi, uefi && i % 7 != 0, i % 12 == 0 ? null : "2.0, 0, 1.38"), now));
        }
        return rows.OrderBy(r => r.Name).ToList();
    }

    // ---------- user, application and distribution point windows ----------

    public static List<InfoRow> UserOverview() =>
    [
        new("Account", "Name", "Jordan Rivera"), new("Account", "Sign-in name", "jrivera"), new("Account", "UPN", "jordan.rivera@contoso.com"),
        new("Account", "State", "Locked out"), new("Account", "Options", "None"),
        new("Account", "Distinguished name", "CN=Jordan Rivera,OU=Staff,DC=contoso,DC=com"),
        new("Sign-in", "Last logon (replicated)", "12/3/2026 4:41 PM"), new("Sign-in", "Password last set", "11/2/2026 9:15 AM"),
        new("Sign-in", "Account expires", "Never"), new("Sign-in", "Locked out since", "12/4/2026 8:02 AM"),
        new("Contact", "Email", "jordan.rivera@contoso.com"), new("Contact", "Phone", "+1 555 0142"),
        new("Contact", "Title", "Finance Analyst"), new("Contact", "Department", "Finance"), new("Contact", "Manager", "Sam Okafor"),
    ];

    public static List<InfoRow> UserGroups() =>
    [
        new("Member of", "Domain Users", "CN=Domain Users,CN=Users,DC=contoso,DC=com"),
        new("Member of", "Finance Staff", "CN=Finance Staff,OU=Groups,DC=contoso,DC=com"),
        new("Member of", "VPN Users", "CN=VPN Users,OU=Groups,DC=contoso,DC=com"),
        new("Member of", "SAP Finance", "CN=SAP Finance,OU=Groups,DC=contoso,DC=com"),
    ];

    public static List<UserDeviceRow> UserDevices() =>
    [
        new("FIN-LT-0042", "Primary device", "Yes", new DateTime(2026, 6, 14, 10, 0, 0), "16777401"),
        new("FIN-DT-0107", "Primary device (automatic)", "Yes", new DateTime(2026, 9, 2, 8, 30, 0), "16777455"),
    ];

    public static List<UserCollectionRow> UserCollections() =>
    [
        new("Finance Users", "Yes", 64, "ABC00210"), new("All Users", "Yes", 1840, "ABC00200"),
        new("Pilot Users", "No", 120, "ABC00230"), new("VIP Users", "No", 18, "ABC00240"),
    ];

    public static List<AppDeploymentRow> AppDeployments() =>
    [
        Azr.Core.AppDeployments.Build("All Workstations", 1, 1240, 1175, 38, 9, 18, new DateTime(2026, 12, 12, 18, 0, 0)),
        Azr.Core.AppDeployments.Build("Pilot Group", 2, 120, 96, 14, 2, 8, null),
        Azr.Core.AppDeployments.Build("Finance Users", 2, 64, 51, 4, 1, 8, null),
    ];

    public static List<ContentRow> DpContent() =>
    [
        new("DP02.contoso.com", "ABC00102", "Windows 11 24H2 Feature Update", "Install failed", "Hash mismatch for the package", new DateTime(2026, 12, 3, 4, 10, 0), "demo-1", 3),
        new("DP02.contoso.com", "ABC00311", "Google Chrome 147", "Install retrying", "Waiting for the source", new DateTime(2026, 12, 4, 6, 0, 0), "demo-1", 2),
        new("DP02.contoso.com", "ABC00205", "Microsoft 365 Apps", "Install pending", "Queued, 4 GB", new DateTime(2026, 12, 4, 5, 15, 0), "demo-1", 1),
        new("DP02.contoso.com", "ABC00044", "Boot Image x64", "Installed", string.Empty, new DateTime(2026, 11, 28, 9, 0, 0), "demo-1", 0),
        new("DP02.contoso.com", "ABC00051", "Configuration Manager Client Package", "Installed", string.Empty, new DateTime(2026, 11, 28, 9, 0, 0), "demo-1", 0),
        new("DP02.contoso.com", "ABC00188", "Adobe Acrobat Reader DC", "Installed", string.Empty, new DateTime(2026, 12, 1, 7, 45, 0), "demo-1", 0),
    ];

    // ---------- Kiosk Manager ----------

    public static List<InfoRow> KioskOverview() =>
    [
        new("Filter", "Unified Write Filter", UwfText.FilterState(true, true)),
        new("Filter", "Next session", "On"),
        new("Overlay", "Type", "RAM"), new("Overlay", "Maximum size", UwfText.Mb(2048)),
        new("Overlay", "In use", UwfText.Mb(312)), new("Overlay", "Free", UwfText.Mb(1736)),
        new("Overlay", "Warning at", UwfText.Mb(1024)), new("Overlay", "Critical at", UwfText.Mb(1536)),
    ];

    public static List<UwfVolumeRow> KioskVolumes() =>
    [
        new("C:", "Protected", "Protected", "None"),
        new("D:", "Not protected", "Protected", UwfText.VolumeChange(false, true)),
    ];

    public static List<UwfExclusionRow> KioskExclusions() =>
    [
        new("File or folder", "C:\\ProgramData\\Contoso\\Kiosk\\Logs", "Yes", "C:"),
        new("File or folder", "C:\\Users\\kiosk\\AppData\\Local\\Settings", "Yes", "C:"),
        new("Registry key", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Contoso\\Kiosk", "Yes", null),
        new("File or folder", "C:\\ProgramData\\Contoso\\Kiosk\\Cache", "After restart", "C:"),
    ];

    public static List<WorkflowRow> Workflows() =>
        WorkflowSamples.All.Select((w, i) => WorkflowRows.Row(w, new DateTime(2026, 12, 7, 9, 30, 0).AddDays(-i * 3))).ToList();

    /// <summary>Steps of the first sample, the workflow the demo window has open.</summary>
    public static List<WorkflowStepRow> WorkflowSteps() => WorkflowRows.StepRows(WorkflowSamples.All[3]).ToList();

    public static List<StepResult> WorkflowRuns()
    {
        var wf = WorkflowSamples.All[3];
        var start = new DateTime(2026, 12, 7, 8, 15, 0);
        var rows = new List<StepResult>();
        string[] messages = ["84 GB free on C:.", "Requested.", "Requested.", null!, "Restart requested.", "Back online, started 12/7/2026 8:21 AM."];
        double[] seconds = [1.2, 0.8, 0.7, 60, 1.1, 142.6];
        foreach (var (device, fail) in new[] { ("KIOSK-0114", false), ("KIOSK-0115", false), ("KIOSK-0210", true) })
        {
            for (var i = 0; i < wf.Steps.Count; i++)
            {
                var outcome = !fail || i < 4 ? WorkflowRunner.Succeeded : i == 4 ? WorkflowRunner.Failed : WorkflowRunner.Skipped;
                var message = outcome == WorkflowRunner.Failed ? "Cannot reach KIOSK-0210 over WS-Man or DCOM: The RPC server is unavailable."
                    : outcome == WorkflowRunner.Skipped ? "Skipped because step 5 failed." : messages[i];
                rows.Add(new(start.AddSeconds(i * 20), wf.Name, device, i + 1, WorkflowText.Describe(wf.Steps[i]), outcome, message, outcome == WorkflowRunner.Skipped ? 0 : seconds[i], "Live"));
            }
        }
        return rows;
    }

    public static List<InventoryCheckRow> InventoryCheckBitLocker() =>
    [
        new("SMS_G_System_ENCRYPTABLE_VOLUME", "BitLocker state and method per volume", "0", "Defined, but no device has reported it", string.Empty, InventoryChecks.BitLocker[0].HowToFix),
    ];

    public static List<InventoryCheckRow> InventoryCheckHardware() =>
    [
        new("SMS_G_System_COMPUTER_SYSTEM", "Manufacturer and model", "459", "Collected", "Manufacturer = LENOVO (String); Model = 83DL (String)", string.Empty),
        new("SMS_G_System_SYSTEM_ENCLOSURE", "Chassis (laptop, desktop, server)", "459", "Collected", "ChassisTypes = [10] (String[])", string.Empty),
        new("SMS_G_System_FIRMWARE", "UEFI and Secure Boot", "0", "Defined, but no device has reported it", string.Empty, InventoryChecks.Hardware[3].HowToFix),
    ];
}
