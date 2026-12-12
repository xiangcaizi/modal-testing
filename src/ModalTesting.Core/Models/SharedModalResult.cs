using System.Numerics;

namespace ModalTesting.Core.Models;

public sealed record SharedMode(double FrequencyHz, double DampingRatio)
{
    public double DampingPercent => 100 * DampingRatio;
}
public sealed record SharedShape(int ModeNumber, Guid AnchorMeasurementId, IReadOnlyList<double> Components);
public sealed record SharedChannelResult(Guid MeasurementId, IReadOnlyList<double> Coefficients, Complex Background,
    IReadOnlyList<FrfSample> Samples, IReadOnlyList<FrfSample> Residuals, double? RelativeError, double? VariationError)
{
    public double? RelativeErrorPercent => 100 * RelativeError;
}

/// <summary>Common poles, per-channel real coefficients and complex backgrounds; relative real shapes only.</summary>
public sealed class SharedModalResult
{
    public const string Algorithm = "shared-receptance-v1";
    public const string Normalization = "axis-corrected-max-abs-anchor-positive-v1";
    public SharedModalResult(SharedModalInput input, IEnumerable<SharedMode> modes, IEnumerable<IEnumerable<double>> coefficients, IEnumerable<Complex> backgrounds)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(modes);
        ArgumentNullException.ThrowIfNull(coefficients); ArgumentNullException.ThrowIfNull(backgrounds);
        var values = modes.ToArray(); var rows = coefficients.Select(c => c.ToArray()).ToArray(); var offsets = backgrounds.ToArray();
        var count = input.InitialFrequencies.Count;
        if (values.Length != count || rows.Length != input.Channels.Count || offsets.Length != rows.Length ||
            rows.Any(c => c.Length != count || c.Any(v => !double.IsFinite(v))) || offsets.Any(c => !double.IsFinite(c.Magnitude)))
            throw new ArgumentException("共同模态参数、测点系数或背景数量/数值无效。");
        var points = input.Channels[0].Samples;
        var search = input.SearchSettings ?? LocalModalSearchSettings.Default(points[0].FrequencyHz, points[^1].FrequencyHz, input.InitialFrequencies);
        var warnings = new List<string>();
        for (var j = 0; j < count; j++)
        {
            var mode = values[j]; var b = search.Bounds[j]; var low = b.MinimumFrequencyHz; var high = b.MaximumFrequencyHz;
            if (mode is null || !double.IsFinite(mode.FrequencyHz) || mode.FrequencyHz <= low || mode.FrequencyHz >= high ||
                !double.IsFinite(mode.DampingRatio) || mode.DampingRatio <= b.MinimumDampingRatio || mode.DampingRatio >= b.MaximumDampingRatio)
                throw new ArgumentException("共同频率或阻尼超出支持的搜索范围。");
            var width = mode.FrequencyHz * mode.DampingRatio;
            if (mode.FrequencyHz - points[0].FrequencyHz < 2 * width || points[^1].FrequencyHz - mode.FrequencyHz < 2 * width)
                warnings.Add($"第 {j + 1} 阶共振两侧覆盖不足。");
            var near = points.Where(p => Math.Abs(p.FrequencyHz - mode.FrequencyHz) <= width).ToArray();
            if (near.Length < 5 || near.Zip(near.Skip(1), (a, b) => b.FrequencyHz - a.FrequencyHz).DefaultIfEmpty(double.PositiveInfinity).Max() > width / 2)
                warnings.Add($"第 {j + 1} 阶频率分辨率不足，阻尼需复核。");
            if (j > 0 && mode.FrequencyHz - values[j - 1].FrequencyHz < width + values[j - 1].FrequencyHz * values[j - 1].DampingRatio)
                warnings.Add($"第 {j}、{j + 1} 阶明显重叠，需复核可分辨性。");
        }
        var scale = input.Channels.Max(c => c.Samples.Max(p => p.Magnitude));
        if (scale == 0) throw new ArgumentException("所有响应均为零，不能识别共同模态。");
        var results = new List<SharedChannelResult>(); double totalNorm = 0, totalVariation = 0, totalError = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            var channel = input.Channels[i]; var measured = channel.Samples;
            var reconstruction = measured.Select(p => new FrfSample(p.FrequencyHz, values.Select((m, j) =>
            {
                var ratio = p.FrequencyHz / m.FrequencyHz; return rows[i][j] / new Complex(1 - ratio * ratio, 2 * m.DampingRatio * ratio);
            }).Aggregate(offsets[i], (sum, v) => sum + v))).ToArray();
            var residual = measured.Select((p, k) => new FrfSample(p.FrequencyHz, p.Value - reconstruction[k].Value)).ToArray();
            if (reconstruction.Concat(residual).Any(p => !double.IsFinite(p.Magnitude))) throw new ArgumentException("共同模态重构超出数值范围。");
            var normalized = measured.Select(p => p.Value / scale).ToArray(); var mean = normalized.Aggregate(Complex.Zero, (a, b) => a + b) / normalized.Length;
            var norm = normalized.Sum(Squared); var variation = normalized.Sum(v => Squared(v - mean)); var error = residual.Sum(p => Squared(p.Value / scale));
            double? relative = norm > 0 ? Math.Sqrt(error / norm) : null, varying = variation > norm * 1e-12 ? Math.Sqrt(error / variation) : null;
            if (relative > .05 || varying > .1 || (norm == 0 && error > 1e-24)) warnings.Add($"{channel.Definition.Name} 重构误差偏大，请复核相位、数据质量或实模态假设。");
            if (channel.SpectralInput is { } derived) warnings.AddRange(derived.Spectrum.Warnings.Select(w => channel.Definition.Name + "：" + w));
            results.Add(new(channel.Definition.Id, Array.AsReadOnly(rows[i]), offsets[i], Array.AsReadOnly(reconstruction), Array.AsReadOnly(residual), relative, varying));
            totalNorm += norm; totalVariation += variation; totalError += error;
        }
        if (totalVariation < totalNorm * 1e-12) throw new ArgumentException("响应变化不足以识别共同模态。");
        RelativeError = Math.Sqrt(totalError / totalNorm); VariationError = Math.Sqrt(totalError / totalVariation);
        if (!double.IsFinite(RelativeError) || !double.IsFinite(VariationError)) throw new ArgumentException("共同拟合误差超出数值范围。");
        var shapes = new List<SharedShape>();
        for (var j = 0; j < count; j++)
        {
            if (rows.Max(r => Math.Abs(r[j] / scale)) / (2 * values[j].DampingRatio) < 1e-4)
                throw new ArgumentException("某阶在全部测点中都过弱；固定参考可能位于节点，或数据不支持所选阶数。");
            var corrected = rows.Select((r, i) => r[j] * SharedModalInput.Sign(input.Channels[i].Definition.Response.Direction) *
                SharedModalInput.Sign(input.Channels[i].Definition.Excitation.Direction)).ToArray();
            var maximum = corrected.Max(Math.Abs);
            // Near-equal maxima use point code as a stable tie-break, independent of measurement order.
            var anchor = Enumerable.Range(0, corrected.Length).Where(i => Math.Abs(corrected[i]) >= maximum * (1 - 1e-8))
                .OrderBy(i => input.Channels[i].Definition.Response.Code, StringComparer.Ordinal).First();
            var divisor = maximum * Math.Sign(corrected[anchor]);
            shapes.Add(new(j + 1, input.Channels[anchor].Definition.Id, Array.AsReadOnly(corrected.Select(v => v / divisor).ToArray())));
        }
        Input = input; Modes = Array.AsReadOnly(values); Channels = results.AsReadOnly(); Shapes = shapes.AsReadOnly(); Warnings = Array.AsReadOnly(warnings.Distinct().ToArray());
    }
    private static double Squared(Complex v) => v.Real * v.Real + v.Imaginary * v.Imaginary;
    public SharedModalInput Input { get; }
    public IReadOnlyList<SharedMode> Modes { get; }
    public IReadOnlyList<SharedChannelResult> Channels { get; }
    public IReadOnlyList<SharedShape> Shapes { get; }
    public IReadOnlyList<string> Warnings { get; }
    public double RelativeError { get; }
    public double RelativeErrorPercent => 100 * RelativeError;
    public double VariationError { get; }
}
