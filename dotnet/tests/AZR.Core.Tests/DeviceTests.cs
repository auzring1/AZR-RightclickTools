using System.Text;
using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class DeviceTextTests
{
    [Fact]
    public void Msi_uninstall_command_is_fixed_and_validated()
    {
        Assert.Equal("\"C:\\Windows\\System32\\msiexec.exe\" /x {4E1A0C2B-9A47-3F2E-8C0D-6B3F1E2A9C71} /qn /norestart",
            DeviceText.MsiUninstallCommand(@"C:\Windows\", "{4E1A0C2B-9A47-3F2E-8C0D-6B3F1E2A9C71}"));
        Assert.Throws<ArgumentException>(() => DeviceText.MsiUninstallCommand(@"C:\Windows", "{4E1A0C2B} & calc"));
        Assert.Throws<ArgumentException>(() => DeviceText.MsiUninstallCommand("C:\\Win\" & calc", "{4E1A0C2B-9A47-3F2E-8C0D-6B3F1E2A9C71}"));
        Assert.Throws<ArgumentException>(() => DeviceText.MsiUninstallCommand(@"\\server\share", "{4E1A0C2B-9A47-3F2E-8C0D-6B3F1E2A9C71}"));
    }

    [Theory]
    [InlineData(DefenderTask.QuickScan, "-Scan -ScanType 1")]
    [InlineData(DefenderTask.FullScan, "-Scan -ScanType 2")]
    [InlineData(DefenderTask.UpdateSignatures, "-SignatureUpdate")]
    public void Defender_commands(DefenderTask task, string args) =>
        Assert.Equal($"\"C:\\Program Files\\Windows Defender\\MpCmdRun.exe\" {args}", DeviceText.DefenderCommand(@"C:\Program Files", task));

    [Theory]
    [InlineData("O'Brien")]
    [InlineData("a\\b")]
    [InlineData("x\" OR 1=1")]
    public void Wql_literal_rejects_quotes(string value) => Assert.Throws<ArgumentException>(() => DeviceText.WqlLiteral(value));

    [Fact]
    public void Validators()
    {
        Assert.Equal("'BITS'", DeviceText.WqlLiteral(DeviceText.ServiceName("BITS")));
        Assert.Equal("MSSQL$SQLEXPRESS", DeviceText.ServiceName("MSSQL$SQLEXPRESS"));
        Assert.Throws<ArgumentException>(() => DeviceText.ServiceName("BITS' OR '1'='1"));
        Assert.Equal("S-1-5-21-1-2-3-1001", DeviceText.Sid("S-1-5-21-1-2-3-1001"));
        Assert.Throws<ArgumentException>(() => DeviceText.Sid("S-1-5-18'"));
    }

    [Fact]
    public void Codes_to_text()
    {
        Assert.Equal("XTS-AES 256", DeviceText.BitLockerMethod(7));
        Assert.Equal("Recovery password", DeviceText.ProtectorType(3));
        Assert.Equal("Encryption in progress", DeviceText.Conversion(2));
        Assert.Equal("Block", DeviceText.FirewallAction(4));
        Assert.Equal("Memory integrity (HVCI)", DeviceText.DeviceGuardService(2));
        Assert.Equal("UEFI", DeviceText.Firmware(2));
        Assert.Equal("Unknown / not supported", DeviceText.SecureBoot(null));
        Assert.Equal("2d 3h 4m", DeviceText.Uptime(new TimeSpan(2, 3, 4, 59)));
        Assert.Equal(1.5, DeviceText.Gb(1610612736));
    }

    [Fact]
    public void Only_known_client_schedules_can_be_triggered()
    {
        Assert.Equal(15, ClientSchedules.All.Count);
        Assert.Equal(ClientSchedules.All.Count, ClientSchedules.All.Select(a => a.ScheduleId).Distinct().Count());
        Assert.NotNull(ClientSchedules.Validate("{00000000-0000-0000-0000-000000000021}"));
        Assert.Throws<ArgumentException>(() => ClientSchedules.Validate("{00000000-0000-0000-0000-000000000999}"));
    }

    [Fact]
    public void Disk_and_service_charts()
    {
        var disk = Assert.Single(DeviceCharts.Disks([new DiskRow("C:", "Windows", "NTFS", 100, 5)]));
        Assert.Equal(Palette.Red, disk.Slices[0].Color);
        Assert.Equal(100, disk.Total);
        var svc = DeviceCharts.Services([new ServiceRow("a", "A", "Running", "Auto", null), new ServiceRow("b", "B", "Stopped", "Auto", null)]);
        Assert.Equal(1, svc[1].Slices.Single(s => s.Label == "Not running").Value);
    }
}

public class LapsSecretTests
{
    private const string Json = "{\"n\":\"LocalAdmin\",\"t\":\"1db1c2a3b4c5d6e\",\"p\":\"S3cret!\"}";

    [Fact]
    public void Parses_windows_laps_json()
    {
        var (account, updated, password) = LapsSecrets.ParseJson(Json);
        Assert.Equal("LocalAdmin", account);
        Assert.Equal("S3cret!", password);
        Assert.Equal(DateTime.FromFileTimeUtc(0x1db1c2a3b4c5d6e).ToLocalTime(), updated);
    }

    [Fact]
    public void Rejects_record_without_password() => Assert.Throws<FormatException>(() => LapsSecrets.ParseJson("{\"n\":\"x\",\"t\":\"0\"}"));

    [Fact]
    public void Strips_encrypted_header()
    {
        var blob = new byte[] { 9, 8, 7, 6, 5 };
        var attr = new byte[16 + blob.Length + 3];
        BitConverter.GetBytes((uint)blob.Length).CopyTo(attr, 8);
        blob.CopyTo(attr, 16);
        Assert.Equal(blob, LapsSecrets.EncryptedBlob(attr));
        BitConverter.GetBytes(999u).CopyTo(attr, 8);
        Assert.Throws<FormatException>(() => LapsSecrets.EncryptedBlob(attr));
        Assert.Throws<FormatException>(() => LapsSecrets.EncryptedBlob(new byte[10]));
    }

    [Fact]
    public void Decodes_utf16_payload() =>
        Assert.Equal(Json, LapsSecrets.DecodeDecrypted(Encoding.Unicode.GetBytes(Json + "\0")));

    [Fact]
    public void File_time_bounds()
    {
        Assert.Null(LapsSecrets.FromFileTime(0));
        Assert.Null(LapsSecrets.FromFileTime(long.MaxValue));
        Assert.NotNull(LapsSecrets.FromFileTime(DateTime.Now.ToFileTime()));
    }
}

public class DevicePageLaunchTests
{
    [Theory]
    [InlineData("sysinfo", AzrPage.SystemInfo)]
    [InlineData("client", AzrPage.ClientInfo)]
    [InlineData("security", AzrPage.WindowsSecurity)]
    [InlineData("bitlocker-key", AzrPage.BitLockerKey)]
    [InlineData("laps-password", AzrPage.LapsPassword)]
    public void Device_pages_parse_and_need_a_computer(string page, AzrPage expected)
    {
        Assert.Equal(expected, LaunchOptions.Parse(["--page", page, "--computer", "PC01"]).Page);
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(["--page", page]));
    }
}
