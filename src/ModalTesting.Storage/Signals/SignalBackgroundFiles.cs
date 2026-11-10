using System.Text.Json;
using ModalTesting.Core.Signals;

namespace ModalTesting.Storage.Signals;

public static partial class SignalAnalysisFiles
{
    public static Task ExportBackgroundAsync(string path, SignalAnalysisResult current, SignalBackgroundMetrics metrics,
        SignalAnalysisResult? baseline, SignalBackgroundMetrics? baselineMetrics, SignalBackgroundComparison? comparison,
        SignalFrequencyBand band, CancellationToken token = default) => AtomicWriteAsync(path, async writer =>
    {
        async Task Row(params string[] cells)
        { token.ThrowIfCancellationRequested(); await writer.WriteLineAsync(string.Join(',', cells.Select(Cell))); }
        await Row("section", "name", "value", "unit");
        await Row("diagnostic", "algorithm", "signal-background-v1", "");
        await Row("diagnostic", "requested_minimum", Number(band.MinimumHz), "Hz");
        await Row("diagnostic", "requested_maximum", Number(band.MaximumHz), "Hz");
        await Source("current", current, metrics);
        if (baseline is not null && baselineMetrics is not null) await Source("baseline", baseline, baselineMetrics);
        await Row("comparison", "compatible", comparison?.Compatible.ToString() ?? "NoBaseline", "");
        await Row("comparison", "ac_rms_change", comparison?.AcRmsChangePercent is { } a ? Number(a) : "", "%");
        await Row("comparison", "band_rms_change", comparison?.BandRmsChangePercent is { } b ? Number(b) : "", "%");
        foreach (var check in comparison?.Checks ?? []) await Row("check", check.Name, check.Status, check.Detail);
        await Row("source", "frequency_Hz", "raw_voltage_psd_V2_per_Hz", "");
        await Spectrum("current", current);
        if (baseline is not null) await Spectrum("baseline", baseline);

        async Task Source(string name, SignalAnalysisResult result, SignalBackgroundMetrics m)
        {
            foreach (var metadata in Metadata(result)) await Row(name + ":" + metadata[0], metadata[1], metadata[2], metadata[3]);
            await Row(name, "recorded_configuration", JsonSerializer.Serialize(result.Header.Configuration), "");
            await Row(name, "ac_rms_raw", Number(m.AcRmsVolts), "V");
            await Row(name, "ac_rms_converted", Number(m.AcRms), m.Unit);
            await Row(name, "band_rms_raw", Number(m.BandRmsVolts), "V");
            await Row(name, "band_rms_converted", Number(m.Band.Rms), m.Unit);
            await Row(name, "band_power_share", m.Band.SharePercent is { } share ? Number(share) : "", "%");
            await Row(name, "band_first_bin", Number(m.Band.FirstHz), "Hz");
            await Row(name, "band_last_bin", Number(m.Band.LastHz), "Hz");
            foreach (var note in m.Notes) await Row(name, "note", note, "");
        }
        async Task Spectrum(string name, SignalAnalysisResult result)
        {
            var scale = result.Options.CalibrationForChannel().ScalePerVolt();
            foreach (var point in result.Spectrum) await Row(name, Number(point.FrequencyHz), Number(point.PowerDensity / scale / scale), "");
        }
    }, token);
}
