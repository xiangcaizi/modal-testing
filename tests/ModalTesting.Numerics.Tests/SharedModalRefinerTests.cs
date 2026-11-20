using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public class SharedModalRefinerTests
{
    [Theory]
    [InlineData(7)]
    [InlineData(51)]
    [InlineData(913)]
    public void BlindSelectionAndWeightedRefinementKeepOriginalAndImproveObjective(int seed)
    {
        var scan = AdvancedModalIdentifier.ScanShared(NoisySharedFixture.Input(seed: seed));
        // Never use known frequencies to select or remove poles. Truth is used only after the workflow finishes.
        var keys = AdvancedModalIdentifier.SuggestShared(scan);
        var baseline = AdvancedModalIdentifier.ReconstructShared(scan, keys);
        var refined = SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.H1OutputNoise, true);
        var equal = SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.EqualChannel);
        Assert.Equal(4, keys.Count);
        Assert.Same(baseline.Scan, refined.Scan); Assert.Null(baseline.Refinement);
        Assert.True(refined.Refinement!.AfterWeightedError <= refined.Refinement.BeforeWeightedError);
        Assert.True(equal.Refinement!.AfterWeightedError <= equal.Refinement.BeforeWeightedError);
        Assert.Contains(refined.Refinement.Data.Poles.Select((p, i) => Math.Abs(p.FrequencyHz - baseline.Scan.SelectedPoles[i].FrequencyHz)), difference => difference > 1e-6);
        for (var i = 0; i < 4; i++)
        {
            Assert.InRange(Math.Abs(refined.Refinement.Data.Poles[i].FrequencyHz - NoisySharedFixture.Frequencies[i]), 0, .3);
            Assert.InRange(Math.Abs(refined.Refinement.Data.Poles[i].DampingRatio / NoisySharedFixture.Damping[i] - 1), 0, .15);
        }
        Assert.Contains("对角近似", refined.Refinement.Weights.Evidence);
    }
    [Fact]
    public void ChannelPermutationKeepsRefinedPolesAndPhysicalWeightConversion()
    {
        var items = NoisySharedFixture.Create();
        AdvancedSharedModalResult Run(IEnumerable<Measurement> measurements)
        {
            var scan = AdvancedModalIdentifier.ScanShared(new(measurements, new(20, 400, 4, 20), true));
            return SharedModalRefiner.Refine(AdvancedModalIdentifier.ReconstructShared(scan, AdvancedModalIdentifier.SuggestShared(scan)), SharedRefinementWeighting.H1OutputNoise, true);
        }
        var original = Run(items); var permuted = Run(items.Reverse());
        for (var j = 0; j < 4; j++) Assert.InRange(Math.Abs(original.Refinement!.Data.Poles[j].FrequencyHz - permuted.Refinement!.Data.Poles[j].FrequencyHz), 0, 1e-6);
        var weights = original.Refinement!.Weights;
        var bins = original.Input.Channels[0].Samples;
        var quiet = bins.ToList().FindIndex(s => s.FrequencyHz == 100); var noisy = bins.ToList().FindIndex(s => s.FrequencyHz == 145);
        Assert.InRange(weights.Multipliers[0][quiet] / weights.Multipliers[0][noisy], 19.999, 20.001);
    }
    [Fact]
    public void MissingQualityUnconfirmedAssumptionsAndCancellationPreserveBaseline()
    {
        var scan = AdvancedModalIdentifier.ScanShared(NoisySharedFixture.Input());
        var baseline = AdvancedModalIdentifier.ReconstructShared(scan, AdvancedModalIdentifier.SuggestShared(scan));
        Assert.Throws<ArgumentException>(() => SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.H1OutputNoise));
        Assert.Throws<OperationCanceledException>(() => SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.EqualChannel, token: new(true)));
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.EqualChannel, token: cancellation.Token, progress: new CancelProgress(cancellation)));
        Assert.Null(baseline.Refinement);
        Assert.Throws<ArgumentException>(() => new SharedRefinementWeights(AdvancedSharedFixture.Input(), SharedRefinementWeighting.H1OutputNoise));
    }
    [Fact]
    public void NoiselessEqualChannelRefinementHasNoInventedNoiseWeights()
    {
        var scan = AdvancedModalIdentifier.ScanShared(NoisySharedFixture.Input(0));
        var baseline = AdvancedModalIdentifier.ReconstructShared(scan, AdvancedModalIdentifier.SuggestShared(scan));
        var refined = SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.EqualChannel);
        Assert.True(refined.Refinement!.AfterWeightedError < 1e-5);
        Assert.Throws<ArgumentException>(() => SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.H1OutputNoise, true));
    }
    private sealed class CancelProgress(CancellationTokenSource cancel) : IProgress<int> { public void Report(int value) => cancel.Cancel(); }
}
