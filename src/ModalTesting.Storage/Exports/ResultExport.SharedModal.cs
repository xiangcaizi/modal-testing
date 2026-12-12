using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;

public sealed partial class ResultExport
{
    public const string SharedSchema = "shared-modal-export-v1";
    private static ResultExport PrepareShared(ModalProject project, ResultExportRequest request)
    {
        var r = project.SharedModal ?? throw new ArgumentException("当前工程没有共同模态结果。");
        if (request.Format != ExportFormat.Csv || request.Content is not (ExportContent.Parameters or ExportContent.Shapes or ExportContent.Comparison))
            throw new ArgumentException("共同模态仅支持 CSV 参数、振型及重构比较表。");
        if (request.Unit is not null || request.MinimumHz is not null || request.MaximumHz is not null)
            throw new ArgumentException("共同模态按固定 SI 单位和已提交频段导出。");
        var reference = r.Input.Channels[0].Definition.Excitation;
        string[] common = ["schema", "algorithm", "input_fingerprint", "source_kind", "normalization", "reference_confirmed", "response_axis",
            "band_minimum_hz", "band_maximum_hz", "measurement_count", "total_relative_error_percent", "total_variation_error_percent", "warnings",
            "excitation_point", "excitation_direction", "excitation_x_m", "excitation_y_m", "excitation_z_m"];
        var transfers = project.Measurements.Where(m => r.Input.Channels.Any(c => c.Definition.Id == m.Definition.Id)).Select(m => m.Data.SignalTransfer).ToArray();
        var sourceKind = r.Input.Source == MultiModeSource.ImportedFrf && transfers.Any(t => t is not null)
            ? transfers.All(t => t is not null) ? transfers.All(t => t!.Spectrum.Source.Impacts is not null) ? "RecordedImpactH1" : transfers.All(t => t!.Spectrum.Source.Impacts is null) ? "ContinuousH1" : "MixedH1" : "MixedFrf" : r.Input.Source.ToString();
        object?[] metadata = [SharedSchema, SharedModalResult.Algorithm, r.Input.Fingerprint, sourceKind, SharedModalResult.Normalization,
            r.Input.ReferenceConfirmed, r.Input.ResponseAxis, r.Input.MinimumHz, r.Input.MaximumHz, r.Channels.Count, r.RelativeErrorPercent, r.VariationError * 100,
            string.Join("\n", r.Warnings.Concat(r.Input.Source == MultiModeSource.ImportedFrf ? transfers.Where(t => t is not null).SelectMany(t => t!.Spectrum.Warnings).Distinct() : [])), reference.Code, reference.Direction.ToString(), reference.XMetres, reference.YMetres, reference.ZMetres];
        string[] pointHeaders = ["measurement_id", "measurement_name", "source", "response_point", "response_direction", "response_x_m", "response_y_m", "response_z_m",
            "point_relative_error_percent", "point_variation_error_percent", "background_real_m_per_n", "background_imaginary_m_per_n"];
        object?[] Point(int i)
        {
            var c = r.Input.Channels[i]; var d = c.Definition; var p = d.Response; var fit = r.Channels[i];
            return [d.Id.ToString("D"), d.Name, c.Response.Source, p.Code, p.Direction.ToString(), p.XMetres, p.YMetres, p.ZMetres,
                fit.RelativeErrorPercent, fit.VariationError * 100, fit.Background.Real, fit.Background.Imaginary];
        }
        string[] headers; Func<IEnumerable<object?[]>> rows; int count;
        if (request.Content == ExportContent.Parameters)
        {
            headers = [.. common, "mode_number", "frequency_hz", "damping_ratio", "damping_percent", "initial_frequency_hz", "anchor_measurement_id"];
            rows = () => r.Modes.Select((m, j) => (object?[])[.. metadata, j + 1, m.FrequencyHz, m.DampingRatio, m.DampingPercent, r.Input.InitialFrequencies[j], r.Shapes[j].AnchorMeasurementId.ToString("D") ]);
            count = r.Modes.Count;
        }
        else if (request.Content == ExportContent.Shapes)
        {
            headers = [.. common, .. pointHeaders, "mode_number", "frequency_hz", "damping_ratio", "coefficient_m_per_n", "axis_corrected_coefficient_m_per_n", "relative_component", "anchor_measurement_id"];
            rows = () => r.Channels.SelectMany((c, i) => r.Modes.Select((m, j) => (object?[])[.. metadata, .. Point(i), j + 1, m.FrequencyHz, m.DampingRatio,
                c.Coefficients[j], c.Coefficients[j] * SharedModalInput.Sign(r.Input.Channels[i].Definition.Response.Direction) * SharedModalInput.Sign(reference.Direction),
                r.Shapes[j].Components[i], r.Shapes[j].AnchorMeasurementId.ToString("D") ]));
            count = r.Channels.Count * r.Modes.Count;
        }
        else
        {
            headers = [.. common, .. pointHeaders, "frequency_hz", "measured_real_m_per_n", "measured_imaginary_m_per_n", "fitted_real_m_per_n", "fitted_imaginary_m_per_n", "residual_real_m_per_n", "residual_imaginary_m_per_n"];
            rows = () => r.Channels.SelectMany((c, i) => c.Samples.Select((s, k) => (object?[])[.. metadata, .. Point(i), s.FrequencyHz,
                r.Input.Channels[i].Samples[k].Value.Real, r.Input.Channels[i].Samples[k].Value.Imaginary, s.Value.Real, s.Value.Imaginary, c.Residuals[k].Value.Real, c.Residuals[k].Value.Imaginary ]));
            count = r.Channels.Sum(c => c.Samples.Count);
        }
        if (request.Content == ExportContent.Parameters && r.Input.SearchSettings is { } initialSettings)
        {
            var originalRows = rows;
            headers = [..headers, ..InitialBoundsHeaders];
            rows = () => originalRows().Select((row, i) => (object?[])[..row, ..InitialBoundsValues(initialSettings.Bounds[i])]);
        }
        return new(request, headers, rows, null, FrfUnit.MetresPerNewton, $"{count} 行 · {r.Channels.Count} 个测点 · {r.Modes.Count} 阶共同模态 · 固定 SI 单位");
    }
}
