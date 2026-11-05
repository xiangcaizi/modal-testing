using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static MultiModeDocument? ToDocument(MultiModeAnalysis? analysis) => analysis is null ? null : new(
        analysis.Source, analysis.SpectralInput is null ? null : SpectralFitInput.Conversion, analysis.SourceFingerprint,
        new(MultiModeFitResult.Algorithm, analysis.Fit.MinimumFrequencyHz, analysis.Fit.MaximumFrequencyHz,
            analysis.Fit.InitialFrequencies.ToArray(), analysis.Fit.Modes.Select(m => new JointModeDocument(m.FrequencyHz, m.DampingRatio, m.StaticCompliance)).ToArray(),
            analysis.Fit.Background.Real, analysis.Fit.Background.Imaginary));

    private static MultiModeAnalysis? FromDocument(MultiModeDocument? document, FrequencyResponse? frf, SpectralAnalysis? spectrum)
    {
        if (document is null) return null;
        var r = document.Fit;
        var derived = document.Source == MultiModeSource.ImpactSpectra
            ? new SpectralFitInput(spectrum ?? throw new FormatException("联合拟合缺少源谱。"), r.MinimumHz, r.MaximumHz) : null;
        var input = derived?.Response ?? frf ?? throw new FormatException("联合拟合缺少源 FRF。");
        var result = new MultiModeAnalysis(new(input, r.MinimumHz, r.MaximumHz, r.InitialFrequencies,
            r.Modes.Select(m => new FittedMode(m.FrequencyHz, m.DampingRatio, m.StaticCompliance)), new Complex(r.BackgroundReal, r.BackgroundImaginary)), derived);
        if (result.SourceFingerprint != document.SourceFingerprint) throw new FormatException("联合拟合与源数据的校验不一致。");
        return result;
    }
    private static void ValidateMultiMode(MultiModeDocument? document)
    {
        if (document is null) return;
        var r = document.Fit;
        if (!Enum.IsDefined(document.Source) || (document.Source == MultiModeSource.ImpactSpectra
                ? document.Conversion != SpectralFitInput.Conversion : document.Conversion is not null))
            throw new FormatException("联合拟合来源或转换版本无效。");
        if (r is null || r.Algorithm != MultiModeFitResult.Algorithm || r.InitialFrequencies is null || r.Modes is null ||
            r.InitialFrequencies.Length is < 2 or > 4 || r.Modes.Length != r.InitialFrequencies.Length || r.Modes.Any(m => m is null))
            throw new FormatException("联合拟合算法、初值或模态数量无效。");
        CheckText(document.SourceFingerprint, "联合拟合来源校验");
    }
}
