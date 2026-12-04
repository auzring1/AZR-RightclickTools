using System.Collections;
using System.Diagnostics;
using Azr.Core;
using Azr.Desktop.Services;
using Azr.Desktop.Windows;
using Microsoft.Win32;

namespace Azr.Desktop.Browser;

/// <summary>Remote File Explorer: folders and files on the device through its admin shares.</summary>
public sealed class FileSource : IBrowserSource
{
    private readonly FileService _svc;
    private readonly bool _demo;
    private string _input = string.Empty;
    private string[] _files = [];

    public FileSource(string computer, bool demo = false)
    {
        _svc = new FileService(computer);
        _demo = demo;
        BrowserAction Act(string label, Risk risk, bool sel, Func<BrowserContext, string?> prep, Func<BrowserContext, CancellationToken, Task> run, bool confirm = true) =>
            new(label, risk, sel, prep, _demo ? (_, ct) => Task.Delay(300, ct) : run, confirm);

        DefaultAction = Act("Open", Risk.Read, true, ctx => Single(ctx).IsFolder ? null : $"Open {Single(ctx).FullPath}", async (ctx, ct) =>
        {
            var local = await _svc.OpenCopyAsync(Single(ctx), ct);
            Process.Start(new ProcessStartInfo(local) { UseShellExecute = true });
        }, confirm: false);
        Actions =
        [
            DefaultAction,
            Act("Download", Risk.Read, true, ctx =>
            {
                var dlg = new OpenFolderDialog { Title = "Download to" };
                if (dlg.ShowDialog(ctx.Owner) != true) return null;
                _input = dlg.FolderName;
                return $"Download {ctx.Rows.Count} item(s) from {ctx.CurrentPath} to {_input}";
            }, async (ctx, ct) => { foreach (FileRow r in ctx.Rows) await _svc.DownloadAsync(r, _input, ct); }, confirm: false),
            Act("Upload", Risk.Change, false, ctx =>
            {
                var dlg = new OpenFileDialog { Title = $"Upload to {ctx.CurrentPath}", Multiselect = true };
                if (dlg.ShowDialog(ctx.Owner) != true) return null;
                _files = dlg.FileNames;
                return $"Upload {string.Join(", ", _files.Select(Path.GetFileName))} to {ctx.CurrentPath}";
            }, (ctx, ct) => _svc.UploadAsync(_files, ctx.CurrentPath, ct)),
            Act("New folder", Risk.Change, false, ctx =>
            {
                var name = FormDialog.Ask(ctx.Owner, "New folder", $"Name of the new folder in {ctx.CurrentPath}", "New folder", "Create");
                if (name is null) return null;
                _input = name;
                return $"Create folder {RemotePaths.Combine(ctx.CurrentPath, name)}";
            }, (ctx, ct) => _svc.CreateFolderAsync(ctx.CurrentPath, _input, ct), confirm: false),
            Act("Rename", Risk.Change, true, ctx =>
            {
                var row = Single(ctx);
                var name = FormDialog.Ask(ctx.Owner, "Rename", $"New name for {row.Name}", row.Name, "Rename");
                if (name is null || name == row.Name) return null;
                _input = name;
                return $"Rename {row.FullPath} to {name}";
            }, (ctx, ct) => _svc.RenameAsync(Single(ctx), _input, ct)),
            Act("Delete", Risk.Destructive, true, ctx => "Delete " + string.Join(", ", ctx.Rows.Cast<FileRow>().Select(r => r.FullPath)),
                async (ctx, ct) => { foreach (FileRow r in ctx.Rows) await _svc.DeleteAsync(r, ct); }),
        ];
    }

    private static FileRow Single(BrowserContext ctx) =>
        ctx.Rows.Count == 1 && ctx.Rows[0] is FileRow r ? r : throw new InvalidOperationException("Select one item.");

    public string Title => $"Remote File Explorer - {_svc.Computer}";
    public string Subtitle => _demo ? "Demo data: no device is contacted" : $"Files on {_svc.Computer} through its admin shares, with your own rights";
    public string Computer => _svc.Computer;
    public string StartPath => @"C:\Windows\CCM\Logs";
    public string EmptyText => "This folder is empty.";
    public BrowserAction? DefaultAction { get; }
    public IReadOnlyList<BrowserAction> Actions { get; }

    public async Task<IReadOnlyList<BrowserPlace>> PlacesAsync(CancellationToken ct)
    {
        var drives = _demo ? [@"C:\", @"D:\"] : await _svc.DrivesAsync(ct);
        return drives.Select(d => new BrowserPlace($"Drive {d.TrimEnd('\\')}", Glyphs.Disk, d))
            .Concat(RemotePaths.Places.Select(p => new BrowserPlace(p.Label, Glyphs.Folder, p.Path))).ToList();
    }

    public string Normalize(string path) => RemotePaths.Normalize(path);

    public string? Parent(string path) => RemotePaths.Parent(path);

    public async Task<IList> ListAsync(string path, CancellationToken ct) => _demo ? DemoData.Files(path) : await _svc.ListAsync(path, ct);

    public string? ChildPath(object row) => row is FileRow { IsFolder: true } f ? f.FullPath : null;
}
