using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;

public enum ExportSource { ImportedFrf, ImpactH1, ImportedFit, ImpactFit, JointFit, SharedModes, SignalH1, AdvancedModes, AdvancedSharedModes, Cmif, PolyreferenceModes, MatrixDynamics }
public enum ExportContent { Curve, Comparison, Parameters, Stability, Shapes, ModePairs, RefinementParameters, RefinementComparison, CurrentParameters, DynamicsParameters, DynamicsComparison, DynamicsPackage, CommonParameters, CommonCurves, CommonContributions, CommonShapes }
public enum ExportFormat { Frf, Csv, Zip }
public enum DynamicsTableLanguage { English, Chinese }
public sealed record ResultExportRequest(ExportSource Source, ExportContent Content, ExportFormat Format,
    FrfUnit? Unit = null, double? MinimumHz = null, double? MaximumHz = null, DynamicsResultSelection ResultSelection = DynamicsResultSelection.Original,
    DynamicsTableLanguage TableLanguage = DynamicsTableLanguage.English);

/// <summary>A prepared immutable project snapshot; no computation or UI state is changed by export.</summary>
public sealed partial class ResultExport
{
    public const string Schema = "modal-result-export-v2";
    private readonly Func<IEnumerable<object?[]>> rows;
    private ResultExport(ResultExportRequest request, string[] headers, Func<IEnumerable<object?[]>> rows,
        IReadOnlyList<FrfSample>? frf, FrfUnit unit, string description)
    { Request = request; Headers = Array.AsReadOnly(headers); this.rows = rows; FrfSamples = frf; Unit = unit; Description = description; }
    public ResultExportRequest Request { get; }
    public IReadOnlyList<string> Headers { get; }
    public FrfUnit Unit { get; }
    public string Description { get; }
    public string Extension => Request.Format switch { ExportFormat.Frf => ".frf", ExportFormat.Zip => ".zip", _ => ".csv" };
    internal IReadOnlyList<FrfSample>? FrfSamples { get; }
    internal IEnumerable<object?[]> Rows() => rows();

