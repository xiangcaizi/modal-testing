using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Models;

/// <summary>A contiguous, positive-frequency receptance band derived from one exact H1 result.</summary>
public sealed class SpectralFitInput
{
    public const string Conversion = "accelerance-to-receptance-v1";

    public SpectralFitInput(SpectralAnalysis spectrum, double minimumHz, double maximumHz)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        if (!double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) || minimumHz <= 0 ||
            minimumHz >= maximumHz || maximumHz > spectrum.Bins[^1].FrequencyHz)
            throw new ArgumentException("请选择零频率以上、谱范围以内的有效频段。");
        var bins = spectrum.Bins.Where(b => b.FrequencyHz >= minimumHz && b.FrequencyHz <= maximumHz).ToArray();
        if (bins.Length is < 12 or > 20_000)
            throw new ArgumentException("局部拟合需要 12—20000 个连续频点，请调整频段或采集分辨率。");
        if (bins.Any(b => b.H1 is null))
            throw new ArgumentException("所选频段包含力谱不足的 H1 缺口，请选择连续有效的频段；缺口不能补零或插值。");
        Spectrum = spectrum;
        Response = new FrequencyResponse(bins.Select(b => new FrfSample(b.FrequencyHz,
            -b.H1!.Value / Math.Pow(2 * Math.PI * b.FrequencyHz, 2))),
            FrfUnit.MetresPerNewton, UnitOrigin.Derived,
            $"敲击 H1：{spectrum.AverageCount} 次平均；{spectrum.Settings.Force.Point} {spectrum.Settings.Force.Direction} → {spectrum.Settings.Response.Point} {spectrum.Settings.Response.Direction}");
        SourceFingerprint = Fingerprint(spectrum);
    }

    public SpectralAnalysis Spectrum { get; }
    public FrequencyResponse Response { get; }
    public string SourceFingerprint { get; }

    private static string Fingerprint(SpectralAnalysis spectrum)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Conversion); writer.Write(SpectralAnalysis.Algorithm); writer.Write(spectrum.InputFingerprint);
            foreach (var bin in spectrum.Bins)
            {
                writer.Write(bin.FrequencyHz); writer.Write(bin.Density.Force); writer.Write(bin.Density.Response);
                writer.Write(bin.Density.Cross.Real); writer.Write(bin.Density.Cross.Imaginary);
            }
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}

/// <summary>Fit and conversion provenance, kept separate from imported FRF results.</summary>
public sealed class SpectralModeFit
{
    public SpectralModeFit(SpectralFitInput input, SingleModeFitResult fit)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(fit);
        if (!ReferenceEquals(fit.Input, input.Response) || fit.MinimumFrequencyHz != input.Response.MinimumFrequencyHz ||
            fit.MaximumFrequencyHz != input.Response.MaximumFrequencyHz ||
            fit.FrequencyHz <= fit.MinimumFrequencyHz || fit.FrequencyHz >= fit.MaximumFrequencyHz ||
            fit.DampingRatio is < 0.0001 or > 0.2 || fit.Warnings.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("拟合结果与转换频段或算法支持范围不一致。");
        Input = input; Fit = fit;
    }
    public SpectralFitInput Input { get; }
    public SingleModeFitResult Fit { get; }
}
