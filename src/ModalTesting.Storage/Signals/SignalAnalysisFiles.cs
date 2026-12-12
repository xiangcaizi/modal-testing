using System.Globalization;
using System.Text;
using System.Text.Json;
using ModalTesting.Core.Signals;

namespace ModalTesting.Storage.Signals;

public static partial class SignalAnalysisFiles
{
    public static Task SaveRecipeAsync(string path, string recording, long samples, SignalAnalysisResult result, CancellationToken token = default) =>
        SaveRecipeAsync(path, recording, samples, result.Header, result.Footer, result.Options, token);

    public static Task SaveRecipeAsync(string path, string recording, long samples, SignalHeader header, SignalFooter footer,
        SignalAnalysisOptions input, CancellationToken token = default) =>
        AtomicWriteAsync(path, async writer =>
        {
            var relative = Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(path))!, recording);
            input.Validate(samples, header.Channels.Count);
            var options = input with { Calibrations = input.Calibrations ?? SignalCalibrationSet.Voltage };
            var recipe = new SignalAnalysisRecipe("modal-testing-signal-analysis", options.Calibrations!.Channels is null ? 2 : 3, relative, header.Id, samples, header.ActualRateHz, footer.Completion, options);
            await writer.WriteAsync(JsonSerializer.Serialize(recipe, SignalFileFormat.Json));
        }, token);

    public static async Task<SignalAnalysisRecipe> ReadRecipeAsync(string path, CancellationToken token = default)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > 65536) throw new FormatException("分析方案文件过大。");
        var recipe = await JsonSerializer.DeserializeAsync<SignalAnalysisRecipe>(file, SignalFileFormat.Json, token);
        if (recipe is null || recipe.Format != "modal-testing-signal-analysis" || recipe.Version is not (1 or 2 or 3) ||
            recipe.RecordingId == Guid.Empty || recipe.RecordingSamples < 256 || string.IsNullOrWhiteSpace(recipe.RecordingFile) ||
            recipe.RecordingFile.Length > 4096 || !Enum.IsDefined(recipe.Completion) || !double.IsFinite(recipe.ActualRateHz) || recipe.ActualRateHz <= 0 || recipe.Options is null)
            throw new FormatException("分析方案无效。");
        if (recipe.Version == 1 && recipe.Options.Calibrations is not null || recipe.Version >= 2 && recipe.Options.Calibrations is null ||
            recipe.Version < 3 && recipe.Options.Calibrations?.Channels is not null || recipe.Version == 3 && recipe.Options.Calibrations?.Channels is null)
            throw new FormatException("分析方案版本与灵敏度设置不一致；不能推测缺失的换算参数。");
        recipe.Options.Validate(recipe.RecordingSamples); return recipe;
    }

    public static Task ExportSpectrumAsync(string path, SignalAnalysisResult result, CancellationToken token = default,
        IProgress<SignalOperationProgress>? progress = null) => AtomicWriteAsync(path, async writer =>
    {
        await writer.WriteLineAsync("kind,name,value,unit");
        foreach (var row in Metadata(result)) await writer.WriteLineAsync(string.Join(',', row.Select(Cell)));
        await writer.WriteLineAsync();
        var calibration = result.Options.CalibrationForChannel();
        await writer.WriteLineAsync($"frequency_Hz,fft_first_segment_peak_{calibration.CsvUnitToken()},power_spectrum_{calibration.CsvPowerUnitToken()},power_density_{calibration.CsvPowerUnitToken()}_per_Hz");
        var completed = 0;
        progress?.Report(new("写入频谱与统计", 0, result.Spectrum.Count, "频点"));
        foreach (var row in result.Spectrum)
        {
            token.ThrowIfCancellationRequested();
            await writer.WriteLineAsync(string.Join(',', new[] { row.FrequencyHz, row.FftPeakAmplitude, row.PowerSpectrum, row.PowerDensity }.Select(Number)));
            if (++completed % 1024 == 0) progress?.Report(new("写入频谱与统计", completed, result.Spectrum.Count, "频点"));
        }
        progress?.Report(new("写入频谱与统计", completed, result.Spectrum.Count, "频点"));
    }, token);

    public static Task ExportTimeAsync(string path, ISignalReader reader, SignalAnalysisOptions options, CancellationToken token = default,
        IProgress<SignalOperationProgress>? progress = null) => AtomicWriteAsync(path, async writer =>
    {
        options.Validate(reader.SampleCount, reader.Header.Channels.Count);
        var calibration = options.CalibrationForChannel(); var scale = calibration.ScalePerVolt();
        progress?.Report(new("写入选段样本", 0, options.SampleCount, "样本"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await writer.WriteLineAsync("recording_id,origin,completion,channel,sample_index,time_s,value_V,converted_value,converted_unit,sensor_kind,sensitivity,sensitivity_unit,scale_per_V");
        var prefix = string.Join(',', new[] { reader.Header.Id.ToString(), reader.Header.Origin.ToString(), reader.Footer.Completion.ToString(), reader.Header.Channels[options.Channel].Name }.Select(Cell));
        var suffix = string.Join(',', new[] { calibration.UnitLabel(), calibration.Kind.ToString(), Number(calibration.Sensitivity), calibration.SensitivityLabel(), Number(scale) }.Select(Cell));
        for (long offset = 0; offset < options.SampleCount;)
        {
            token.ThrowIfCancellationRequested();
            var values = await reader.ReadChannelAsync(options.Channel, options.StartSample + offset, (int)Math.Min(65536, options.SampleCount - offset), token);
            for (var i = 0; i < values.Length; i++)
            {
                if (i % 1024 == 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (clock.ElapsedMilliseconds >= 100)
                    {
                        progress?.Report(new("写入选段样本", offset + i, options.SampleCount, "样本")); clock.Restart();
                    }
                }
                var sample = options.StartSample + offset + i;
                var converted = values[i] * scale;
                if (!double.IsFinite(converted)) throw new ArgumentException("换算后的样本超出计算范围。");
                await writer.WriteLineAsync($"{prefix},{sample.ToString(CultureInfo.InvariantCulture)},{Number(sample / reader.Header.ActualRateHz)},{Number(values[i])},{Number(converted)},{suffix}");
            }
            offset += values.Length;
        }
        progress?.Report(new("写入选段样本", options.SampleCount, options.SampleCount, "样本"));
    }, token);

    private static IEnumerable<string[]> Metadata(SignalAnalysisResult r)
    {
        var calibration = r.Options.CalibrationForChannel();
        yield return ["source", "recording_id", r.Header.Id.ToString(), ""];
        yield return ["source", "origin", r.Header.Origin.ToString(), ""];
        yield return ["source", "device", r.Header.Device, ""];
        yield return ["source", "serial_number", r.Header.SerialNumber, ""];
        yield return ["source", "started_utc", r.Header.StartedUtc.ToString("O", CultureInfo.InvariantCulture), ""];
        yield return ["source", "completion", r.Footer.Completion.ToString(), ""];
        yield return ["source", "completion_message", r.Footer.Message, ""];
        yield return ["source", "channel", r.Header.Channels[r.Options.Channel].Name, "V"];
        yield return ["source", "physical_channel", r.Header.Channels[r.Options.Channel].PhysicalChannel, ""];
        yield return ["source", "coupling", r.Header.Channels[r.Options.Channel].Coupling, ""];
        yield return ["source", "range_peak", Number(r.Header.Channels[r.Options.Channel].RangeVolts), "V"];
        yield return ["source", "excitation", Number(r.Header.Channels[r.Options.Channel].ExcitationAmps), "A"];
        yield return ["settings", "requested_rate", Number(r.Header.RequestedRateHz), "Hz"];
        yield return ["settings", "actual_rate", Number(r.Header.ActualRateHz), "Hz"];
        yield return ["settings", "start_sample", r.Options.StartSample.ToString(CultureInfo.InvariantCulture), "sample"];
        yield return ["settings", "sample_count", r.Options.SampleCount.ToString(CultureInfo.InvariantCulture), "sample"];
        yield return ["settings", "segment_length", r.Options.SegmentLength.ToString(CultureInfo.InvariantCulture), "sample"];
        yield return ["settings", "window", r.Options.Window.ToString(), ""];
        yield return ["settings", "overlap", r.Options.OverlapPercent.ToString(CultureInfo.InvariantCulture), "%"];
        yield return ["settings", "remove_segment_mean", r.Options.RemoveMean.ToString(), ""];
        yield return ["settings", "welch_averages", r.AverageCount.ToString(CultureInfo.InvariantCulture), ""];
        yield return ["settings", "unused_psd_tail", r.UnusedTailSamples.ToString(CultureInfo.InvariantCulture), "sample"];
        yield return ["calibration", "sensor_kind", calibration.Kind.ToString(), ""];
        yield return ["calibration", "sensitivity", Number(calibration.Sensitivity), calibration.SensitivityLabel()];
        yield return ["calibration", "scale_per_volt", Number(calibration.ScalePerVolt()), calibration.UnitLabel() + "/V"];
        yield return ["calibration", "basis", "User-entered sensitivity; not a physical calibration certificate", ""];
        yield return ["units", "waveform_and_fft", "", calibration.UnitLabel()];
        yield return ["units", "power_spectrum", "", calibration.PowerUnitLabel()];
        yield return ["units", "power_density", "", calibration.PowerUnitLabel() + "/Hz"];
        if (r.Quality is { } q)
        {
            yield return ["quality_raw_voltage", "absolute_peak", Number(q.AbsolutePeakVolts), "V"];
            yield return ["quality_raw_voltage", "range_usage", Number(q.RangeUsagePercent), "%"];
            yield return ["quality_raw_voltage", "mean", Number(q.MeanVolts), "V"];
            yield return ["quality_raw_voltage", "ac_rms", Number(q.AcRmsVolts), "V"];
            yield return ["quality_raw_voltage", "near_limit_fraction", Number(SignalQuality.NearLimitFraction), ""];
            yield return ["quality_raw_voltage", "near_limit_count", q.NearLimitCount.ToString(CultureInfo.InvariantCulture), "sample"];
            yield return ["quality_raw_voltage", "at_or_above_range_count", q.OverloadCount.ToString(CultureInfo.InvariantCulture), "sample"];
            yield return ["quality_raw_voltage", "h1_range_screen_fraction", Number(SignalQuality.H1RangeScreenFraction), ""];
            yield return ["quality_raw_voltage", "h1_range_screen_count", q.H1RangeScreenCount.ToString(CultureInfo.InvariantCulture), "sample"];
            yield return ["quality_raw_voltage", "first_h1_range_screen_sample", q.FirstH1RangeScreenSample?.ToString(CultureInfo.InvariantCulture) ?? "", "sample"];
            yield return ["quality_raw_voltage", "last_h1_range_screen_sample", q.LastH1RangeScreenSample?.ToString(CultureInfo.InvariantCulture) ?? "", "sample"];
            yield return ["quality_raw_voltage", "absolute_peak_sample", q.PeakSample.ToString(CultureInfo.InvariantCulture), "sample"];
            yield return ["quality_raw_voltage", "first_at_or_above_range_sample", q.FirstOverloadSample?.ToString(CultureInfo.InvariantCulture) ?? "", "sample"];
            yield return ["quality_raw_voltage", "last_at_or_above_range_sample", q.LastOverloadSample?.ToString(CultureInfo.InvariantCulture) ?? "", "sample"];
            yield return ["quality_raw_voltage", "constant", q.IsConstant.ToString(), ""];
            yield return ["quality_raw_voltage", "dominant_offset_heuristic", q.HasDominantOffset.ToString(), ""];
        }
        foreach (var v in new[] { ("mean", r.Statistics.Mean), ("minimum", r.Statistics.Minimum), ("maximum", r.Statistics.Maximum),
            ("peak_to_peak", r.Statistics.PeakToPeak), ("rms", r.Statistics.Rms), ("population_std", r.Statistics.StandardDeviation) })
            yield return ["statistics_unwindowed_interval", v.Item1, Number(v.Item2), calibration.UnitLabel()];
    }
    private static string Number(double x) => x.ToString("G17", CultureInfo.InvariantCulture);
    private static string Cell(string s)
    {
        // Imported text must not become a spreadsheet formula. Signed numeric metadata stays numeric.
        var first = s.SkipWhile(c => char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format).FirstOrDefault();
        var numeric = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value);
        if ((!numeric && "=+-@＝＋－＠".Contains(first)) || s.Length > 0 && char.IsControl(s[0])) s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
    private static async Task AtomicWriteAsync(string path, Func<StreamWriter, Task> write, CancellationToken token = default)
    {
        var temporary = Path.GetFullPath(path) + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            token.ThrowIfCancellationRequested();
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await using var writer = new StreamWriter(file, new UTF8Encoding(false), leaveOpen: true);
                await write(writer); await writer.FlushAsync(token); file.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
