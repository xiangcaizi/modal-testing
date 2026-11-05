using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SharedModeFitterTests
{
    [Fact]
    public void IndependentComplexBackgroundsDoNotBiasSharedShapes()
    {
        var items = SharedModalFixture.Create();
        var offsets = Enumerable.Range(0, 5).Select(p => new System.Numerics.Complex((p + 1) * 2e-6, (p - 2) * 1e-6)).ToArray();
        for (var p = 0; p < 5; p++)
        {
            var data = items[p].Data; var frf = data.Frf!;
            items[p] = new(items[p].Definition, new(new FrequencyResponse(frf.Samples.Select(s => new FrfSample(s.FrequencyHz, s.Value + offsets[p])),
                frf.SourceUnit, frf.UnitOrigin, frf.Source), view: data.View));
        }
        var fit = new SharedModeFitter().Fit(SharedModalFixture.Input(items));
        for (var p = 0; p < 5; p++)
        {
            Assert.InRange((fit.Channels[p].Background - offsets[p]).Magnitude, 0, 1e-10);
            for (var m = 0; m < 2; m++) Assert.InRange(Math.Abs(fit.Shapes[m].Components[p] - SharedModalFixture.Shape(p, m)), 0, 1e-4);
        }
    }
    [Theory] [InlineData(2, false)] [InlineData(4, false)] [InlineData(2, true)]
    public void RecoversSharedPolesAndAxisCorrectedShapesFromIndependentModalEquations(int modes, bool spectral)
    {
        var fit = new SharedModeFitter().Fit(SharedModalFixture.Input(modes: modes, spectral: spectral));
        for (var m = 0; m < modes; m++)
        {
            Assert.InRange(Math.Abs(fit.Modes[m].FrequencyHz - SharedModalFixture.Frequencies[m]), 0, .001);
            Assert.InRange(Math.Abs(fit.Modes[m].DampingRatio - SharedModalFixture.Damping[m]), 0, 1e-5);
            for (var p = 0; p < 5; p++) Assert.InRange(Math.Abs(fit.Shapes[m].Components[p] - SharedModalFixture.Shape(p, m)), 0, 1e-4);
        }
        Assert.InRange(fit.RelativeError, 0, 1e-5);
    }
    [Fact]
    public void NodalChannelsRemainZeroAndPermutationDoesNotChangeModesOrShapeSigns()
    {
        var items = SharedModalFixture.Create(nodes: true); var solver = new SharedModeFitter();
        var first = solver.Fit(SharedModalFixture.Input(items)); var reverse = solver.Fit(SharedModalFixture.Input(items.Reverse().ToArray()));
        Assert.Null(first.Channels[4].RelativeError); Assert.All(first.Channels[4].Coefficients, c => Assert.Equal(0, c));
        Assert.InRange(Math.Abs(first.Shapes[0].Components[1]), 0, 1e-6);
        for (var m = 0; m < 2; m++)
        {
            Assert.Equal(first.Shapes[m].AnchorMeasurementId, reverse.Shapes[m].AnchorMeasurementId);
            Assert.InRange(Math.Abs(first.Modes[m].FrequencyHz - reverse.Modes[m].FrequencyHz), 0, 1e-4);
            for (var p = 0; p < 5; p++) Assert.InRange(Math.Abs(first.Shapes[m].Components[p] - reverse.Shapes[m].Components[4 - p]), 0, 1e-5);
        }
    }
    [Fact]
    public void NoiseRetainsUsefulParametersWhilePhaseMismatchProducesReviewWarning()
    {
        var solver = new SharedModeFitter(); var noisy = solver.Fit(SharedModalFixture.Input(SharedModalFixture.Create(noisy: true)));
        Assert.InRange(noisy.Modes[0].FrequencyHz, 119.9, 120.1); Assert.InRange(noisy.Modes[1].FrequencyHz, 174.9, 175.1);
        for (var p = 0; p < 5; p++) Assert.InRange(Math.Abs(noisy.Shapes[0].Components[p] - SharedModalFixture.Shape(p, 0)), 0, .01);
        var phase = solver.Fit(SharedModalFixture.Input(SharedModalFixture.Create(wrongPhase: true)));
        Assert.Contains(phase.Warnings, w => w.Contains("P1") && w.Contains("相位")); Assert.True(phase.Channels[0].RelativeError > .05);
    }
    [Fact]
    public async Task CancellationBeforeAndDuringOptimizationLeavesNoResult()
    {
        var input = SharedModalFixture.Input(modes: 4); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SharedModeFitter().FitAsync(input, cancel.Token));
        using var active = new CancellationTokenSource(); var work = new SharedModeFitter().FitAsync(input, active.Token); active.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
    }
}
