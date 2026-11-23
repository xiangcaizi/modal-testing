using ModalTesting.Core.Models;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class WeakModeDiagnosticTests
{
    private static ModalPole Pole(int order, int index, double f, double z, int? previous = null) => new(order, index, f, z, PoleStability.New, 0, previous, null, null);
    private static ModalOrderResult Order(int order, params ModalPole[] poles) => new(order, order, order - 2 * poles.Length, null, poles);
    [Fact]
    public void FindsMissedAdmissiblePathWithoutChangingAssignment()
    {
        ModalOrderResult[] orders = [Order(4, Pole(4, 0, 100, .01), Pole(4, 1, 100.4, .02)),
            Order(6, Pole(6, 0, 100.1, .02, 0)), Order(8, Pole(8, 0, 100.2, .02, 0))];
        var d = WeakModeTrajectory.Analyze(orders, new(20, 400, 4, 8), 100.2);
        Assert.Equal("assignment-gap", d.Diagnosis); Assert.Equal(1, d.ActualLongestTransitions); Assert.Equal(2, d.OracleLongestTransitions);
        Assert.Equal(new[] { "4:1", "6:0", "8:0" }, d.OraclePath); Assert.Equal(0, orders[1].Poles[0].PreviousIndex);
    }
    [Fact]
    public void ParameterDriftCannotBeRepairedByAnotherAssignment()
    {
        ModalOrderResult[] orders = [Order(4, Pole(4, 0, 100, .01)), Order(6, Pole(6, 0, 100.1, .02, 0)), Order(8, Pole(8, 0, 100.2, .04, 0))];
        var d = WeakModeTrajectory.Analyze(orders, new(20, 400, 4, 8), 100);
        Assert.Equal("no-admissible-stable-path", d.Diagnosis); Assert.Equal(0, d.OracleLongestTransitions);
        Assert.All(d.Edges, e => { Assert.True(e.FrequencyChange < .01); Assert.True(e.DampingChange > .1); });
    }
    [Fact]
    public void MissingOrderDoesNotBridgeAStableChain()
    {
        ModalOrderResult[] orders = [Order(4, Pole(4, 0, 100, .02)), Order(8, Pole(8, 0, 100, .02, 0)), Order(10, Pole(10, 0, 100, .02, 0))];
        var d = WeakModeTrajectory.Analyze(orders, new(20, 400, 4, 10), 100);
        Assert.Equal(1, d.ActualLongestTransitions); Assert.Equal(1, d.OracleLongestTransitions);
        Assert.Equal("no-nearby-candidate", WeakModeTrajectory.Analyze(orders, new(20, 400, 4, 10), 200).Diagnosis);
    }
    [Fact]
    public async Task BaselineRecordExactlyReproducesFrozenGeneratorAndMoreAveragesKeepItsPrefix()
    {
        var profile = IteratedScanCase.Validation[1];
        var original = new IndependentTimeTransferFixture(.003, 33013, response: profile.Structure.Response, noiseShape: profile.NoiseMultiplier);
        var baseline = new ControlledTimeTransferFixture(.003, 33013, response: profile.Structure.Response, noiseShape: profile.NoiseMultiplier);
        var longer = new ControlledTimeTransferFixture(.003, 33013, averages: 256, response: profile.Structure.Response, noiseShape: profile.NoiseMultiplier);
        foreach (var channel in new[] { 0, 1, 2 })
        {
            var expected = await original.ReadChannelAsync(channel, 0, (int)original.SampleCount);
            Assert.Equal(expected, await baseline.ReadChannelAsync(channel, 0, expected.Length));
            Assert.Equal(expected, await longer.ReadChannelAsync(channel, 0, expected.Length));
        }
    }
    [Fact]
    public void CovarianceBaselineReproducesFrozenDataAndAveragingReducesError()
    {
        var profile = IteratedScanCase.Validation[1]; var baseline = WeakInputCondition.All[0].Covariance(profile, .003, 33013);
        Assert.Equal(profile.Covariance(.003, 33013).Spectrum.Bins.Select(b => b.Density), baseline.Spectrum.Bins.Select(b => b.Density));
        var more = WeakInputCondition.All[2].Covariance(profile, .003, 33013);
        foreach (var (a, b) in baseline.Response.Samples.Zip(more.Response.Samples))
        {
            var truth = profile.Structure.Response(1, a.FrequencyHz);
            Assert.InRange((b.Value - truth - .5 * (a.Value - truth)).Magnitude, 0, 1e-19);
        }
        Assert.Equal(128, WeakInputCondition.All[0].DurationSeconds); Assert.Equal(512, WeakInputCondition.All[2].DurationSeconds);
        Assert.Equal(128, WeakInputCondition.All[3].DurationSeconds); Assert.Equal(.25, WeakInputCondition.All[3].BinSpacingHz);
        Assert.Equal(Math.Sqrt(2), WeakInputCondition.All[3].ExpectedStdScale);
    }
}
