using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Models;

public sealed record FittedMode(double FrequencyHz, double DampingRatio, double StaticCompliance)
{
    public double DampingPercent => 100 * DampingRatio;
    public Complex ResponseAt(double frequencyHz)
    {
        var r = frequencyHz / FrequencyHz;
        return StaticCompliance / new Complex(1 - r * r, 2 * DampingRatio * r);
    }
}

/// <summary>Joint real-mode receptance model. Reconstruction and errors are always derived from parameters.</summary>
public sealed class MultiModeFitResult
{
    public const string Algorithm = "joint-receptance-v1";
    public const int MaximumModes = 4;

    public MultiModeFitResult(FrequencyResponse input, double minimumHz, double maximumHz, IEnumerable<double> initialFrequencies,
        IEnumerable<FittedMode> modes, Complex background, LocalModalSearchSettings? searchSettings = null)
    {
        ArgumentNullException.ThrowIfNull(initialFrequencies); ArgumentNullException.ThrowIfNull(modes);
        var seeds = initialFrequencies.ToArray(); var values = modes.ToArray();
        var measured = SelectBand(input, minimumHz, maximumHz, seeds);
        var search = searchSettings ?? LocalModalSearchSettings.Default(measured[0].FrequencyHz, measured[^1].FrequencyHz, seeds);
        search.Validate(measured[0].FrequencyHz, measured[^1].FrequencyHz, seeds);
        if (values.Length != seeds.Length || !double.IsFinite(background.Magnitude)) throw new ArgumentException("多模态参数数量或背景无效。");
        for (var i = 0; i < values.Length; i++)
        {
            var mode = values[i]; var b = search.Bounds[i]; var low = b.MinimumFrequencyHz; var high = b.MaximumFrequencyHz;
            if (mode is null || !double.IsFinite(mode.FrequencyHz) || mode.FrequencyHz <= low || mode.FrequencyHz >= high ||
                !double.IsFinite(mode.DampingRatio) || mode.DampingRatio <= b.MinimumDampingRatio || mode.DampingRatio >= b.MaximumDampingRatio ||
                !double.IsFinite(mode.StaticCompliance) || mode.StaticCompliance == 0)
                throw new ArgumentException("多模态参数超出初值对应的搜索区间或支持范围。");
        }
        var samples = measured.Select(s => new FrfSample(s.FrequencyHz,
            values.Aggregate(background, (sum, mode) => sum + mode.ResponseAt(s.FrequencyHz)))).ToArray();
        var residuals = measured.Select((s, i) => new FrfSample(s.FrequencyHz, s.Value - samples[i].Value)).ToArray();
        if (samples.Concat(residuals).Any(s => !double.IsFinite(s.Magnitude))) throw new ArgumentException("重构或残差超出数值范围。");
        var scale = measured.Max(s => s.Magnitude);
        if (scale == 0) throw new ArgumentException("响应为零，无法识别模态。");
        var normalized = measured.Select(s => s.Value / scale).ToArray();
        var mean = normalized.Aggregate(Complex.Zero, (sum, v) => sum + v) / measured.Length;
        var norm = normalized.Sum(Squared); var variation = normalized.Sum(v => Squared(v - mean));
        if (variation < norm * 1e-12) throw new ArgumentException("响应变化不足，无法识别模态。");
        var error = residuals.Sum(s => Squared(s.Value / scale));
        RelativeError = Math.Sqrt(error / norm); VariationError = Math.Sqrt(error / variation);
        if (!double.IsFinite(RelativeError) || !double.IsFinite(VariationError)) throw new ArgumentException("拟合误差超出数值范围。");
        var warnings = new List<string>();
        if (RelativeError > .05 || VariationError > .1) warnings.Add("联合模型误差较大，请复核模态数、频段、初值和数据质量。");
        for (var i = 0; i < values.Length; i++)
        {
            var mode = values[i]; var width = mode.DampingRatio * mode.FrequencyHz;
            if (Math.Abs(mode.StaticCompliance / scale) / (2 * mode.DampingRatio) < 1e-4)
                throw new ArgumentException("存在极弱或多余模态，当前数据不能可靠支持所选阶数，请减少模态数或调整频段。");
            if (mode.FrequencyHz - measured[0].FrequencyHz < 2 * width || measured[^1].FrequencyHz - mode.FrequencyHz < 2 * width)
                warnings.Add($"第 {i + 1} 阶未充分覆盖共振两侧，请扩大频段复核。");
            var near = measured.Where(s => Math.Abs(s.FrequencyHz - mode.FrequencyHz) <= width).ToArray();
            if (near.Length < 5 || near.Zip(near.Skip(1), (a, b) => b.FrequencyHz - a.FrequencyHz).DefaultIfEmpty(double.PositiveInfinity).Max() > width / 2)
                warnings.Add($"第 {i + 1} 阶附近频点过稀，阻尼需要更细分辨率复核。");
            if (i > 0 && mode.FrequencyHz - values[i - 1].FrequencyHz < width + values[i - 1].FrequencyHz * values[i - 1].DampingRatio)
                warnings.Add($"第 {i}、{i + 1} 阶明显重叠，请改变初值和频段检查参数稳定性。");
        }
        Input = input; MinimumFrequencyHz = minimumHz; MaximumFrequencyHz = maximumHz; Background = background;
        SearchSettings = searchSettings?.Snapshot();
        InitialFrequencies = Array.AsReadOnly(seeds); Modes = Array.AsReadOnly(values);
        Samples = Array.AsReadOnly(samples); ResidualSamples = Array.AsReadOnly(residuals); Warnings = warnings.AsReadOnly();
    }

