using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.TestSupport;

namespace ModalTesting.Core.Tests;

public sealed class SpectralFitTests
{
    [Fact]
    public void ConversionPreservesComplexSignAndUsesExactSampledBand()
    {
        var spectrum = AnalyticSpectrum.Create(); var original = spectrum.Bins.ToArray();
        var input = new SpectralFitInput(spectrum, 100.2, 140.8);
        Assert.Equal(101, input.Response.MinimumFrequencyHz); Assert.Equal(140, input.Response.MaximumFrequencyHz);
        Assert.Equal(FrfUnit.MetresPerNewton, input.Response.SourceUnit); Assert.Equal(UnitOrigin.Derived, input.Response.UnitOrigin);
        foreach (var sample in input.Response.Samples)
        {
            var w = 2 * Math.PI * sample.FrequencyHz;
            var expected = 1 / new Complex(2 * (Math.Pow(2 * Math.PI * 120, 2) - w * w), 2 * .02 * 2 * 2 * Math.PI * 120 * w);
            Assert.InRange((sample.Value - expected).Magnitude / expected.Magnitude, 0, 1e-14);
        }
        Assert.True(input.Response.Samples.Single(s => s.FrequencyHz == 120).Value.Imaginary < 0);
        Assert.Equal(original, spectrum.Bins); Assert.Same(spectrum, input.Spectrum);
    }

    [Theory]
    [InlineData(0, 140)] [InlineData(-10, 140)] [InlineData(140, 100)] [InlineData(100, 100)]
    [InlineData(100, 110)] [InlineData(100, 3000)] [InlineData(double.NaN, 140)] [InlineData(100, double.PositiveInfinity)]
    public void InvalidOrInsufficientBandsAreRejected(double minimum, double maximum) =>
        Assert.Throws<ArgumentException>(() => new SpectralFitInput(AnalyticSpectrum.Create(), minimum, maximum));

    [Fact]
    public void GapInsideBandIsRejectedButUnselectedGapDoesNotBlockFit()
    {
        Assert.Contains("缺口", Assert.Throws<ArgumentException>(() => new SpectralFitInput(AnalyticSpectrum.Create(gap: 120), 100, 140)).Message);
        Assert.Equal(41, new SpectralFitInput(AnalyticSpectrum.Create(gap: 150), 100, 140).Response.Samples.Count);
    }

    [Fact]
    public void FitMustReferenceItsConvertedInputAndCurrentSpectrum()
    {
        var spectrum = AnalyticSpectrum.Create(); var result = AnalyticSpectrum.ExactFit(spectrum);
        Assert.Throws<ArgumentException>(() => new SpectralModeFit(new SpectralFitInput(spectrum, 100, 140), result.Fit));
        Assert.Throws<ArgumentException>(() => new ModalProject(null, null, null, null, null, spectralFit: result));
    }
}
