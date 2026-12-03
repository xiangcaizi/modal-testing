using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SharedRealModalTests
{
    [Theory]
    [InlineData(false, false)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(true, true)]
    public void JointRealFitRecoversOscillatorsAndDrivingScale(bool signed, bool reversedForce)
    {
        var original = SharedRealFixture.Create(signed: signed, flipForce: reversedForce);
        var result = SharedModalRefiner.RefineReal(original, SharedRefinementWeighting.EqualChannel, SharedRealFixture.Settings(original));
        var fit = result.RealRefinement!; var model = CommonModalSnapshot.From(result);
        Assert.True(fit.AfterWeightedError < 1e-6, fit.AfterWeightedError.ToString("R"));
        Assert.Same(original.Scan, result.Scan); Assert.Null(original.RealRefinement);
        Assert.All(fit.Data.Channels.SelectMany(c => c.Residues), r => Assert.Equal(0, r.Real));
        for (var j = 0; j < 2; j++)
        {
            var mode = model.Modes[j]; var expectedMass = MatrixDynamicsFixture.Masses[j] / Math.Pow(MatrixDynamicsFixture.Shape(j, 0), 2);
            Assert.InRange(Math.Abs(mode.FrequencyHz - MatrixDynamicsFixture.Frequencies[j]), 0, 1e-5);
            Assert.InRange(Math.Abs(mode.DampingRatio - MatrixDynamicsFixture.Damping(j)), 0, 1e-6);
            Assert.InRange(Math.Abs(mode.MassKg!.Value / expectedMass - 1), 0, 1e-5);
            Assert.Equal(1, model.Components.Single(c => c.Number == j + 1 && c.Response.EndsWith("+X")).Real, 9);
            Assert.InRange(Math.Abs(model.Components.Single(c => c.Number == j + 1 && c.Response.EndsWith("+Y")).Real - MatrixDynamicsFixture.Shape(j, 1) / MatrixDynamicsFixture.Shape(j, 0)), 0, 1e-5);
        }
        foreach (var channel in model.Channels)
            foreach (var sample in channel.Samples.Where((_, i) => i % 71 == 0))
            {
                var s = new Complex(0, 2 * Math.PI * sample.FrequencyHz);
                var h = channel.UpperResidual + channel.LowerResidual / (s * s);
                foreach (var c in channel.Contributions)
                {
                    var m = model.Modes[c.Number - 1]; var w = 2 * Math.PI * m.FrequencyHz;
                    h += c.RealCoefficient!.Value / (s * s + 2 * m.DampingRatio * w * s + w * w);
                }
                Assert.InRange((h - sample.Value).Magnitude, 0, 1e-15);
            }
    }
    [Fact]
    public void MissingDrivingPointDoesNotInventCommonMass()
    {
        var baseline = SharedRealFixture.Create(driving: false);
        var result = SharedModalRefiner.RefineReal(baseline, SharedRefinementWeighting.EqualChannel, SharedRealFixture.Settings(baseline));
        var model = CommonModalSnapshot.From(result);
        Assert.All(model.Modes, m => { Assert.Null(m.MassKg); Assert.Contains("缺少驱动点", m.Normalization); });
        Assert.Contains(model.Channels.SelectMany(c => c.Contributions), c => c.RealCoefficient < 0);
        Assert.All(model.Components, c => Assert.Equal(0, c.Imaginary));
    }
    [Fact]
    public void FixedBoundsContinuationCancellationAndWrongModelAreHandled()
    {
        var original = SharedRealFixture.Create(); var settings = SharedRealFixture.Settings(original);
        settings = settings with { Bounds = settings.Bounds.Select((b, i) => b with {
            MinimumFrequencyHz = MatrixDynamicsFixture.Frequencies[i], MaximumFrequencyHz = MatrixDynamicsFixture.Frequencies[i],
            MinimumDampingRatio = MatrixDynamicsFixture.Damping(i), MaximumDampingRatio = MatrixDynamicsFixture.Damping(i) }).ToArray() };
        var fit = SharedModalRefiner.RefineReal(original, SharedRefinementWeighting.EqualChannel, settings);
        Assert.All(fit.RealRefinement!.Boundaries, b => { Assert.Equal(ModalBoundState.Fixed, b.FrequencyState); Assert.False(b.TouchesBoundary); });
        var continued = SharedModalRefiner.RefineReal(fit, SharedRefinementWeighting.EqualChannel, settings with { SeedSource = ComplexModalSeedSource.PreviousComplex });
        Assert.True(continued.RealRefinement!.AfterWeightedError <= fit.RealRefinement.AfterWeightedError + 1e-12);
        Assert.Throws<OperationCanceledException>(() => SharedModalRefiner.RefineReal(original, SharedRefinementWeighting.EqualChannel, settings, token: new CancellationToken(true)));
        Assert.Throws<ArgumentException>(() => new AdvancedSharedModalResult(original.Input, original.Channels, refinement: fit.RealRefinement.Data));
        var channels = fit.RealRefinement.Data.Channels.ToArray();
        channels[0] = channels[0] with { Residues = channels[0].Residues.Select(r => r with { Real = 1e-6 }).ToArray() };
        Assert.Throws<ArgumentException>(() => new AdvancedSharedModalResult(original.Input, original.Channels, realRefinement: fit.RealRefinement.Data with { Channels = channels }));
    }
}
