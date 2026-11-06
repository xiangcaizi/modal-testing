using System.IO;
using System.IO.Compression;
using System.Text.Json;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.Reporting;

/// <summary>Frozen output bytes: preview, PDF and figures share the same captured result.</summary>
public sealed class PreparedReport(AnalysisReport snapshot, byte[] pdf, IReadOnlyList<byte[]> pages, IReadOnlyList<ReportFigure> figures, IReadOnlyList<string> notes)
{
    public AnalysisReport Snapshot { get; } = snapshot;
    public ReadOnlyMemory<byte> Pdf { get; } = pdf;
    public IReadOnlyList<byte[]> Pages { get; } = pages;
    public IReadOnlyList<ReportFigure> Figures { get; } = figures;
    public IReadOnlyList<string> Notes { get; } = notes;
    public byte[] CreateFigureArchive(CancellationToken token = default)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            var manifest = new { Schema = AnalysisReport.Schema, Snapshot.Id, Snapshot.ProjectName, Snapshot.ProjectState, Snapshot.SoftwareVersion, Snapshot.Created,
                Source = Snapshot.Source.ToString(), Snapshot.InputFingerprint, Snapshot.Fields, Snapshot.Warnings, Notes, Snapshot.Tables,
                Figures = Figures.Select(f => new { f.Name, f.Caption }), Structure = Snapshot.Source == ExportSource.SharedModes ? new { Snapshot.Project.Structure.Edges, Projection = "Isometric", PhaseDegrees = 0, AmplitudeFraction = .15 } : null };
            using (var file = zip.CreateEntry("report-manifest.json").Open()) JsonSerializer.Serialize(file, manifest, new JsonSerializerOptions { WriteIndented = true });
            foreach (var figure in Figures) { token.ThrowIfCancellationRequested(); using var file = zip.CreateEntry(figure.Name).Open(); file.Write(figure.Png); }
        }
        token.ThrowIfCancellationRequested(); return memory.ToArray();
    }
    public static async Task WriteFileAsync(string path, ReadOnlyMemory<byte> bytes, string extension, bool overwrite = false, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); var target = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(target), extension, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"请选择 {extension} 文件。");
        if (bytes.Length > 128 * 1024 * 1024) throw new ArgumentException("报告输出超过 128 MiB 上限，请减少报告范围。");
        if (!overwrite && File.Exists(target)) throw new IOException("目标文件已存在。");
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            { await stream.WriteAsync(bytes, token); await stream.FlushAsync(token); stream.Flush(true); }
            token.ThrowIfCancellationRequested();
            if (overwrite && File.Exists(target)) File.Replace(temporary, target, null); else File.Move(temporary, target);
        }
        finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
