using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;

namespace Azr.Desktop.Services;

/// <summary>CIM session to a remote computer: WS-Man first, DCOM as fallback (as the PowerShell module does).</summary>
public sealed class CimClient : IDisposable
{
    private readonly CimSession _session;
    public string Computer { get; }

    /// <summary>True when this session uses DCOM (RPC) rather than WS-Man.</summary>
    public bool IsDcom { get; }

    public string ProtocolName => IsDcom ? "DCOM" : "WinRM";

    private CimClient(string computer, CimSession session, bool dcom) { Computer = computer; _session = session; IsDcom = dcom; }

    /// <summary>
    /// Opens a session. WS-Man is tried first and DCOM second, or the other way round with <paramref name="preferDcom"/>. A few WMI namespaces
    /// (BitLocker, the ConfigMgr client cache) refuse WS-Man callers but accept an encrypted DCOM session, so those services ask for DCOM first.
    /// </summary>
    public static Task<CimClient> ConnectAsync(string computer, CancellationToken ct, bool preferDcom = false) => Task.Run(() =>
    {
        var errors = new List<string>();
        foreach (var dcom in preferDcom ? new[] { true, false } : new[] { false, true })
        {
            ct.ThrowIfCancellationRequested();
            var client = TryConnect(computer, dcom, out var error);
            if (client is not null) return client;
            errors.Add($"{(dcom ? "DCOM" : "WinRM")}: {error}");
        }
        throw new InvalidOperationException($"Cannot reach {computer} over WS-Man or DCOM ({string.Join("; ", errors)}).");
    }, ct);

    /// <summary>Opens a session on the other protocol than <paramref name="current"/> (used to retry after access was denied).</summary>
    public static Task<CimClient> ConnectOtherAsync(string computer, CimClient current, CancellationToken ct) => Task.Run(() =>
        TryConnect(computer, !current.IsDcom, out var error) ?? throw new InvalidOperationException(error ?? "no response"), ct);

    private static CimClient? TryConnect(string computer, bool dcom, out string? error)
    {
        CimSession session = dcom
            ? CimSession.Create(computer, new DComSessionOptions { Timeout = TimeSpan.FromSeconds(30), PacketPrivacy = true })
            : CimSession.Create(computer, new WSManSessionOptions { Timeout = TimeSpan.FromSeconds(30) });
        if (session.TestConnection(out _, out var cimError))
        {
            error = null;
            return new CimClient(computer, session, dcom);
        }
        session.Dispose();
        error = cimError?.Message ?? "no response";
        return null;
    }

