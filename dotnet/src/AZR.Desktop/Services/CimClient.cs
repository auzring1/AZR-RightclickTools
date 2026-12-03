using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;

namespace Azr.Desktop.Services;

/// <summary>CIM session to a remote computer: WS-Man first, DCOM as fallback (as the PowerShell module does).</summary>
public sealed class CimClient : IDisposable
{
    private readonly CimSession _session;
    public string Computer { get; }

    private CimClient(string computer, CimSession session) { Computer = computer; _session = session; }

    public static Task<CimClient> ConnectAsync(string computer, CancellationToken ct) => Task.Run(() =>
    {
        var ws = CimSession.Create(computer, new WSManSessionOptions { Timeout = TimeSpan.FromSeconds(30) });
        if (ws.TestConnection(out _, out _)) return new CimClient(computer, ws);
        ws.Dispose();
        ct.ThrowIfCancellationRequested();
        var dcom = CimSession.Create(computer, new DComSessionOptions { Timeout = TimeSpan.FromSeconds(30) });
        if (dcom.TestConnection(out _, out var error)) return new CimClient(computer, dcom);
        dcom.Dispose();
        throw new InvalidOperationException($"Cannot reach {computer} over WS-Man or DCOM: {error?.Message ?? "no response"}");
    }, ct);

    public IReadOnlyList<CimInstance> Query(string ns, string className, CancellationToken ct)
    {
        var list = new List<CimInstance>();
        foreach (var i in _session.QueryInstances(ns, "WQL", $"SELECT * FROM {className}"))
        {
            ct.ThrowIfCancellationRequested();
            list.Add(i);
        }
        return list;
    }

    /// <summary>Calls a static method and throws when ReturnValue is not 0.</summary>
    public void InvokeStatic(string ns, string className, string method, CimMethodParametersCollection parameters)
    {
        var r = _session.InvokeMethod(ns, className, method, parameters);
        var rv = Convert.ToInt64(r.ReturnValue?.Value ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
        if (rv != 0) throw new InvalidOperationException($"{className}.{method} returned {rv}");
    }

    public void Dispose() => _session.Dispose();
}

internal static class CimExtensions
{
    public static object? Get(this CimInstance i, string name) => i.CimInstanceProperties[name]?.Value;

    public static string? Str(this CimInstance i, string name) => i.Get(name)?.ToString();

    public static int? Int(this CimInstance i, string name) => i.Get(name) is { } v ? Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    public static bool Bool(this CimInstance i, string name) => i.Get(name) is bool b && b;

    public static DateTime? Date(this CimInstance i, string name)
    {
        var v = i.Get(name);
        return v is DateTime d && d.Year > 1601 ? d.ToLocalTime() : null;
    }
}
