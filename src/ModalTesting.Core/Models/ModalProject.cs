using ModalTesting.Core.Units;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Models;

public enum CurveKind { Magnitude, Phase, Real, Imaginary }
public sealed record FrfViewState(double MinimumHz, double MaximumHz, CurveKind Curve);

/// <summary>An immutable, self-contained snapshot of the currently supported analysis workspace.</summary>
public sealed class ModalProject
{
    public ModalProject(FrequencyResponse? frf, ModalParameters? cmp, SingleModeFitResult? fit,
        FrfViewState? view, int? selectedModeNumber, AcquisitionSession? acquisition = null,
        SpectralOptions? spectralOptions = null, SpectralAnalysis? spectra = null, VoltageRecord? voltageRecord = null,
        SpectralModeFit? spectralFit = null, MultiModeAnalysis? multiMode = null)
    {
        if ((frf is null) != (view is null)) throw new ArgumentException("FRF 与显示频段必须同时存在或同时缺省。");
        if (view is not null && (!double.IsFinite(view.MinimumHz) || !double.IsFinite(view.MaximumHz) ||
            view.MinimumHz >= view.MaximumHz || view.MinimumHz < frf!.MinimumFrequencyHz ||
            view.MaximumHz > frf.MaximumFrequencyHz || !Enum.IsDefined(view.Curve) ||
            frf.Samples.Count(s => s.FrequencyHz >= view.MinimumHz && s.FrequencyHz <= view.MaximumHz) < 2))
            throw new ArgumentException("工程显示频段或曲线类型无效。");
        if (selectedModeNumber is { } number && (cmp is null || number < 1 || number > cmp.Modes.Count))
            throw new ArgumentException("选中阶次超出 CMP 范围。");
        if (fit is not null && (frf is null || !ReferenceEquals(fit.Input, frf) ||
            frf.SourceUnit.Quantity != FrfQuantity.DisplacementPerForce || fit.MinimumFrequencyHz <= 0 ||
            fit.MinimumFrequencyHz < frf.MinimumFrequencyHz || fit.MaximumFrequencyHz > frf.MaximumFrequencyHz ||
            fit.FrequencyHz <= fit.Samples[0].FrequencyHz || fit.FrequencyHz >= fit.Samples[^1].FrequencyHz ||
            fit.Samples.Count is < 12 or > 20_000 || fit.DampingRatio is < 0.0001 or > 0.2 ||
            fit.Warnings.Any(string.IsNullOrWhiteSpace)))
            throw new ArgumentException("拟合结果与工程 FRF 或支持的算法范围不一致。");
        SpectralOptions = spectralOptions ?? SpectralOptions.Default;
        if (spectra is not null && (acquisition is null || !spectra.Matches(acquisition) || spectra.Options != SpectralOptions))
            throw new ArgumentException("频谱结果与已接受记录或处理设置不一致，请重新计算。");
        Frf = frf; Cmp = cmp; Fit = fit; View = view; SelectedModeNumber = selectedModeNumber; Acquisition = acquisition;
        if (spectralFit is not null && !ReferenceEquals(spectralFit.Input.Spectrum, spectra))
            throw new ArgumentException("敲击拟合与当前谱结果不一致，请重新拟合。");
        if (multiMode is not null && (multiMode.SpectralInput is { } derived
                ? !ReferenceEquals(derived.Spectrum, spectra) : !ReferenceEquals(multiMode.Fit.Input, frf)))
            throw new ArgumentException("多模态结果与当前工程的输入不一致。");
        Spectra = spectra; VoltageRecord = voltageRecord; SpectralFit = spectralFit; MultiMode = multiMode;
    }

    public FrequencyResponse? Frf { get; }
    public ModalParameters? Cmp { get; }
    public SingleModeFitResult? Fit { get; }
    public FrfViewState? View { get; }
    public int? SelectedModeNumber { get; }
    public AcquisitionSession? Acquisition { get; }
    public SpectralOptions SpectralOptions { get; }
    public SpectralAnalysis? Spectra { get; }
    public VoltageRecord? VoltageRecord { get; }
    public SpectralModeFit? SpectralFit { get; }
    public MultiModeAnalysis? MultiMode { get; }
}
