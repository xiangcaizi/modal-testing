using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.TestSupport;

namespace ModalTesting.Core.Tests;

public sealed class MultiModeModelTests
{
    [Theory] [InlineData(false)] [InlineData(true)]
    public void ProjectRejectsResultBoundToAnotherInput(bool spectral)
    {
        var first = AnalyticSpectrum.MultiProject(spectral); var other = AnalyticSpectrum.MultiProject(spectral);
        Assert.Throws<ArgumentException>(() => new ModalProject(other.Frf, null, null, other.View, null,
            other.Acquisition, other.SpectralOptions, other.Spectra, multiMode: first.MultiMode));
    }
    [Fact]
    public void MutableConstructorInputsAreSnapshottedAndReconstructionMatchesTruth()
    {
        var first = AnalyticSpectrum.MultiProject(false).MultiMode!.Fit;
        var seeds = first.InitialFrequencies.ToArray(); var modes = first.Modes.ToArray();
        var copy = new MultiModeFitResult(first.Input, 100, 180, seeds, modes, Complex.Zero);
        seeds[0] = 130; modes[0] = new(130, .04, 1);
        Assert.Equal(120, copy.InitialFrequencies[0]); Assert.Equal(120, copy.Modes[0].FrequencyHz);
        Assert.InRange(copy.RelativeError, 0, 1e-14); Assert.Equal(first.Samples, copy.Samples);
    }
}
