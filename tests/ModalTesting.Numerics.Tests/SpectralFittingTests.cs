using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SpectralFittingTests
{
    [Theory]
    [InlineData(120, .02, 1)] [InlineData(225.5, .05, -1)] [InlineData(64.5, .005, 1)]
    public void IndependentAcceleranceRecoversFrequencyDampingAndSignedCompliance(double frequency, double damping, double sign)
    {
        var spectrum = AnalyticSpectrum.Create(frequency, damping, sign);
        var input = new SpectralFitInput(spectrum, frequency * .7, frequency * 1.3);
        var fit = new IsolatedModeFitter().Fit(input.Response, input.Response.MinimumFrequencyHz, input.Response.MaximumFrequencyHz);
        var result = new SpectralModeFit(input, fit);
        Assert.InRange(Math.Abs(result.Fit.FrequencyHz / frequency - 1), 0, 1e-6);
        Assert.InRange(Math.Abs(result.Fit.DampingRatio / damping - 1), 0, 1e-5);
        var compliance = sign / (2 * Math.Pow(2 * Math.PI * frequency, 2));
        Assert.InRange(Math.Abs(result.Fit.StaticCompliance / compliance - 1), 0, 1e-5);
        Assert.InRange(result.Fit.RelativeError, 0, 1e-6);
    }
}
