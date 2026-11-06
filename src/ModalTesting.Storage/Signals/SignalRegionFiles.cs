using System.Globalization;
using System.Text.Json;
using ModalTesting.Core.Signals;

namespace ModalTesting.Storage.Signals;

public static partial class SignalAnalysisFiles
{
    public static Task SaveRegionsAsync(string path, string recording, SignalRecordingIdentity identity, SignalRegionGroup group, CancellationToken token = default)
    {
        if (!string.Equals(Path.GetExtension(path), ".mtsignalset", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("分析集合须使用 .mtsignalset 扩展名。");
        ProtectRecording(path, recording);
        var relative = Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(path))!, recording);
        var collection = new SignalRegionCollection("modal-testing-signal-regions", 1, relative, identity, group);
        collection.Validate();
        var json = JsonSerializer.Serialize(collection, SignalFileFormat.Json);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 262144) throw new FormatException("分析集合文件过大。");
        return AtomicWriteAsync(path, writer => writer.WriteAsync(json), token);
    }

    public static async Task<SignalRegionCollection> ReadRegionsAsync(string path, CancellationToken token = default)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > 262144) throw new FormatException("分析集合文件过大。");
        var collection = await JsonSerializer.DeserializeAsync<SignalRegionCollection>(file, SignalFileFormat.Json, token)
            ?? throw new FormatException("分析集合为空。");
        collection.Validate(); return collection;
    }

    public static Task ExportRegionComparisonAsync(string path, string recording, IReadOnlyList<SignalRegionResult> rows,
        CancellationToken token = default, IProgress<SignalOperationProgress>? progress = null)
    {
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("比较输出须使用 .csv 扩展名。");
        ProtectRecording(path, recording); SignalRegionComparison.Validate(rows);
        return AtomicWriteAsync(path, async writer =>
        {
            await writer.WriteLineAsync("region_id,region_name,kind,name,value,unit");
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                foreach (var metadata in Metadata(row.Result).Prepend(["source", "recording_file", Path.GetFileName(recording), ""])
                    .Prepend(["region", "note", row.Region.Note, ""]))
                    await writer.WriteLineAsync(string.Join(',', new[] { row.Region.Id.ToString(), row.Region.Name }.Concat(metadata).Select(Cell)));
            }
            await writer.WriteLineAsync();
            await writer.WriteLineAsync("region_id,region_name,frequency_Hz,fft_first_segment_peak,power_spectrum,power_density,amplitude_unit,power_unit,density_unit");
            var total = rows.Sum(r => (long)r.Result.Spectrum.Count); long done = 0;
            progress?.Report(new("导出区段比较", 0, total, "频点"));
            foreach (var row in rows)
            {
                var c = row.Result.Options.CalibrationForChannel();
                foreach (var p in row.Result.Spectrum)
                {
                    token.ThrowIfCancellationRequested();
                    await writer.WriteLineAsync(string.Join(',', new[] { row.Region.Id.ToString(), row.Region.Name, Number(p.FrequencyHz),
                        Number(p.FftPeakAmplitude), Number(p.PowerSpectrum), Number(p.PowerDensity), c.UnitLabel(), c.PowerUnitLabel(), c.PowerUnitLabel() + "/Hz" }.Select(Cell)));
                    if (++done % 1024 == 0) progress?.Report(new("导出区段比较", done, total, "频点"));
                }
            }
            progress?.Report(new("导出区段比较", total, total, "频点"));
        }, token);
    }

    private static void ProtectRecording(string path, string recording)
    {
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(recording), StringComparison.OrdinalIgnoreCase))
            throw new IOException("不能用分析输出覆盖原始记录。");
    }
}
