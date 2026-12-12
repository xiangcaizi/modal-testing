using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Signals;

/// <summary>Descriptive statistics of available bins, not a pass/fail criterion or an uncertainty estimate.</summary>
public sealed record SignalTransferBandStatistics(int BinCount, int MissingH1Count, int CoherenceCount,
    double? MinimumCoherence, double? MedianCoherence)
{
    public static SignalTransferBandStatistics Calculate(IEnumerable<SpectralBin> bins)
    {
        var selected = bins.ToArray();
        var values = selected.Where(b => b.Coherence.HasValue).Select(b => b.Coherence!.Value).Order().ToArray();
        // Missing coherence is excluded; a measured zero is retained. Even counts use both central values.
        double? median = values.Length == 0 ? null : (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
        return new(selected.Length, selected.Count(b => b.H1 is null), values.Length,
            values.Length == 0 ? null : values[0], median);
    }
    public string Describe() => $"{BinCount} 点，H1 缺口 {MissingH1Count}，相干可用 {CoherenceCount}/{BinCount}" +
        (CoherenceCount > 0 ? $"，最小 {MinimumCoherence:G4} / 中位 {MedianCoherence:G4}" : "（不可用，未补零）");
}
