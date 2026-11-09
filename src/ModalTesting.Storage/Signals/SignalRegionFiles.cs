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
        var collection = new SignalRegionCollection("modal-testing-signal-regions", identity.ChannelCount is null ? 2 : 3, relative, identity, group);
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
        CancellationToken token = default, IProgress<SignalOperationProgress>? progress = null, SignalBandComparison? band = null)
    {
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("比较输出须使用 .csv 扩展名。");
        ProtectRecording(path, recording); SignalRegionComparison.Validate(rows);
        band?.ValidateSources(rows);
        return AtomicWriteAsync(path, async writer =>
        {
            await writer.WriteLineAsync("region_id,region_name,kind,name,value,unit");
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                foreach (var metadata in Metadata(row.Result).Prepend(["source", "recording_file", Path.GetFileName(recording), ""])
                    .Prepend(["region", "note", row.Region.Note, ""]))
                    await writer.WriteLineAsync(string.Join(',', new[] { row.Region.Id.ToString(), row.Region.Name }.Concat(metadata).Select(Cell)));
                if (band is not null)
                    foreach (var metadata in BandMetadata(band, band.Rows.Single(r => r.Source.Region.Id == row.Region.Id)))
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

    private static IEnumerable<string[]> BandMetadata(SignalBandComparison comparison, SignalBandRegionResult row)
    {
        var band = comparison.Band; var p = row.Power; var c = row.Source.Result.Options.CalibrationForChannel();
        var reference = comparison.Rows.FirstOrDefault(r => r.Source.Region.Id == band.ReferenceId);
        yield return ["band", "method", "one_sided_linear_psd_rectangle_sum_inclusive_grid_centers", ""];
        yield return ["band", "requested_min", Number(band.MinimumHz), "Hz"];
        yield return ["band", "requested_max", Number(band.MaximumHz), "Hz"];
        yield return ["band", "first_bin", Number(p.FirstHz), "Hz"];
        yield return ["band", "last_bin", Number(p.LastHz), "Hz"];
        yield return ["band", "bin_width", Number(p.BinWidthHz), "Hz"];
        yield return ["band", "bin_count", p.BinCount.ToString(CultureInfo.InvariantCulture), ""];
        yield return ["band", "mean_square", Number(p.MeanSquare), c.PowerUnitLabel()];
        yield return ["band", "rms_psd_estimate", Number(p.Rms), c.UnitLabel()];
        yield return ["band", "full_psd_mean_square", Number(p.FullMeanSquare), c.PowerUnitLabel()];
        yield return ["band", "share_of_full_psd", p.SharePercent is { } share ? Number(share) : "", "%"];
        yield return ["band", "share_status", p.SharePercent is null ? "全频带均方值为零" : "可计算", ""];
        yield return ["band", "resolution_status", p.IsNarrow ? "少于三个频点，请检查分辨率" : "", ""];
        yield return ["band", "reference_id", band.ReferenceId?.ToString() ?? "", ""];
        yield return ["band", "reference_name", reference?.Source.Region.Name ?? "", ""];
        yield return ["band", "rms_change_from_reference", row.RmsChangePercent is { } change ? Number(change) : "", "%"];
        yield return ["band", "reference_status", row.ReferenceStatus, ""];
    }

    private static void ProtectRecording(string path, string recording)
    {
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(recording), StringComparison.OrdinalIgnoreCase))
            throw new IOException("不能用分析输出覆盖原始记录。");
    }
}
