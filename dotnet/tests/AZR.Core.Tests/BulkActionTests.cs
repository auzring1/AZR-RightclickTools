using Azr.Core;
using Xunit;

namespace Azr.Core.Tests;

public class WakeOnLanTests
{
    [Theory]
    [InlineData("aa:bb:cc:dd:ee:ff", "AABBCCDDEEFF")]
    [InlineData("AA-BB-CC-DD-EE-01", "AABBCCDDEE01")]
    [InlineData("001122334455", "001122334455")]
    [InlineData(" 00:11:22:33:44:55 ", "001122334455")]
    public void Accepts_the_usual_spellings(string input, string expected) => Assert.Equal(expected, WakeOnLan.NormalizeMac(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AA:BB:CC")]
    [InlineData("GG:BB:CC:DD:EE:FF")]
    [InlineData("00:00:00:00:00:00")]
    [InlineData("FF:FF:FF:FF:FF:FF")]
    public void Refuses_what_is_not_a_network_card(string? input) => Assert.Null(WakeOnLan.NormalizeMac(input));

    [Fact]
    public void Magic_packet_is_six_ff_then_the_mac_sixteen_times()
    {
        var p = WakeOnLan.MagicPacket("00:11:22:33:44:55");
        Assert.Equal(102, p.Length);
        Assert.All(p.Take(6), b => Assert.Equal(0xFF, b));
        for (var n = 0; n < 16; n++) Assert.Equal(new byte[] { 0x00, 0x11, 0x22, 0x33, 0x44, 0x55 }, p.Skip(6 + 6 * n).Take(6).ToArray());
        Assert.Throws<ArgumentException>(() => WakeOnLan.MagicPacket("nope"));
    }

    [Fact]
    public void Usable_drops_duplicates_and_placeholders()
    {
        var macs = WakeOnLan.Usable(["00:11:22:33:44:55", "00-11-22-33-44-55", null, "", "00:00:00:00:00:00", "AA:BB:CC:DD:EE:FF"]);
        Assert.Equal(["001122334455", "AABBCCDDEEFF"], macs);
    }
}

public class BitLockerComplianceTests
{
    [Theory]
    [InlineData(false, false, false, null, "Unreachable")]
    [InlineData(true, false, true, 1, "Not protected")]
    [InlineData(true, true, false, 1, "No recovery protector")]
    [InlineData(true, true, true, 0, "Encrypted, key not in AD")]
    [InlineData(true, true, true, 2, "Compliant")]
    [InlineData(true, true, true, null, "Compliant")]
    public void Classifies_like_the_PowerShell_module(bool reachable, bool protectedOs, bool recovery, int? keys, string expected) =>
        Assert.Equal(expected, BitLockerCompliance.Status(reachable, protectedOs, recovery, keys));

    [Fact]
    public void The_OS_volume_is_C_else_the_first()
    {
        var d = new BitLockerVolumeRow("D:", "On", "Fully encrypted", 100, "XTS-AES 256", "TPM", true);
        var c = d with { Volume = "C:" };
        Assert.Equal("C:", BitLockerCompliance.OsVolume([d, c])!.Volume);
        Assert.Equal("D:", BitLockerCompliance.OsVolume([d])!.Volume);
        Assert.Null(BitLockerCompliance.OsVolume([]));
    }
}

public class SmsTextTests
{
    [Theory]
    [InlineData(0xC0000000L, "Error")]
    [InlineData(0x80000000L, "Warning")]
    [InlineData(0x40000000L, "Informational")]
    [InlineData(0L, "Unknown")]
    [InlineData(-1073741824L, "Error")] // the same bits as a signed value
    public void Severity_is_the_top_two_bits(long value, string expected) => Assert.Equal(expected, SmsText.Severity(value));

    [Fact]
    public void Wmi_time_is_utc_with_a_zero_offset() =>
        Assert.Equal("20261208101530.000000+000", SmsText.WmiUtc(new DateTime(2026, 12, 8, 10, 15, 30, DateTimeKind.Utc)));
}

public class BulkResultTests
{
    [Fact]
    public void One_line_collapses_breaks_and_spaces() =>
        Assert.Equal("PC01 · Ping: replied · WinRM open", BulkResults.OneLine("PC01\n\nPing:   replied\r\nWinRM open\n"));

    [Fact]
    public void Outcome_is_success_partial_or_failure()
    {
        var ok = BulkResults.Success("A", "ok");
        var bad = BulkResults.Failure("B", "no");
        Assert.Equal(Outcome.Success, BulkResults.OutcomeOf([ok, ok]));
        Assert.Equal(Outcome.Partial, BulkResults.OutcomeOf([ok, bad]));
        Assert.Equal(Outcome.Failure, BulkResults.OutcomeOf([bad, bad]));
        Assert.Equal(Outcome.Success, BulkResults.OutcomeOf([]));
    }

    [Fact]
    public void Failure_summary_names_the_count_and_the_first_reasons()
    {
        Assert.Null(BulkResults.FailureSummary([BulkResults.Success("A", "ok")]));
        var text = BulkResults.FailureSummary([BulkResults.Success("A", "ok"), BulkResults.Failure("B", "RPC unavailable"), BulkResults.Failure("C", "Access denied")]);
        Assert.StartsWith("2 of 3 failed.", text);
        Assert.Contains("B: RPC unavailable", text);
    }

    [Fact]
    public void The_chart_counts_done_and_failed()
    {
        var chart = Assert.Single(BulkResults.Charts([BulkResults.Success("A", "ok"), BulkResults.Success("B", "ok"), BulkResults.Failure("C", "x")]));
        Assert.Equal([2d, 1d], chart.Slices.Select(s => s.Value).ToArray());
    }
}

public class LapsStatusTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Windows_LAPS_wins_over_legacy_LAPS()
    {
        var info = LapsStatusInfo.From(Now.AddDays(5).ToFileTime(), Now.AddDays(9).ToFileTime());
        Assert.Equal(LapsFlavor.WindowsLaps, info.Flavor);
        Assert.Equal(LapsFlavor.LegacyLaps, LapsStatusInfo.From(null, Now.AddDays(9).ToFileTime()).Flavor);
        Assert.Equal(LapsFlavor.None, LapsStatusInfo.From(0, null).Flavor);
    }

    [Fact]
    public void Describes_upcoming_overdue_and_missing_passwords()
    {
        Assert.Contains("expires", LapsStatusInfo.From(Now.AddDays(5).AddHours(1).ToFileTime(), null).Describe(Now));
        Assert.Contains("in 5 day(s)", LapsStatusInfo.From(Now.AddDays(5).AddHours(1).ToFileTime(), null).Describe(Now));
        Assert.Contains("expired", LapsStatusInfo.From(null, Now.AddDays(-3).ToFileTime()).Describe(Now));
        Assert.Contains("No LAPS password", LapsStatusInfo.From(null, null).Describe(Now));
    }
}

public class ConsoleNameAndInventoryTests
{
    [Theory]
    [InlineData(@"ADWHMC\ringa (Ring, Austin)", @"ADWHMC\ringa")]
    [InlineData(@"ADWHMC\ringa", @"ADWHMC\ringa")]
    [InlineData("jdoe@contoso.com", "jdoe@contoso.com")]
    [InlineData(@"  CONTOSO\jdoe (Doe, Jane)  ", @"CONTOSO\jdoe")]
    public void The_display_name_the_console_adds_is_not_part_of_the_account(string input, string expected) => Assert.Equal(expected, ObjectNames.User(input));