    public static ResultExport Prepare(ModalProject project, ResultExportRequest request)
    {
        ArgumentNullException.ThrowIfNull(project); ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(request.Source) || !Enum.IsDefined(request.Content) || !Enum.IsDefined(request.Format) || !Enum.IsDefined(request.TableLanguage))
            throw new ArgumentException("未知的导出来源、内容或格式。");
        if (request.Content is ExportContent.CommonParameters or ExportContent.CommonCurves or ExportContent.CommonContributions or ExportContent.CommonShapes)
            return PrepareCommonCurrent(project, request);
        if (request.Source == ExportSource.MatrixDynamics) return PrepareMatrixDynamics(project, request);
        if (request.Content is ExportContent.DynamicsParameters or ExportContent.DynamicsComparison or ExportContent.DynamicsPackage)
            return PrepareDynamics(project, request);
        if (request.Format == ExportFormat.Zip || request.ResultSelection != DynamicsResultSelection.Original || request.TableLanguage != DynamicsTableLanguage.English)
            throw new ArgumentException("模型包和显式结果选择仅用于动力学导出。");
        if (request.Content == ExportContent.CurrentParameters && request.Source != ExportSource.AdvancedModes)
            throw new ArgumentException("当前采用参数仅适用于单响应高级识别结果。");
        if (request.Content is ExportContent.RefinementParameters or ExportContent.RefinementComparison && request.Source is not (ExportSource.AdvancedSharedModes or ExportSource.AdvancedModes))
            throw new ArgumentException("参数精修对比仅适用于单响应或共享极点精修结果。");
        if (request.Source == ExportSource.Cmif) return PrepareCmif(project, request);
        if (request.Source == ExportSource.PolyreferenceModes) return PreparePolyreference(project, request);
        if (request.Source == ExportSource.SharedModes) return PrepareShared(project, request);
        if (request.Source == ExportSource.AdvancedSharedModes) return PrepareAdvancedShared(project, request);
        if (request.Source == ExportSource.AdvancedModes) return PrepareAdvanced(project, request);
        if (request.Content is ExportContent.Shapes or ExportContent.ModePairs) throw new ArgumentException("振型仅适用于共同模态结果。");
        if (request.Format == ExportFormat.Frf && request.Content != ExportContent.Curve)
            throw new ArgumentException("FRF 只能保存复数曲线；参数、残差比较和检查记录请选择 CSV。");
        var single = request.Source switch { ExportSource.ImportedFit => project.Fit, ExportSource.ImpactFit => project.SpectralFit?.Fit, _ => null };
        var joint = request.Source == ExportSource.JointFit ? project.MultiMode : null;
        var spectrum = request.Source switch { ExportSource.ImpactH1 => project.Spectra, ExportSource.ImpactFit => project.SpectralFit?.Input.Spectrum,
            ExportSource.JointFit => joint?.SpectralInput?.Spectrum, _ => null };
        var transfer = spectrum is null ? project.SelectedMeasurement.Data.SignalTransfer : null;
        var rawH1 = request.Source is ExportSource.ImpactH1 or ExportSource.SignalH1;
        var sourceBins = request.Source == ExportSource.SignalH1 ? transfer?.Spectrum.Bins : spectrum?.Bins;
        var input = request.Source == ExportSource.ImportedFrf ? project.Frf : single?.Input ?? joint?.Fit.Input;
        if (rawH1 ? sourceBins is null : input is null)
            throw new ArgumentException("所选来源没有当前有效数据，请先导入或完成计算。");
        var isFit = single is not null || joint is not null;
        if (!isFit && request.Content != ExportContent.Curve) throw new ArgumentException("此来源只有曲线可导出。");
        if (request.Content == ExportContent.Stability && joint?.Assessment is null) throw new ArgumentException("当前联合结果尚无稳定性检查。");
        if (isFit && (request.MinimumHz is not null || request.MaximumHz is not null)) throw new ArgumentException("拟合结果使用已提交的完整拟合频段，不接受另填频段。");
        if (request.Content is ExportContent.Parameters or ExportContent.Stability && request.Unit is not null)
            throw new ArgumentException("参数和检查表使用列名中声明的固定单位。");
        var quantity = input?.SourceUnit.Quantity ?? FrfQuantity.AccelerationPerForce;
        if (isFit && quantity != FrfQuantity.DisplacementPerForce) throw new ArgumentException("当前拟合导出只支持位移/力模型。");
        var unit = request.Unit ?? FrfUnit.All.First(u => u.Quantity == quantity && u.ScaleToSi == 1);
        if (unit.Quantity != quantity) throw new ArgumentException("导出单位必须与来源物理量一致，不能用单位选择代替积分转换。");
        var low = single?.MinimumFrequencyHz ?? joint?.Fit.MinimumFrequencyHz ?? request.MinimumHz ?? input?.MinimumFrequencyHz ?? sourceBins![0].FrequencyHz;
        var high = single?.MaximumFrequencyHz ?? joint?.Fit.MaximumFrequencyHz ?? request.MaximumHz ?? input?.MaximumFrequencyHz ?? sourceBins![^1].FrequencyHz;
        if (CurveExportValidation.RangeError(low, high, input?.MinimumFrequencyHz ?? sourceBins![0].FrequencyHz,
            input?.MaximumFrequencyHz ?? sourceBins![^1].FrequencyHz) is { } rangeError) throw new ArgumentException(rangeError);
        var curves = single?.Samples ?? joint?.Fit.Samples ?? input?.Samples;
        // Coherence belongs to measured H1, never to a fitted curve. Match the original
        // frequency exactly; do not interpolate or invent coherence for imported FRF.
        var coherence = request.Source == ExportSource.ImportedFrf && transfer is not null
            ? transfer.Spectrum.Bins.ToDictionary(b => b.FrequencyHz, b => b.Coherence) : null;
        var selected = rawH1
            ? sourceBins!.Where(b => b.FrequencyHz >= low && b.FrequencyHz <= high).ToArray()
            : curves!.Where(s => s.FrequencyHz >= low && s.FrequencyHz <= high).Select(s => new SpectralBin(s.FrequencyHz, default, s.Value, coherence?.GetValueOrDefault(s.FrequencyHz))).ToArray();
        if (CurveExportValidation.SelectionError(selected.Length, selected.Any(b => b.H1 is null), request.Format == ExportFormat.Frf) is { } selectionError)
            throw new ArgumentException(selectionError);
        var source = input?.Source ?? transfer?.Response.Source ?? $"敲击 H1：{spectrum!.Settings.Force.Point} {spectrum.Settings.Force.Direction} → {spectrum.Settings.Response.Point} {spectrum.Settings.Response.Direction}";
        var algorithm = single is not null ? SingleModeFitResult.Algorithm : joint is not null ? MultiModeFitResult.Algorithm : spectrum is not null ? SpectralAnalysis.Algorithm : transfer is not null ? transfer.Spectrum.AlgorithmId : "imported-frf";
        var warnings = (single?.Warnings ?? joint?.Fit.Warnings ?? []).Concat(spectrum?.Warnings ?? []).Concat(transfer?.Spectrum.Warnings ?? []).ToList();
        if (joint?.Assessment is { IsStable: false } review) warnings.Add(review.Outcome + "。");
        var fingerprint = joint?.SourceFingerprint ?? (request.Source == ExportSource.SignalH1 ? transfer!.Spectrum.Fingerprint : request.Source == ExportSource.ImpactFit ? project.SpectralFit!.Input.SourceFingerprint : Fingerprint(input, spectrum));
        var measurement = project.SelectedMeasurement.Definition;
        var response = measurement.Response; var excitation = measurement.Excitation;
        object?[] metadata = [Schema, transfer is not null ? (transfer.Spectrum.Source.Impacts is null ? "ContinuousH1" : "RecordedImpactH1") + (isFit ? "Fit" : "") : request.Source.ToString(), source, fingerprint, algorithm,
            isFit && spectrum is not null ? SpectralFitInput.Conversion : transfer is not null && !rawH1 ? Core.Signals.SignalTransferInput.Conversion : "", unit.Symbol, low, high, (long?)spectrum?.AverageCount ?? transfer?.Spectrum.Source.AverageCount, string.Join("\n", warnings),
            measurement.Id.ToString("D"), measurement.Name, response.Code, response.Direction.ToString(), response.XMetres, response.YMetres, response.ZMetres,
            excitation.Code, excitation.Direction.ToString(), excitation.XMetres, excitation.YMetres, excitation.ZMetres];
        if (metadata.OfType<string>().Any(s => s.Length > 16000)) throw new ArgumentException("导出来源或提示文本超过 16000 字符上限。");
        string[] common = ["schema", "source_kind", "source", "input_fingerprint", "algorithm", "conversion", "response_unit", "band_minimum_hz", "band_maximum_hz", "average_count", "warnings",
            "measurement_id", "measurement_name", "response_point", "response_direction", "response_x_m", "response_y_m", "response_z_m",
            "excitation_point", "excitation_direction", "excitation_x_m", "excitation_y_m", "excitation_z_m"];
        object?[] Row(params object?[] values) => [.. metadata, .. values];
        string[] headers; Func<IEnumerable<object?[]>> rows;
        IReadOnlyList<FrfSample>? frf = null;
        if (request.Content == ExportContent.Curve)
        {
            if (request.Format == ExportFormat.Frf)
            {
                frf = Array.AsReadOnly(selected.Select(b => new FrfSample(b.FrequencyHz, Convert(b.H1!.Value, unit))).ToArray());
            }
            headers = [.. common, "frequency_hz", "real", "imaginary", "magnitude", "phase_deg", "coherence", "availability"];
            var quality = transfer is not null && request.Source is ExportSource.SignalH1 or ExportSource.ImportedFrf ? transfer.Spectrum.Quality : null;
            var variances = quality is null ? null : transfer!.Spectrum.Bins.Select((b, i) => (b.FrequencyHz, V: quality.Variances[i])).ToDictionary(b => b.FrequencyHz, b => b.V);
            if (quality is not null) headers = [..headers, "quality_algorithm", "estimated_effective_averages", "h1_accelerance_variance_si", "quality_assumptions", "quality_unavailable_reason"];
            rows = () => selected.Select(b =>
            {
                Complex? value = b.H1 is { } h ? Convert(h, unit) : null;
                var row = Row(b.FrequencyHz, value?.Real, value?.Imaginary, value?.Magnitude,
                    value is null || value == Complex.Zero ? null : value.Value.Phase * 180 / Math.PI,
                    b.Coherence, rawH1 ? b.Availability : "有效");
                return quality is null ? row : [..row, Core.Signals.SignalTransferQuality.Algorithm, quality.EffectiveAverages, variances!.GetValueOrDefault(b.FrequencyHz), quality.Assumptions, quality.UnavailableReason];
            });
        }
        else if (request.Content == ExportContent.Comparison)
        {
            var measured = input!.Samples.Where(s => s.FrequencyHz >= low && s.FrequencyHz <= high).ToArray();
            headers = [.. common, "frequency_hz", "measured_real", "measured_imaginary", "fitted_real", "fitted_imaginary", "residual_real", "residual_imaginary", "residual_magnitude"];
            rows = () => selected.Select((b, i) =>
            {
                var actual = Convert(measured[i].Value, unit); var predicted = Convert(b.H1!.Value, unit);
                var residual = Convert(measured[i].Value - b.H1.Value, unit);
                return Row(b.FrequencyHz, actual.Real, actual.Imaginary, predicted.Real, predicted.Imaginary, residual.Real, residual.Imaginary, residual.Magnitude);
            });
        }
        else if (request.Content == ExportContent.Parameters)
        {
            var modes = joint?.Fit.Modes ?? [new FittedMode(single!.FrequencyHz, single.DampingRatio, single.StaticCompliance)];
            var background = joint?.Fit.Background ?? single!.Background;
            headers = [.. common, "mode_number", "frequency_hz", "damping_ratio", "damping_percent", "static_compliance_m_per_n", "initial_frequency_hz",
                "background_real_m_per_n", "background_imaginary_m_per_n", "relative_error_percent", "variation_error_percent", "assessment"];
            rows = () => modes.Select((m, i) => Row(i + 1, m.FrequencyHz, m.DampingRatio, m.DampingPercent, m.StaticCompliance,
                joint?.Fit.InitialFrequencies[i], background.Real, background.Imaginary,
                joint?.Fit.RelativeErrorPercent ?? single!.RelativeErrorPercent, 100 * (joint?.Fit.VariationError ?? single!.VariationError),
                joint?.Assessment?.Outcome ?? "未检查"));
        }
        else
        {
            var assessment = joint!.Assessment!;
            headers = [.. common, "trial", "trial_minimum_hz", "trial_maximum_hz", "initial_frequencies_hz", "frequency_change_percent", "damping_change_percent",
                "compliance_change_percent", "common_band_error_percent", "passed", "detail", "automatic_seeds", "check_status"];
            rows = () => assessment.Metrics.Select(m =>
            {
                var settings = JointFitAssessment.Settings(joint.Fit, m.Kind);
                return Row(m.Kind.ToString(), settings.Low, settings.High, string.Join(";", settings.Seeds.Select(Number)),
                    m.FrequencyChangePercent, m.DampingChangePercent, m.ComplianceChangePercent, m.CommonBandErrorPercent, m.Passed, m.Detail, assessment.AutomaticSeeds, m.Outcome);
            });
        }
        if (request.Content == ExportContent.Parameters && (joint?.Fit.SearchSettings ?? single?.SearchSettings) is { } initialSettings)
        {
            var originalRows = rows;
            headers = [..headers, ..InitialBoundsHeaders];
            rows = () => originalRows().Select((row, i) => (object?[])[..row, ..InitialBoundsValues(initialSettings.Bounds[i])]);
        }
        var count = request.Content == ExportContent.Parameters ? joint?.Fit.Modes.Count ?? 1 : request.Content == ExportContent.Stability ? 4 : selected.Length;
        return new(request, headers, rows, frf, unit, $"{count} 行 · {low:G8}—{high:G8} Hz · {unit.Symbol} · 来源：{source}");
    }

    private static Complex Convert(Complex value, FrfUnit unit)
    {
        var result = value / unit.ScaleToSi;
        if (!double.IsFinite(result.Magnitude) || value.Real != 0 && result.Real == 0 || value.Imaginary != 0 && result.Imaginary == 0)
            throw new ArgumentException("所选导出单位使数值超出表示范围。");
        return result;
    }
    internal static string Number(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentException("导出不允许非有限数值。");
        return value.ToString("G17", CultureInfo.InvariantCulture);
    }
    private static string Fingerprint(FrequencyResponse? input, SpectralAnalysis? spectrum)
    {
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
        writer.Write(Schema);
        if (input is not null)
        {
            writer.Write(input.Source); writer.Write(input.SourceUnit.Symbol); writer.Write((int)input.UnitOrigin);
            foreach (var s in input.Samples) { writer.Write(s.FrequencyHz); writer.Write(s.Value.Real); writer.Write(s.Value.Imaginary); }
        }
        else
        {
            writer.Write(SpectralAnalysis.Algorithm); writer.Write(spectrum!.InputFingerprint);
            foreach (var b in spectrum.Bins) { writer.Write(b.Density.Force); writer.Write(b.Density.Response); writer.Write(b.Density.Cross.Real); writer.Write(b.Density.Cross.Imaginary); }
        }
        writer.Flush(); return System.Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}
