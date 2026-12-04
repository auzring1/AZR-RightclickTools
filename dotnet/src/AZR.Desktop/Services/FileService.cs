using Azr.Core;

namespace Azr.Desktop.Services;

/// <summary>Remote File Explorer over the admin shares (\\PC\C$), with the signed-in user's rights.</summary>
public sealed class FileService(string computer)
{
    public string Computer { get; } = computer;

    private string Unc(string path) => RemotePaths.ToUnc(Computer, path);

    /// <summary>Fixed drives of the device, read over CIM; C: if that fails.</summary>
    public async Task<IReadOnlyList<string>> DrivesAsync(CancellationToken ct)
    {
        try
        {
            using var c = await CimClient.ConnectAsync(Computer, ct);
            return await Task.Run(() => c.Query(@"root\cimv2", "Win32_LogicalDisk", ct, "DriveType = 3")
                .Select(d => d.Str("DeviceID")).Where(d => d is { Length: 2 }).Select(d => d! + "\\").OrderBy(d => d).ToList(), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return [@"C:\"]; }
    }

    public Task<List<FileRow>> ListAsync(string path, CancellationToken ct) => Task.Run(() =>
    {
        var dir = new DirectoryInfo(Unc(path));
        if (!dir.Exists) throw new DirectoryNotFoundException($"{path} does not exist on {Computer}, or the admin share C$ is not reachable.");
        var rows = new List<FileRow>();
        foreach (var e in dir.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
        {
            ct.ThrowIfCancellationRequested();
            var folder = e is DirectoryInfo;
            var bytes = e is FileInfo f ? f.Length : 0;
            rows.Add(new FileRow(e.Name, folder ? "Folder" : TypeName(e.Extension), folder ? string.Empty : RemotePaths.Size(bytes), e.LastWriteTime,
                Attr(e.Attributes), RemotePaths.Combine(path, e.Name), folder, bytes));
        }
        return rows.OrderByDescending(r => r.IsFolder).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }, ct);

    private static string TypeName(string ext) => string.IsNullOrEmpty(ext) ? "File" : ext.TrimStart('.').ToUpperInvariant() + " file";

    private static string Attr(FileAttributes a) => string.Concat(
        a.HasFlag(FileAttributes.ReadOnly) ? "R" : "", a.HasFlag(FileAttributes.Hidden) ? "H" : "", a.HasFlag(FileAttributes.System) ? "S" : "",
        a.HasFlag(FileAttributes.Compressed) ? "C" : "", a.HasFlag(FileAttributes.Encrypted) ? "E" : "");

    /// <summary>Copies a file or folder from the device into a local folder.</summary>
    public Task DownloadAsync(FileRow row, string localFolder, CancellationToken ct) => Task.Run(() =>
    {
        var target = Path.Combine(localFolder, row.Name);
        if (row.IsFolder) CopyTree(new DirectoryInfo(Unc(row.FullPath)), target, ct);
        else File.Copy(Unc(row.FullPath), target, overwrite: false);
    }, ct);

    /// <summary>Copies local files into a folder on the device. Existing files are not overwritten.</summary>
    public Task UploadAsync(IEnumerable<string> localFiles, string remoteFolder, CancellationToken ct) => Task.Run(() =>
    {
        foreach (var f in localFiles)
        {
            ct.ThrowIfCancellationRequested();
            File.Copy(f, Unc(RemotePaths.Combine(remoteFolder, Path.GetFileName(f))), overwrite: false);
        }
    }, ct);

    public Task CreateFolderAsync(string folder, string name, CancellationToken ct) => Task.Run(() =>
    {
        var unc = Unc(RemotePaths.Combine(folder, name));
        if (Path.Exists(unc)) throw new IOException($"{name} already exists.");
        Directory.CreateDirectory(unc);
    }, ct);

    public Task RenameAsync(FileRow row, string newName, CancellationToken ct) => Task.Run(() =>
    {
        var parent = RemotePaths.Parent(row.FullPath) ?? throw new InvalidOperationException("A drive cannot be renamed.");
        var dest = Unc(RemotePaths.Combine(parent, newName));
        if (row.IsFolder) Directory.Move(Unc(row.FullPath), dest); else File.Move(Unc(row.FullPath), dest);
    }, ct);

    public Task DeleteAsync(FileRow row, CancellationToken ct) => Task.Run(() =>
    {
        if (RemotePaths.Parent(row.FullPath) is null) throw new InvalidOperationException("A drive root cannot be deleted.");
        if (row.IsFolder) Directory.Delete(Unc(row.FullPath), recursive: true); else File.Delete(Unc(row.FullPath));
    }, ct);

    /// <summary>Copies a file to %TEMP%\AZR\computer and opens the copy with its local default app (CMTrace for .log when installed).</summary>
    public Task<string> OpenCopyAsync(FileRow row, CancellationToken ct) => Task.Run(() =>
    {
        if (row.IsFolder) throw new InvalidOperationException("Open a folder by double-clicking it.");
        if (row.Bytes > 200L * 1024 * 1024) throw new InvalidOperationException("Files over 200 MB are not opened directly. Use Download.");
        var dir = Path.Combine(Path.GetTempPath(), "AZR", Computer);
        Directory.CreateDirectory(dir);
        var local = Path.Combine(dir, row.Name);
        File.Copy(Unc(row.FullPath), local, overwrite: true);
        return local;
    }, ct);

    private static void CopyTree(DirectoryInfo src, string dest, CancellationToken ct)
    {
        Directory.CreateDirectory(dest);
        foreach (var f in src.EnumerateFiles()) { ct.ThrowIfCancellationRequested(); f.CopyTo(Path.Combine(dest, f.Name), overwrite: false); }
        foreach (var d in src.EnumerateDirectories()) CopyTree(d, Path.Combine(dest, d.Name), ct);
    }
}
