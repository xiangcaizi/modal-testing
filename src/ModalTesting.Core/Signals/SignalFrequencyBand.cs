namespace ModalTesting.Core.Signals;

public sealed record SignalFrequencyBand(double MinimumHz, double MaximumHz, Guid? ReferenceId = null)
{
    public void Validate(double? rateHz = null)
    {
        if (!double.IsFinite(MinimumHz) || !double.IsFinite(MaximumHz) || MinimumHz < 0 || MaximumHz <= MinimumHz ||
            ReferenceId == Guid.Empty || rateHz is { } rate && (!double.IsFinite(rate) || rate <= 0 || MaximumHz > rate / 2))
            throw new ArgumentException("频段须满足 0 ≤ 下限 < 上限 ≤ 实际采样率的一半。");
    }
}

public sealed record SignalBandPower(double FirstHz, double LastHz, double BinWidthHz, int BinCount,
    double MeanSquare, double Rms, double FullMeanSquare, double? SharePercent)
{
    public bool IsNarrow => BinCount < 3;
}

public sealed record SignalBandRegionResult(SignalRegionResult Source, SignalBandPower Power,
    double? RmsChangePercent, string ReferenceStatus);

public sealed record SignalBandComparison(SignalFrequencyBand Band, IReadOnlyList<SignalBandRegionResult> Rows)
{
    // Export only the snapshot that belongs to these exact source results and parameters.
    public void ValidateSources(IReadOnlyList<SignalRegionResult> sources)
    {
        SignalRegionComparison.Validate(sources); Band.Validate(sources[0].Result.Header.ActualRateHz);
        if (Rows.Count != sources.Count || Band.ReferenceId is { } id && !sources.Any(r => r.Region.Id == id))
            throw new ArgumentException("频段比较的参考或来源已变化，请重新计算频段指标。");
        for (var i = 0; i < Rows.Count; i++)
            if (Rows[i].Source != sources[i]) throw new ArgumentException("频段指标与当前区段结果不匹配。");
    }
}
