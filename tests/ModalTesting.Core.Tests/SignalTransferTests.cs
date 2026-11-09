using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.TestSupport;
namespace ModalTesting.Core.Tests;
public sealed class SignalTransferTests
{
    [Fact] public void PositiveContinuousBandKeepsSignAndRejectsGapsAndSourceMismatch()
    {
        var spectrum = SignalTransferFixture.Spectrum(); var input = new SignalTransferInput(spectrum, 90, 150);
        Assert.True((input.Response.Samples[30].Value - SignalTransferFixture.Receptance(120)).Magnitude < 1e-15);
        Assert.Throws<ArgumentException>(() => new SignalTransferInput(spectrum, 0, 150));
        Assert.Throws<ArgumentException>(() => new SignalTransferInput(spectrum, 20, 150));
        Assert.Throws<ArgumentException>(() => new SignalTransferInput(spectrum, 119, 121));
        Assert.Throws<ArgumentException>(() => new MeasurementData(signalTransfer: input));
    }
    [Fact] public void FingerprintIncludesCalibrationAndSpectralMetadata()
    {
        var spectrum = SignalTransferFixture.Spectrum();
        var other = new SignalTransferSpectrum(spectrum.Source with { Options = spectrum.Source.Options with { RemoveMean = false } }, spectrum.Bins.Select(b => b.Density));
        Assert.NotEqual(spectrum.Fingerprint, other.Fingerprint);
        Assert.Throws<ArgumentException>(() => new SignalTransferSpectrum(spectrum.Source with { SampleFingerprint = "invalid" }, spectrum.Bins.Select(b => b.Density)));
    }
}
