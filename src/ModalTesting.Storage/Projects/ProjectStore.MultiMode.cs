using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static MultiModeDocument? ToDocument(MultiModeAnalysis? analysis) => analysis is null ? null : new(
        analysis.Source, analysis.SpectralInput is null ? null : SpectralFitInput.Conversion, analysis.SourceFingerprint,
        ToDocument(analysis.Fit), analysis.Assessment is not { } a ? null : new(JointFitAssessment.Algorithm,
            a.AutomaticSeeds ? JointFitAssessment.CandidateAlgorithm : null, a.AutomaticSeeds,
            a.Trials.Select(t => new JointTrialDocument(t.Kind, t.Fit is null ? null : ToDocument(t.Fit), t.Failure)).ToArray()));

    private static JointFitDocument ToDocument(MultiModeFitResult fit) => new(MultiModeFitResult.Algorithm,
        fit.MinimumFrequencyHz, fit.MaximumFrequencyHz, fit.InitialFrequencies.ToArray(),
        fit.Modes.Select(m => new JointModeDocument(m.FrequencyHz, m.DampingRatio, m.StaticCompliance)).ToArray(), fit.Background.Real, fit.Background.Imaginary, fit.SearchSettings);

    private static MultiModeFitResult FromDocument(JointFitDocument r, FrequencyResponse input) => new(input,
        r.MinimumHz, r.MaximumHz, r.InitialFrequencies, r.Modes.Select(m => new FittedMode(m.FrequencyHz, m.DampingRatio, m.StaticCompliance)),
        new Complex(r.BackgroundReal, r.BackgroundImaginary), r.SearchSettings);

    private static MultiModeAnalysis? FromDocument(MultiModeDocument? document, FrequencyResponse? frf, SpectralAnalysis? spectrum)
    {
        if (document is null) return null;
        var r = document.Fit;
        var derived = document.Source == MultiModeSource.ImpactSpectra
            ? new SpectralFitInput(spectrum ?? throw new FormatException("联合拟合缺少源谱。"), r.MinimumHz, r.MaximumHz) : null;
        var input = derived?.Response ?? frf ?? throw new FormatException("联合拟合缺少源 FRF。");
        var fit = FromDocument(r, input);
        var assessment = document.Assessment is not { } a ? null : new JointFitAssessment(fit, a.AutomaticSeeds,
            a.Trials.Select(t => new JointFitTrial(t.Kind, t.Fit is null ? null : FromDocument(t.Fit, input), t.Failure)));
        var result = new MultiModeAnalysis(fit, derived, assessment);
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
        ValidateJointFit(r);
        if (document.Assessment is { } a)
        {
            if (a.Algorithm != JointFitAssessment.Algorithm || a.CandidateAlgorithm != (a.AutomaticSeeds ? JointFitAssessment.CandidateAlgorithm : null) ||
                a.Trials is null || a.Trials.Length != 4 || a.Trials.Any(t => t is null || !Enum.IsDefined(t.Kind)))
                throw new FormatException("稳定性检查算法或记录无效。");
            foreach (var t in a.Trials) if (t.Fit is not null) ValidateJointFit(t.Fit);
        }
        CheckText(document.SourceFingerprint, "联合拟合来源校验");
    }
    private static void ValidateJointFit(JointFitDocument? r)
    {
        if (r is null || r.Algorithm != MultiModeFitResult.Algorithm || r.InitialFrequencies is null || r.Modes is null ||
            r.InitialFrequencies.Length is < 2 or > 4 || r.Modes.Length != r.InitialFrequencies.Length || r.Modes.Any(m => m is null))
            throw new FormatException("联合拟合算法、初值或模态数量无效。");
    }
}