    /// <summary>True for a CIM failure that means the caller was refused (not "missing" or "unreachable").</summary>
    public static bool IsAccessDenied(Exception ex) =>
        ex is CimException c && (c.NativeErrorCode == NativeErrorCode.AccessDenied || c.Message.Contains("denied", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True when the device's WMI refused the call in a way the other protocol may not: access denied, or "illegal operation" (0x8004101E),
    /// which WS-Man returns for static methods such as SMS_Client.TriggerSchedule while DCOM accepts them.
    /// </summary>
    public static bool IsProtocolRefusal(Exception ex) =>
        IsAccessDenied(ex) || (ex is CimException c && c.Message.Contains("0x8004101e", StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<CimInstance> Query(string ns, string className, CancellationToken ct, string? where = null)
    {
        var list = new List<CimInstance>();
        var wql = where is null ? $"SELECT * FROM {className}" : $"SELECT * FROM {className} WHERE {where}";
        foreach (var i in _session.QueryInstances(ns, "WQL", wql))
        {
            ct.ThrowIfCancellationRequested();
            list.Add(i);
        }
        return list;
    }

    /// <summary>Like Query, but a missing namespace or class (feature not installed) gives an empty list.</summary>
    public IReadOnlyList<CimInstance> TryQuery(string ns, string className, CancellationToken ct, string? where = null)
    {
        try { return Query(ns, className, ct, where); }
        catch (CimException ex) when (ex.NativeErrorCode is NativeErrorCode.InvalidNamespace or NativeErrorCode.InvalidClass or NativeErrorCode.NotFound) { return []; }
    }

    /// <summary>Calls a static method and throws when ReturnValue is not 0.</summary>
    public void InvokeStatic(string ns, string className, string method, CimMethodParametersCollection parameters) =>
        Check(_session.InvokeMethod(ns, className, method, parameters), $"{className}.{method}");

    /// <summary>Calls a static method and returns its out parameters (ReturnValue is not checked).</summary>
    public CimMethodResult Call(string ns, string className, string method, CimMethodParametersCollection? parameters = null) =>
        _session.InvokeMethod(ns, className, method, parameters ?? []);

    /// <summary>Calls an instance method; ReturnValue other than 0 throws.</summary>
    public CimMethodResult InvokeOn(string ns, CimInstance instance, string method, CimMethodParametersCollection? parameters = null, bool check = true)
    {
        var r = _session.InvokeMethod(ns, instance, method, parameters ?? []);
        if (check) Check(r, $"{instance.CimSystemProperties.ClassName}.{method}");
        return r;
    }

    public void Delete(string ns, CimInstance instance) => _session.DeleteInstance(ns, instance);

    /// <summary>Sets one property on an instance and writes it back (WMI Put).</summary>
    public void SetProperty(string ns, CimInstance instance, string property, object value)
    {
        instance.CimInstanceProperties[property].Value = value;
        _session.ModifyInstance(ns, instance);
    }

    public IEnumerable<CimInstance> Associated(string ns, CimInstance instance, string association, string sourceRole, string resultRole) =>
        _session.EnumerateAssociatedInstances(ns, instance, association, null, sourceRole, resultRole);

    /// <summary>Starts a process on the device (Win32_Process.Create) and returns its ID.</summary>
    public uint StartProcess(string commandLine)
    {
        var r = Call(@"root\cimv2", "Win32_Process", "Create", [CimMethodParameter.Create("CommandLine", commandLine, CimType.String, CimFlags.In)]);
        Check(r, "Win32_Process.Create");
        return r.OutParameters["ProcessId"]?.Value is uint pid ? pid : 0;
    }

    private const uint HKLM = 0x80000002;

    private CimMethodResult Reg(string method, string subKey, string? valueName, uint hive = HKLM, params CimMethodParameter[] extra)
    {
        var p = new CimMethodParametersCollection
        {
            CimMethodParameter.Create("hDefKey", hive, CimType.UInt32, CimFlags.In),
            CimMethodParameter.Create("sSubKeyName", subKey, CimType.String, CimFlags.In),
        };
        if (valueName is not null) p.Add(CimMethodParameter.Create("sValueName", valueName, CimType.String, CimFlags.In));
        foreach (var e in extra) p.Add(e);
        return Call(@"root\cimv2", "StdRegProv", method, p);
    }

    private static uint Rv(CimMethodResult r) => Convert.ToUInt32(r.ReturnValue?.Value ?? 1u, System.Globalization.CultureInfo.InvariantCulture);

    private static bool Ok(CimMethodResult r) => Rv(r) == 0;

    /// <summary>HKLM string value, or null when it does not exist.</summary>
    public string? RegString(string subKey, string valueName)
    {
        var r = Reg("GetStringValue", subKey, valueName);
        return Ok(r) ? r.OutParameters["sValue"]?.Value as string : null;
    }

    /// <summary>HKLM DWORD value, or null when it does not exist.</summary>
    public uint? RegDword(string subKey, string valueName)
    {
        var r = Reg("GetDWORDValue", subKey, valueName);
        return Ok(r) && r.OutParameters["uValue"]?.Value is uint u ? u : null;
    }

    public IReadOnlyList<string> RegSubKeys(string subKey, uint hive = HKLM)
    {
        var r = Reg("EnumKey", subKey, null, hive);
        if (Rv(r) is not (0 or 2)) throw RegError(Rv(r), subKey);
        return r.OutParameters["sNames"]?.Value is string[] names ? names : [];
    }

    /// <summary>Value names and kinds of a key (the default value appears as "" when it is set).</summary>
    public IReadOnlyList<(string Name, int Kind)> RegValues(string subKey, uint hive)
    {
        var r = Reg("EnumValues", subKey, null, hive);
        if (Rv(r) is not (0 or 2)) throw RegError(Rv(r), subKey);
        var names = r.OutParameters["sNames"]?.Value as string[] ?? [];
        var types = r.OutParameters["Types"]?.Value as int[] ?? [];
        return names.Select((n, i) => (n, i < types.Length ? types[i] : 0)).ToList();
    }

    /// <summary>Reads one value with the getter that matches its kind.</summary>
    public object? RegGet(string subKey, string valueName, int kind, uint hive)
    {
        var (method, outName) = kind switch
        {
            1 => ("GetStringValue", "sValue"), 2 => ("GetExpandedStringValue", "sValue"), 3 => ("GetBinaryValue", "uValue"),
            4 => ("GetDWORDValue", "uValue"), 7 => ("GetMultiStringValue", "sValue"), 11 => ("GetQWORDValue", "uValue"),
            _ => (null, null),
        };
        if (method is null) return null;
        var r = Reg(method, subKey, valueName, hive);
        return Ok(r) ? r.OutParameters[outName!]?.Value : null;
    }

    public void RegSet(string subKey, string valueName, int kind, object data, uint hive)
    {
        var (method, param) = kind switch
        {
            1 => ("SetStringValue", CimMethodParameter.Create("sValue", data, CimType.String, CimFlags.In)),
            2 => ("SetExpandedStringValue", CimMethodParameter.Create("sValue", data, CimType.String, CimFlags.In)),
            3 => ("SetBinaryValue", CimMethodParameter.Create("uValue", data, CimType.UInt8Array, CimFlags.In)),
            4 => ("SetDWORDValue", CimMethodParameter.Create("uValue", data, CimType.UInt32, CimFlags.In)),
            7 => ("SetMultiStringValue", CimMethodParameter.Create("sValue", data, CimType.StringArray, CimFlags.In)),
            11 => ("SetQWORDValue", CimMethodParameter.Create("uValue", data, CimType.UInt64, CimFlags.In)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var r = Reg(method, subKey, valueName, hive, param);
        if (!Ok(r)) throw RegError(Rv(r), subKey);
    }

    public void RegCreateKey(string subKey, uint hive) { var r = Reg("CreateKey", subKey, null, hive); if (!Ok(r)) throw RegError(Rv(r), subKey); }

    /// <summary>Deletes a key that has no subkeys (StdRegProv does not delete trees).</summary>
    public void RegDeleteKey(string subKey, uint hive) { var r = Reg("DeleteKey", subKey, null, hive); if (!Ok(r)) throw RegError(Rv(r), subKey); }

    public void RegDeleteValue(string subKey, string valueName, uint hive) { var r = Reg("DeleteValue", subKey, valueName, hive); if (!Ok(r)) throw RegError(Rv(r), subKey); }

    private static InvalidOperationException RegError(uint code, string key) => new(code switch
    {
        2 => $"{key} was not found.",
        5 => $"Access to {key} is denied.",
        _ => $"The registry call on {key} failed with code {code}.",
    });

    private static void Check(CimMethodResult r, string what)
    {
        var rv = Convert.ToInt64(r.ReturnValue?.Value ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
        if (rv != 0) throw new InvalidOperationException($"{what} returned {rv}");
    }

    public void Dispose() => _session.Dispose();
}

internal static class CimExtensions
{
    public static object? Get(this CimInstance i, string name) => i.CimInstanceProperties[name]?.Value;

    public static string? Str(this CimInstance i, string name) => i.Get(name)?.ToString();

    public static int? Int(this CimInstance i, string name) => i.Get(name) is { } v ? Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    public static bool Bool(this CimInstance i, string name) => i.Get(name) is bool b && b;

    public static long? Long(this CimInstance i, string name) => i.Get(name) is { } v ? Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    public static ulong? ULong(this CimInstance i, string name) => i.Get(name) is { } v ? Convert.ToUInt64(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <summary>True or false from a boolean, a number or text such as "True" or "1"; null when there is no value.</summary>
    public static bool? NBool(this CimInstance i, string name) => Azr.Core.InventoryValues.Bool(i.Get(name));

    public static string[] Strs(this CimInstance i, string name) => i.Get(name) switch
    {
        string[] a => a,
        string s => [s],
        _ => [],
    };

    /// <summary>Whole numbers from an array, a single number or text such as "10" or "3, 10" (inventory classes differ on which they use).</summary>
    public static int[] Ints(this CimInstance i, string name) => Azr.Core.InventoryValues.Ints(i.Get(name));

    public static DateTime? Date(this CimInstance i, string name)
    {
        var v = i.Get(name);
        return v is DateTime d && d.Year > 1601 ? d.ToLocalTime() : null;
    }
}
