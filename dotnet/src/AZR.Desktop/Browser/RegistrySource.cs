using System.Collections;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Windows;

namespace Azr.Desktop.Browser;

/// <summary>Remote Registry: keys and values through StdRegProv, with edit, new and delete.</summary>
public sealed class RegistrySource : IBrowserSource, IDisposable
{
    private static readonly string[] Kinds = ["REG_SZ", "REG_EXPAND_SZ", "REG_DWORD", "REG_QWORD", "REG_MULTI_SZ", "REG_BINARY"];
    private readonly RegistryService _svc;
    private readonly bool _demo;
    private (string Name, RegKind Kind, string Data) _value;
    private string _key = string.Empty;

    public RegistrySource(string computer, bool demo = false)
    {
        _svc = new RegistryService(computer);
        _demo = demo;
        BrowserAction Act(string label, Risk risk, bool sel, Func<BrowserContext, string?> prep, Func<BrowserContext, CancellationToken, Task> run) =>
            new(label, risk, sel, prep, _demo ? (_, ct) => Task.Delay(300, ct) : run);

        DefaultAction = Act("Edit value", Risk.Change, true, ctx =>
        {
            var row = ctx.Rows.Count == 1 && ctx.Rows[0] is RegistryRow { IsKey: false, Kind: not null } r ? r : throw new InvalidOperationException("Select one value to edit.");
            var kind = row.Kind!.Value;
            var v = FormDialog.Show(ctx.Owner, $"Edit {row.Name}", "Save",
                [new FormField("Name", row.Name, ReadOnly: true), new FormField("Type", RegistryText.KindName(kind), ReadOnly: true),
                 new FormField(DataLabel(kind), row.EditText, Multiline: kind == RegKind.MultiString)],
                vals => RegistryText.ParseData(kind, vals[2]));
            if (v is null) return null;
            _value = (RegistryService.ValueName(row), kind, v[2]);
            return $"Set {row.KeyPath}\\{row.Name} ({RegistryText.KindName(kind)})";
        }, (ctx, ct) => _svc.SetAsync(RegPath.Parse(ctx.CurrentPath), _value.Name, _value.Kind, _value.Data, ct));

        Actions =
        [
            DefaultAction,
            Act("New value", Risk.Change, false, ctx =>
            {
                var v = FormDialog.Show(ctx.Owner, "New value", "Create",
                    [new FormField("Name"), new FormField("Type", "REG_SZ", Kinds), new FormField("Data (DWORD/QWORD: decimal or 0x hex; multi-string: one per line)", Multiline: true)],
                    vals =>
                    {
                        if (string.IsNullOrWhiteSpace(vals[0])) throw new ArgumentException("A name is required.");
                        RegistryText.ParseData(RegistryText.ParseKind(vals[1]), vals[2]);
                    });
                if (v is null) return null;
                _value = (v[0].Trim(), RegistryText.ParseKind(v[1]), v[2]);
                return $"Create value {ctx.CurrentPath}\\{_value.Name} ({v[1]})";
            }, (ctx, ct) => _svc.SetAsync(RegPath.Parse(ctx.CurrentPath), _value.Name, _value.Kind, _value.Data, ct)),
            Act("New key", Risk.Change, false, ctx =>
            {
                var name = FormDialog.Ask(ctx.Owner, "New key", $"Name of the new key under {ctx.CurrentPath}", "New Key #1", "Create");
                if (name is null) return null;
                RegPath.Parse(ctx.CurrentPath).Child(name);
                _key = name;
                return $"Create key {ctx.CurrentPath}\\{name}";
            }, (ctx, ct) => _svc.CreateKeyAsync(RegPath.Parse(ctx.CurrentPath), _key, ct)),
            Act("Delete", Risk.Destructive, true, ctx => "Delete " + string.Join(", ", ctx.Rows.Cast<RegistryRow>().Select(r => r.IsKey ? r.KeyPath : $"{r.KeyPath}\\{r.Name}")),
                async (ctx, ct) => { foreach (RegistryRow r in ctx.Rows) await _svc.DeleteAsync(r, ct); }),
        ];
    }

    private static string DataLabel(RegKind kind) => kind switch
    {
        RegKind.DWord or RegKind.QWord => "Data (decimal, or hex with 0x)",
        RegKind.MultiString => "Data (one entry per line)",
        RegKind.Binary => "Data (hex bytes)",
        _ => "Data",
    };

    public string Title => $"Remote Registry - {_svc.Computer}";
    public string Subtitle => _demo ? "Demo data: no device is contacted" : $"Registry of {_svc.Computer} over CIM (StdRegProv), with your own rights";
    public string Computer => _svc.Computer;
    public string StartPath => @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\SMS\Mobile Client";
    public string EmptyText => "This key has no subkeys or values.";
    public BrowserAction? DefaultAction { get; }
    public IReadOnlyList<BrowserAction> Actions { get; }

    public Task<IReadOnlyList<BrowserPlace>> PlacesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<BrowserPlace>>(
    [
        new("HKEY_LOCAL_MACHINE", Glyphs.Computer, "HKEY_LOCAL_MACHINE"),
        new("HKEY_USERS", Glyphs.People, "HKEY_USERS"),
        new("HKEY_CLASSES_ROOT", Glyphs.List, "HKEY_CLASSES_ROOT"),
        new("HKEY_CURRENT_CONFIG", Glyphs.Info, "HKEY_CURRENT_CONFIG"),
        new("Installed software", Glyphs.Apps, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        new("Run at startup", Glyphs.Play, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
        new("Policies", Glyphs.Admin, @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft"),
        new("ConfigMgr client", Glyphs.Component, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\CCM"),
        new("Windows Update policy", Glyphs.Updates, @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate"),
    ]);

    public string Normalize(string path) => RegPath.Parse(path).ToString();

    public string? Parent(string path) => RegPath.Parse(path).Parent?.ToString();

    public async Task<IList> ListAsync(string path, CancellationToken ct) => _demo ? DemoData.Registry(path) : await _svc.ListAsync(RegPath.Parse(path), ct);

    public string? ChildPath(object row) => row is RegistryRow { IsKey: true } r ? r.KeyPath : null;

    public void Dispose() => _svc.Dispose();
}
