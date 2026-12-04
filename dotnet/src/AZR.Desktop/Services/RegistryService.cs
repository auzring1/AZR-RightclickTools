using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>Remote Registry through StdRegProv over CIM. One session is kept open while the window is open.</summary>
public sealed class RegistryService(string computer) : IDisposable
{
    private CimClient? _client;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public string Computer { get; } = computer;

    private async Task<T> With<T>(Func<CimClient, T> work, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _client ??= await CimClient.ConnectAsync(Computer, ct);
            return await Task.Run(() => work(_client), ct);
        }
        finally { _gate.Release(); }
    }

    public Task<List<RegistryRow>> ListAsync(RegPath path, CancellationToken ct) => With(c =>
    {
        var hive = (uint)path.Hive;
        var rows = c.RegSubKeys(path.SubKey, hive).OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .Select(k => new RegistryRow(k, "Key", string.Empty, path.Child(k).ToString(), true, null)).ToList();
        foreach (var (name, kindCode) in c.RegValues(path.SubKey, hive).OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            RegKind? kind = Enum.IsDefined(typeof(RegKind), kindCode) ? (RegKind)kindCode : null;
            var raw = kind is not null ? c.RegGet(path.SubKey, name, kindCode, hive) : null;
            var data = kind is { } k ? RegistryText.Format(k, raw) : "(unsupported type)";
            rows.Add(new RegistryRow(name.Length == 0 ? "(Default)" : name, RegistryText.KindName(kind), data, path.ToString(), false, kind,
                kind is { } k2 ? RegistryText.EditText(k2, raw) : string.Empty));
        }
        return rows;
    }, ct);

    public Task SetAsync(RegPath key, string valueName, RegKind kind, string text, CancellationToken ct) => With(c =>
    {
        c.RegSet(key.SubKey, valueName, (int)kind, RegistryText.ParseData(kind, text), (uint)key.Hive);
        return true;
    }, ct);

    public Task CreateKeyAsync(RegPath parent, string name, CancellationToken ct) => With(c => { c.RegCreateKey(parent.Child(name).SubKey, (uint)parent.Hive); return true; }, ct);

    public Task DeleteAsync(RegistryRow row, CancellationToken ct) => With(c =>
    {
        if (row.IsKey)
        {
            var p = RegPath.Parse(row.KeyPath);
            if (p.SubKey.Length == 0) throw new InvalidOperationException("A hive cannot be deleted.");
            if (c.RegSubKeys(p.SubKey, (uint)p.Hive).Count > 0) throw new InvalidOperationException($"{row.Name} has subkeys. Delete those first.");
            c.RegDeleteKey(p.SubKey, (uint)p.Hive);
        }
        else
        {
            var p = RegPath.Parse(row.KeyPath);
            c.RegDeleteValue(p.SubKey, ValueName(row), (uint)p.Hive);
        }
        return true;
    }, ct);

    public static string ValueName(RegistryRow row) => row.Name == "(Default)" ? string.Empty : row.Name;

    public void Dispose()
    {
        _client?.Dispose();
        _gate.Dispose();
    }
}
