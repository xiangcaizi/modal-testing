using System.Security.Cryptography;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    public Task SaveFileAsync(string path, ModalProject project, CancellationToken cancellationToken = default) =>
        SaveArchiveAsync(path, project, cancellationToken);

    // Copy immutable data first; atomically replace the small manifest last. Never delete previous archive files.
    public Task<ModalProject> SaveArchiveAsync(string path, ModalProject project, CancellationToken token = default,
        IProgress<string>? progress = null, ISignalSpaceProbe? spaceProbe = null) => Task.Run(async () =>
    {
        token.ThrowIfCancellationRequested(); ArgumentNullException.ThrowIfNull(project);
        var target = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(target), ".mtproj", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("工程文件须使用 .mtproj 扩展名。");
        using var lease = new FileStream(target + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (project.Signals is null || project.Signals.Records.Count == 0)
        { await SaveManifestAsync(target, project, token); return project; }
        var directory = Path.Combine(Path.GetDirectoryName(target)!, Path.GetFileNameWithoutExtension(target) + ".data");
        // A persistent empty lock file avoids races between two writers to the same archive.
        if (Directory.Exists(directory) && File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("工程数据目录是链接，请选择普通目录保存副本。");
        Directory.CreateDirectory(directory);
        var created = new List<string>(); var staged = new List<ProjectSignalRecord>(); var committed = false;
        try
        {
            foreach (var entry in project.Signals.Records)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report($"正在核对信号 {staged.Count + 1}/{project.Signals.Records.Count}：{Path.GetFileName(entry.Record.Path)}");
                using var reader = await OpenArchivedSignalAsync(entry, token);
                var hash = entry.Sha256 ?? await HashSignalAsync(reader.FilePath, token);
                var displayName = string.IsNullOrWhiteSpace(entry.Name) ? Path.GetFileName(entry.Record.Path) : entry.Name;
                var stem = new string(Path.GetFileNameWithoutExtension(displayName).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).Take(48).ToArray());
                var destination = Path.Combine(directory, $"{stem}-{entry.Record.Id:N}.mtsignal");
                if (!string.Equals(reader.FilePath, destination, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(destination))
                    {
                        if (File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint) ||
                            await HashSignalAsync(destination, token) != hash)
                            throw new IOException("工程数据目录已有同名但不一致的文件；未覆盖任何数据。");
                    }
                    else
                    {
                        var bytes = new FileInfo(reader.FilePath).Length;
                        var available = (spaceProbe ?? new WindowsSignalSpaceProbe()).AvailableBytes(directory);
                        if (available - SignalStorageMonitor.ReserveBytes < bytes) throw new IOException("归档空间不足，需容纳原始记录并保留 256 MiB。");
                        var temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
                        try
                        {
                            await using (var source = new FileStream(reader.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous))
                            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
                            {
                                using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                                var buffer = new byte[1024 * 1024]; long copied = 0;
                                var clock = System.Diagnostics.Stopwatch.StartNew();
                                int read;
                                while ((read = await source.ReadAsync(buffer, token)) != 0)
                                {
                                    await output.WriteAsync(buffer.AsMemory(0, read), token); digest.AppendData(buffer, 0, read); copied += read;
                                    if (clock.ElapsedMilliseconds > 200)
                                    { progress?.Report($"归档信号 {staged.Count + 1}/{project.Signals.Records.Count}：{copied / 1048576d:F1}/{bytes / 1048576d:F1} MiB"); clock.Restart(); }
                                }
                                if (Convert.ToHexString(digest.GetHashAndReset()) != hash) throw new IOException("复制校验不一致，工程未提交。");
                                await output.FlushAsync(token); output.Flush(true);
                            }
                            token.ThrowIfCancellationRequested(); File.Move(temporary, destination); created.Add(destination);
                        }
                        finally { TryRemoveCreatedFile(temporary); }
                    }
                }
                staged.Add(entry with { Record = entry.Record with { Path = destination }, Sha256 = hash,
                    Name = string.IsNullOrWhiteSpace(entry.Name) ? Path.GetFileName(entry.Record.Path) : entry.Name });
            }
            var saved = WithSignals(project, new(project.Signals.ActiveId, staged));
            progress?.Report("原始记录归档完成，正在提交工程…");
            await SaveManifestAsync(target, saved, token); committed = true; return saved;
        }
        finally { if (!committed) foreach (var file in created) TryRemoveCreatedFile(file); }
    }, token);

    private static void TryRemoveCreatedFile(string file)
    { try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    public static ModalProject WithSignals(ModalProject project, ProjectSignals? signals) => new(project.Measurements,
        project.SelectedMeasurementId, project.Cmp, project.SelectedModeNumber, project.VoltageRecord, project.SharedModal,
        project.Structure, project.SignalSetup, signals, project.SignalSensors, project.Workbench, project.AdvancedSharedModal, project.Cmif, project.Polyreference, project.AnalysisVersions);

    public static async Task<string> HashSignalAsync(string path, CancellationToken token = default)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, token));
    }

    public static async Task<SignalFileReader> OpenArchivedSignalAsync(ProjectSignalRecord entry, CancellationToken token = default)
    {
        entry.Validate();
        var reader = await SignalFileReader.OpenAsync(entry.Record.Path, token);
        try
        {
            if (!entry.Record.Matches(reader) || entry.Sha256 is { } hash && await HashSignalAsync(reader.FilePath, token) != hash)
                throw new FormatException("信号记录的身份、通道或文件摘要不匹配；原工程保持不变。");
            return reader;
        }
        catch { reader.Dispose(); throw; }
    }

    private static ProjectDocument RelativeSignalPaths(ProjectDocument document, string target) => document.Signals is null ? document :
        document with { Signals = document.Signals with { Records = document.Signals.Records.Select(e => e with
        { Record = e.Record with { Path = Path.GetRelativePath(Path.GetDirectoryName(target)!, e.Record.Path) } }).ToArray() } };

    private static ProjectDocument ResolveSignalPaths(ProjectDocument document, string projectPath)
    {
        if (document.Signals is not { } signals) return document;
        if (signals.Records is null || signals.Records.Any(e => e?.Record is null)) throw new FormatException("工程信号清单缺失。");
        var root = Path.GetDirectoryName(Path.GetFullPath(projectPath))!;
        var records = signals.Records.Select(e =>
        {
            var path = e.Record.Path;
            if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':') ||
                path.Split('/', '\\').Any(p => p is ".." or "." or "") || !path.EndsWith(".mtsignal", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("工程信号路径须为工程目录内的相对路径。");
            var full = Path.GetFullPath(path, root);
            var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new FormatException("信号路径超出工程目录。");
            // Reject junctions rather than silently reading unrelated data outside a moved archive.
            for (var parent = Path.GetDirectoryName(full); parent is not null && !string.Equals(parent, root, StringComparison.OrdinalIgnoreCase); parent = Path.GetDirectoryName(parent))
                if (Directory.Exists(parent) && File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint)) throw new FormatException("工程信号目录不能是链接。");
            if (File.Exists(full) && File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint)) throw new FormatException("工程信号文件不能是链接。");
            return e with { Record = e.Record with { Path = full } };
        }).ToArray();
        return document with { Signals = signals with { Records = records } };
    }
}
