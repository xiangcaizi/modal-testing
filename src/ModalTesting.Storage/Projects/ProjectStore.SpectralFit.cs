using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static FitDocument ToDocument(SingleModeFitResult fit) => new(SingleModeFitResult.Algorithm,
        fit.MinimumFrequencyHz, fit.MaximumFrequencyHz, fit.FrequencyHz, fit.DampingRatio, fit.StaticCompliance,
        fit.Background.Real, fit.Background.Imaginary, fit.RelativeError, fit.VariationError, Samples(fit.Samples), fit.Warnings.ToArray(), fit.SearchSettings);

    private static SpectralModeFit? FromDocument(SpectralFitDocument? document, SpectralAnalysis? spectrum)
    {
        if (document is null) return null;
        var r = document.Fit;
        var input = new SpectralFitInput(spectrum ?? throw new FormatException("敲击拟合缺少谱结果。"), r.MinimumHz, r.MaximumHz);
        if (input.SourceFingerprint != document.SourceFingerprint)
            throw new FormatException("敲击拟合与原始记录、处理设置或谱数据的校验不一致。");
        return new SpectralModeFit(input, new SingleModeFitResult(input.Response, r.MinimumHz, r.MaximumHz,
            r.FrequencyHz, r.DampingRatio, r.Compliance, new Complex(r.BackgroundReal, r.BackgroundImaginary),
            r.RelativeError, r.VariationError, Samples(r.Samples), r.Warnings, r.SearchSettings));
    }

    private static void ValidateFit(FitDocument fit)
    {
        if (fit.Algorithm != SingleModeFitResult.Algorithm) throw new FormatException("不支持的拟合算法版本。");
        CheckSamples(fit.Samples, 12, 20_000);
        if (fit.Warnings is null || fit.Warnings.Length > 32) throw new FormatException("拟合质量提示无效。");
        foreach (var warning in fit.Warnings) CheckText(warning, "拟合质量提示");
    }
}
