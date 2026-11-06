using System.Text.Json;
using ModalTesting.Core.Signals;

namespace ModalTesting.Storage.Signals;

/// <summary>Per-user local convenience state, never raw signal data or computed results.</summary>
public sealed class SignalWorkspaceStore(string path)
{
    private const int MaximumBytes = 8 * 1048576;
    public string FilePath { get; } = Path.GetFullPath(path);
    public IDisposable AcquireWriterLease()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        // Keep the handle for the workspace lifetime. A crashed process releases it automatically.
        // Leave the empty lock file in place to avoid delete/recreate races between instances.
        return new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    public async Task<SignalWorkspace> ReadAsync(CancellationToken token = default)
    {
        if (!File.Exists(FilePath)) return SignalWorkspace.Empty;
        await using var file = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > MaximumBytes) throw new FormatException("工作区文件超过大小限制。");
        var workspace = await JsonSerializer.DeserializeAsync<SignalWorkspace>(file, SignalFileFormat.Json, token)
            ?? throw new FormatException("工作区文件为空。");
        workspace.Validate(); return workspace;
    }

    public async Task SaveAsync(SignalWorkspace workspace, CancellationToken token = default)
    {
        workspace.Validate(); token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(file, workspace, SignalFileFormat.Json, token);
                if (file.Position > MaximumBytes) throw new FormatException("工作区文件超过大小限制。");
                await file.FlushAsync(token); file.Flush(true);
            }
            token.ThrowIfCancellationRequested(); File.Move(temporary, FilePath, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
