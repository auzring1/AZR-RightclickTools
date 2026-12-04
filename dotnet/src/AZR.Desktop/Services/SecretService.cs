using System.DirectoryServices;
using System.Runtime.InteropServices;
using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>
/// Reads BitLocker recovery passwords and LAPS passwords from Active Directory with the signed-in user's rights.
/// SECRET RULES: values go only to the secret window. They are never logged, audited, exported or put on a command line.
/// </summary>
public static partial class SecretService
{
    public static Task<List<SecretItem>> BitLockerKeysAsync(string computer, CancellationToken ct) => Task.Run(() =>
    {
        using var comp = FindComputer(computer, ["distinguishedName"]);
        using var searcher = new DirectorySearcher(comp.GetDirectoryEntry(), "(objectClass=msFVE-RecoveryInformation)",
            ["msFVE-RecoveryPassword", "msFVE-RecoveryGuid", "whenCreated", "name"], SearchScope.OneLevel);
        var items = new List<SecretItem>();
        var unreadable = 0;
        using var results = searcher.FindAll();
        foreach (SearchResult r in results)
        {
            ct.ThrowIfCancellationRequested();
            var pw = First(r, "msFVE-RecoveryPassword") as string;
            if (string.IsNullOrEmpty(pw)) { unreadable++; continue; }
            var id = First(r, "msFVE-RecoveryGuid") is byte[] g && g.Length == 16 ? new Guid(g).ToString().ToUpperInvariant() : "unknown";
            items.Add(new SecretItem("Active Directory", $"Key ID {id}", First(r, "whenCreated") as DateTime?, null, pw));
        }
        if (items.Count == 0 && unreadable > 0)
            throw new UnauthorizedAccessException($"{unreadable} recovery key(s) exist for {computer}, but your account cannot read them.");
        return items.OrderByDescending(i => i.Created).ToList();
    }, ct);

    public static Task<List<SecretItem>> LapsPasswordsAsync(string computer, CancellationToken ct) => Task.Run(() =>
    {
        using var comp = FindComputer(computer,
            ["msLAPS-EncryptedPassword", "msLAPS-Password", "msLAPS-PasswordExpirationTime", "ms-Mcs-AdmPwd", "ms-Mcs-AdmPwdExpirationTime"]);
        var items = new List<SecretItem>();
        var problems = new List<string>();
        var expires = LapsSecrets.FromFileTime(AsLong(First(comp.Result, "msLAPS-PasswordExpirationTime")));
        if (First(comp.Result, "msLAPS-EncryptedPassword") is byte[] enc)
        {
            try
            {
                var (account, updated, password) = LapsSecrets.ParseJson(Decrypt(LapsSecrets.EncryptedBlob(enc)));
                items.Add(new SecretItem("Windows LAPS (AD, encrypted)", $"Account {account}", updated, expires, password));
            }
            catch (Exception ex) when (ex is FormatException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
            {
                problems.Add($"The encrypted Windows LAPS password could not be decrypted ({ex.Message}). Your account must be in the LAPS decryptors group.");
            }
        }
        if (items.Count == 0 && First(comp.Result, "msLAPS-Password") is string clear && clear.Length > 0)
        {
            var (account, updated, password) = LapsSecrets.ParseJson(clear);
            items.Add(new SecretItem("Windows LAPS (AD)", $"Account {account}", updated, expires, password));
        }
        if (items.Count == 0 && First(comp.Result, "ms-Mcs-AdmPwd") is string legacy && legacy.Length > 0)
        {
            items.Add(new SecretItem("Legacy LAPS (AD)", "Built-in administrator", null,
                LapsSecrets.FromFileTime(AsLong(First(comp.Result, "ms-Mcs-AdmPwdExpirationTime"))), legacy));
        }
        if (items.Count == 0)
            throw new InvalidOperationException(problems.Count > 0 ? string.Join(" ", problems)
                : $"No LAPS password is stored in AD for {computer}, or your account cannot read it. Entra ID LAPS is available from the PowerShell tool.");
        return items;
    }, ct);

    private sealed class FoundComputer(SearchResult result, DirectorySearcher searcher) : IDisposable
    {
        public SearchResult Result { get; } = result;
        public DirectoryEntry GetDirectoryEntry() => Result.GetDirectoryEntry();
        public void Dispose() => searcher.Dispose();
    }

    private static FoundComputer FindComputer(string computer, string[] props)
    {
        var name = Validation.ComputerName(computer).Split('.')[0];
        using var rootDse = new DirectoryEntry("LDAP://RootDSE");
        var nc = rootDse.Properties["defaultNamingContext"].Value as string ?? throw new InvalidOperationException("No Active Directory domain found for this computer.");
        var searcher = new DirectorySearcher(new DirectoryEntry("LDAP://" + nc), $"(&(objectCategory=computer)(sAMAccountName={name}$))", props, SearchScope.Subtree);
        var r = searcher.FindOne();
        if (r is null) { searcher.Dispose(); throw new InvalidOperationException($"{name} was not found in Active Directory."); }
        return new FoundComputer(r, searcher);
    }

    private static object? First(SearchResult r, string name) => r.Properties[name] is { Count: > 0 } v ? v[0] : null;

    private static long? AsLong(object? v) => v switch { long l => l, string s when long.TryParse(s, out var p) => p, _ => null };

    // DPAPI-NG: msLAPS-EncryptedPassword is protected to the LAPS decryptors group; Windows checks membership.
    private const uint NCRYPT_SILENT_FLAG = 0x40;

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptUnprotectSecret(out IntPtr descriptor, uint flags, byte[] protectedBlob, uint protectedBlobSize,
        IntPtr memPara, IntPtr hWnd, out IntPtr data, out uint dataSize);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptCloseProtectionDescriptor(IntPtr descriptor);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);

    private static string Decrypt(byte[] blob)
    {
        var hr = NCryptUnprotectSecret(out var desc, NCRYPT_SILENT_FLAG, blob, (uint)blob.Length, IntPtr.Zero, IntPtr.Zero, out var data, out var size);
        if (hr != 0) throw new System.ComponentModel.Win32Exception(hr);
        try
        {
            var bytes = new byte[size];
            Marshal.Copy(data, bytes, 0, (int)size);
            try { return LapsSecrets.DecodeDecrypted(bytes); }
            finally { Array.Clear(bytes); }
        }
        finally
        {
            if (data != IntPtr.Zero) { unsafe { new Span<byte>((void*)data, (int)size).Clear(); } LocalFree(data); }
            if (desc != IntPtr.Zero) NCryptCloseProtectionDescriptor(desc);
        }
    }
}
