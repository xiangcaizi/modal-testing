using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Models;

/// <summary>Advisory evidence for one actual scan candidate. Does not alter identification or acceptance rules.</summary>
public sealed class ModalInputDiagnosis
{
    public ModalInputDiagnosis(AdvancedModalResult scan, ModalPole? candidate, SignalTransferInput? transfer)
    {
        if (candidate is not null && !scan.Poles.Contains(candidate)) throw new ArgumentException("诊断候选不属于当前扫描。");
        if (transfer is not null && !scan.Input.Samples.SequenceEqual(transfer.Response.Samples))
            throw new ArgumentException("诊断 H1 来源与扫描输入不一致。");
        Scan = scan; Candidate = candidate; Transfer = transfer;
        Spacing = scan.Band.Zip(scan.Band.Skip(1), (a, b) => b.FrequencyHz - a.FrequencyHz).Max();
        if (candidate is null) return;
        HalfWidth = candidate.FrequencyHz * candidate.DampingRatio;
        HalfWidthPoints = scan.Band.Count(s => Math.Abs(s.FrequencyHz - candidate.FrequencyHz) <= HalfWidth);
        // Keep edge truncation separate from spacing: missing points at an analysis boundary
        // call for a wider band, not automatically a longer time segment.
        NeedsResolution = 2 * HalfWidth < 5 * Spacing;
        ReviewHalfWidth = Math.Max(SharedCandidateReview.HalfWidthMultiplier * HalfWidth, SharedCandidateReview.MinimumFrequencyRows * Spacing / 2);
        NeedsCoverage = candidate.FrequencyHz - scan.Band[0].FrequencyHz < ReviewHalfWidth || scan.Band[^1].FrequencyHz - candidate.FrequencyHz < ReviewHalfWidth;
        RequiredLow = Math.Min(scan.Options.MinimumHz, candidate.FrequencyHz - ReviewHalfWidth);
        RequiredHigh = Math.Max(scan.Options.MaximumHz, candidate.FrequencyHz + ReviewHalfWidth);
        if (NeedsCoverage)
        {
            var band = Cover(scan.Input.Samples.Select(s => s.FrequencyHz));
            if (band is { } available) { SuggestedLow = available.Low; SuggestedHigh = available.High; CanExpandAnalysis = true; }
            else if (transfer is not null && Cover(transfer.Spectrum.Bins.Where(b => b.FrequencyHz > 0).Select(b => b.FrequencyHz)) is { } full)
            {
                try { ExpandedTransfer = new(transfer.Spectrum, full.Low, full.High); SuggestedLow = full.Low; SuggestedHigh = full.High; }
                catch (ArgumentException) { /* A force-spectrum gap or overload must not be bridged. */ }
            }
        }
        if (transfer is not null && NeedsResolution)
        {
            // Five intervals across the estimated bandwidth, rounded to a real, supported segment length.
            var source = transfer.Spectrum.Source;
            var target = 5 * source.Header.ActualRateHz / (2 * HalfWidth);
            var cap = source.Impacts is null ? 65536 : 32768;
            var n = 256;
            while (n < target && n <= cap) n *= 2;
            n = Math.Max(n, source.Options.SegmentLength * 2);
            RequestedSegmentLength = n;
            if (n <= cap && n <= source.Options.SampleCount)
            {
                SuggestedSegmentLength = n;
                if (source.Impacts is null) SuggestedAverages = 1 + (source.Options.SampleCount - n) / (n * (100 - source.Options.OverlapPercent) / 100);
            }
        }
    }
    private (double Low, double High)? Cover(IEnumerable<double> frequencies)
    {
        var values = frequencies.ToArray();
        var low = values.Where(f => f > 0 && f <= RequiredLow).DefaultIfEmpty(double.NaN).Max();
        var high = values.Where(f => f >= RequiredHigh).DefaultIfEmpty(double.NaN).Min();
        return double.IsFinite(low) && double.IsFinite(high) && low < high ? (low, high) : null;
    }
    public AdvancedModalResult Scan { get; }
    public ModalPole? Candidate { get; }
    public SignalTransferInput? Transfer { get; }
    public double Spacing { get; }
    public double HalfWidth { get; }
    public int HalfWidthPoints { get; }
    public double ReviewHalfWidth { get; }
    public double RequiredLow { get; }
    public double RequiredHigh { get; }
    public bool NeedsCoverage { get; }
    public bool NeedsResolution { get; }
    public bool CanExpandAnalysis { get; }
    public SignalTransferInput? ExpandedTransfer { get; }
    public double SuggestedLow { get; }
    public double SuggestedHigh { get; }
    public int? RequestedSegmentLength { get; }
    public int? SuggestedSegmentLength { get; }
    public long? SuggestedAverages { get; }
}
