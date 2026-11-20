using ModalTesting.Core.Units;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Models;

/// <summary>An immutable, self-contained snapshot of the data and results belonging to one measurement.</summary>
public sealed class MeasurementData
{
    public MeasurementData(FrequencyResponse? frf = null, SingleModeFitResult? fit = null,
        FrfViewState? view = null, AcquisitionSession? acquisition = null,
        SpectralOptions? spectralOptions = null, SpectralAnalysis? spectra = null,
        SpectralModeFit? spectralFit = null, MultiModeAnalysis? multiMode = null, Signals.SignalTransferInput? signalTransfer = null,
        AdvancedModalResult? advancedModal = null)
    {
        if ((frf is null) != (view is null)) throw new ArgumentException("FRF 与显示频段必须同时存在或同时缺省。");
        if (view is not null && (!double.IsFinite(view.MinimumHz) || !double.IsFinite(view.MaximumHz) ||
            view.MinimumHz >= view.MaximumHz || view.MinimumHz < frf!.MinimumFrequencyHz ||
            view.MaximumHz > frf.MaximumFrequencyHz || !Enum.IsDefined(view.Curve) ||
            frf.Samples.Count(s => s.FrequencyHz >= view.MinimumHz && s.FrequencyHz <= view.MaximumHz) < 2))
            throw new ArgumentException("工程显示频段或曲线类型无效。");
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
        Frf = frf; Fit = fit; View = view; Acquisition = acquisition;
        if (spectralFit is not null && !ReferenceEquals(spectralFit.Input.Spectrum, spectra))
            throw new ArgumentException("敲击拟合与当前谱结果不一致，请重新拟合。");
        if (multiMode is not null && (multiMode.SpectralInput is { } derived
                ? !ReferenceEquals(derived.Spectrum, spectra) : !ReferenceEquals(multiMode.Fit.Input, frf)))
            throw new ArgumentException("多模态结果与当前工程的输入不一致。");
        if (signalTransfer is not null && (frf is null || frf.UnitOrigin != UnitOrigin.Derived || frf.SourceUnit != FrfUnit.MetresPerNewton ||
            frf.Source != signalTransfer.Response.Source || !frf.Samples.SequenceEqual(signalTransfer.Response.Samples)))
            throw new ArgumentException("连续 H1 来源与测量项 FRF 不一致。");
        SignalTransfer = signalTransfer;
        if (advancedModal is not null && !ReferenceEquals(advancedModal.Input, frf)) throw new ArgumentException("高级识别与当前频响输入不一致。");
        if (advancedModal?.Refinement is { } refined && refined.Data.NoiseSourceFingerprint != signalTransfer?.Spectrum.Fingerprint)
            throw new ArgumentException("单响应精修与当前 H1 来源不一致。");
        AdvancedModal = advancedModal;
        if (advancedModal?.CandidateReview is { } review && review.Data.NoiseSourceFingerprint != signalTransfer?.Spectrum.Fingerprint)
            throw new ArgumentException("单响应候选复核与当前 H1 来源不一致。");
        Spectra = spectra; SpectralFit = spectralFit; MultiMode = multiMode;
    }

    public FrequencyResponse? Frf { get; }
    public SingleModeFitResult? Fit { get; }
    public FrfViewState? View { get; }
    public AcquisitionSession? Acquisition { get; }
    public SpectralOptions SpectralOptions { get; }
    public SpectralAnalysis? Spectra { get; }
    public SpectralModeFit? SpectralFit { get; }
    public MultiModeAnalysis? MultiMode { get; }
    public Signals.SignalTransferInput? SignalTransfer { get; }
    public AdvancedModalResult? AdvancedModal { get; }
}