    public static FrfSample[] SelectBand(FrequencyResponse input, double minimumHz, double maximumHz, IReadOnlyList<double> seeds)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(seeds);
        if (input.SourceUnit.Quantity != FrfQuantity.DisplacementPerForce) throw new ArgumentException("联合拟合需要位移/力输入；敲击 H1 请通过专用转换入口。");
        if (seeds.Count is < 2 or > MaximumModes) throw new ArgumentException("当前联合拟合需要 2—4 个初始频率。");
        if (!double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) || minimumHz <= 0 || minimumHz >= maximumHz ||
            minimumHz < input.MinimumFrequencyHz || maximumHz > input.MaximumFrequencyHz) throw new ArgumentException("拟合频段必须位于输入范围内且起点大于 0。");
        var points = input.Samples.Where(s => s.FrequencyHz >= minimumHz && s.FrequencyHz <= maximumHz).ToArray();
        if (points.Length < 12 * seeds.Count || points.Length > 20_000) throw new ArgumentException($"{seeds.Count} 阶拟合需要 {12 * seeds.Count}—20000 个频点。");
        for (var i = 0; i < seeds.Count; i++)
            if (!double.IsFinite(seeds[i]) || seeds[i] <= points[0].FrequencyHz || seeds[i] >= points[^1].FrequencyHz || (i > 0 && seeds[i] <= seeds[i - 1]))
                throw new ArgumentException("初始频率须严格递增、互不相同，并位于实际频点范围内部。");
        return points;
    }
    public static (double Low, double High) FrequencyBounds(IReadOnlyList<double> seeds, int index, double low, double high) =>
        (index == 0 ? low : (seeds[index - 1] + seeds[index]) / 2, index == seeds.Count - 1 ? high : (seeds[index] + seeds[index + 1]) / 2);
    private static double Squared(Complex value) => value.Real * value.Real + value.Imaginary * value.Imaginary;
    public FrequencyResponse Input { get; }
    public LocalModalSearchSettings? SearchSettings { get; }
    public double MinimumFrequencyHz { get; }
    public double MaximumFrequencyHz { get; }
    public IReadOnlyList<double> InitialFrequencies { get; }
    public IReadOnlyList<FittedMode> Modes { get; }
    public Complex Background { get; }
    public double RelativeError { get; }
    public double RelativeErrorPercent => 100 * RelativeError;
    public double VariationError { get; }
    public IReadOnlyList<FrfSample> Samples { get; }
    public IReadOnlyList<FrfSample> ResidualSamples { get; }
    public IReadOnlyList<string> Warnings { get; }
    public bool NeedsReview => Warnings.Count > 0;
}

public enum MultiModeSource { ImportedFrf, ImpactSpectra }

public sealed class MultiModeAnalysis
{
    public MultiModeAnalysis(MultiModeFitResult fit, SpectralFitInput? spectralInput = null, JointFitAssessment? assessment = null)
    {
        ArgumentNullException.ThrowIfNull(fit);
        if (spectralInput is not null && (!ReferenceEquals(fit.Input, spectralInput.Response) ||
            fit.MinimumFrequencyHz != spectralInput.Response.MinimumFrequencyHz || fit.MaximumFrequencyHz != spectralInput.Response.MaximumFrequencyHz))
            throw new ArgumentException("联合拟合与敲击转换输入不一致。");
        if (assessment is not null && !ReferenceEquals(assessment.Baseline, fit)) throw new ArgumentException("稳定性检查与主结果不一致。");
        Fit = fit; SpectralInput = spectralInput; Assessment = assessment;
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(MultiModeFitResult.Algorithm); writer.Write(fit.Input.Source);
            writer.Write(fit.Input.SourceUnit.Symbol); writer.Write((int)fit.Input.UnitOrigin);
            foreach (var sample in fit.Input.Samples) { writer.Write(sample.FrequencyHz); writer.Write(sample.Value.Real); writer.Write(sample.Value.Imaginary); }
        }
        SourceFingerprint = spectralInput?.SourceFingerprint ?? Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
    public MultiModeFitResult Fit { get; }
    public JointFitAssessment? Assessment { get; }
    public SpectralFitInput? SpectralInput { get; }
    public string SourceFingerprint { get; }
    public MultiModeSource Source => SpectralInput is null ? MultiModeSource.ImportedFrf : MultiModeSource.ImpactSpectra;
}