    [Theory]
    [InlineData("")]
    [InlineData("(Ring, Austin)")]
    [InlineData("bad name")]
    public void Still_refuses_what_is_not_an_account(string input) => Assert.Throws<ArgumentException>(() => ObjectNames.User(input));

    [Fact]
    public void Chassis_types_come_from_arrays_numbers_or_text()
    {
        Assert.Equal([10], InventoryValues.Ints(new ushort[] { 10 }));
        Assert.Equal([10], InventoryValues.Ints((ushort)10));
        Assert.Equal([10], InventoryValues.Ints("10"));
        Assert.Equal([3, 10], InventoryValues.Ints("3, 10"));
        Assert.Equal([3, 10], InventoryValues.Ints(new[] { "3", "10" }));
        Assert.Empty(InventoryValues.Ints(null));
        Assert.Empty(InventoryValues.Ints("n/a"));
    }

    [Fact]
    public void Secure_boot_comes_from_booleans_numbers_or_text()
    {
        Assert.True(InventoryValues.Bool(true));
        Assert.True(InventoryValues.Bool(1));
        Assert.True(InventoryValues.Bool("True"));
        Assert.True(InventoryValues.Bool("1"));
        Assert.False(InventoryValues.Bool(false));
        Assert.False(InventoryValues.Bool((uint)0));
        Assert.False(InventoryValues.Bool("false"));
        Assert.Null(InventoryValues.Bool(null));
        Assert.Null(InventoryValues.Bool("unknown"));
    }

    [Fact]
    public void The_inventory_check_lists_the_classes_the_dashboards_read()
    {
        Assert.Contains(InventoryChecks.BitLocker, c => c.Class == "SMS_G_System_ENCRYPTABLE_VOLUME");
        foreach (var c in InventoryChecks.BitLocker.Concat(InventoryChecks.Hardware))
        {
            Assert.StartsWith("SMS_G_System_", c.Class);
            Assert.NotEmpty(c.Properties);
            Assert.NotEmpty(c.HowToFix);
        }
        Assert.Contains(InventoryChecks.Hardware, c => c.Class == "SMS_G_System_FIRMWARE" && c.Properties.Contains("SecureBoot"));
    }
}
