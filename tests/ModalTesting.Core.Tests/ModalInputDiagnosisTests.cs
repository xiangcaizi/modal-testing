using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Core.Tests;
public sealed class ModalInputDiagnosisTests
{
    private static AdvancedModalResult Scan(SignalTransferInput input, double low = 118, double high = 160, double damping = .015)
    {
        var options = new ModalScanOptions(low, high, 4, 8);
        return new(input.Response, options, new[] { 4, 6, 8 }.Select(o => new ModalOrderResult(o, o, 0, null,
            [new(o, 0, 120, damping, PoleStability.New, 0, null, null, null)])));
    }
    [Fact]
    public void AvailableInputExpandsBandWithoutChangingScanAndShowsAverageTradeoff()
    {
        var input = new SignalTransferInput(SignalTransferFixture.Spectrum(), 90, 160); var scan = Scan(input);
        var d = new ModalInputDiagnosis(scan, scan.Poles[0], input);
        Assert.True(d.NeedsCoverage); Assert.True(d.CanExpandAnalysis); Assert.Null(d.ExpandedTransfer);
        Assert.Equal(114, d.SuggestedLow); Assert.Equal(160, d.SuggestedHigh); Assert.Equal(118, scan.Options.MinimumHz);
        Assert.Equal(2048, d.SuggestedSegmentLength); Assert.Equal(1, d.SuggestedAverages); Assert.Equal(1, d.Spacing);
    }
    [Fact]
    public void SavedSpectrumCanRecoverBandOutsideArchivedFrfWithoutRawRecord()
    {
        var input = new SignalTransferInput(SignalTransferFixture.Spectrum(), 118, 160); var scan = Scan(input);
        var d = new ModalInputDiagnosis(scan, scan.Poles[0], input);
        Assert.False(d.CanExpandAnalysis); Assert.NotNull(d.ExpandedTransfer);
        Assert.Same(input.Spectrum, d.ExpandedTransfer.Spectrum); Assert.Equal(114, d.ExpandedTransfer.MinimumHz);
        Assert.Equal(118, input.MinimumHz);
    }
    [Fact]
    public void SpectrumGapAndUnavailableInputCannotBeBridged()
    {
        var spectrum = SignalTransferFixture.Spectrum();
        spectrum = new(spectrum.Source, spectrum.Bins.Select(b => b.FrequencyHz == 114 ? new SpectralDensity() : b.Density));
        var input = new SignalTransferInput(spectrum, 118, 160); var scan = Scan(input);
        var d = new ModalInputDiagnosis(scan, scan.Poles[0], input);
        Assert.True(d.NeedsCoverage); Assert.False(d.CanExpandAnalysis); Assert.Null(d.ExpandedTransfer);
        var imported = new ModalInputDiagnosis(scan, scan.Poles[0], null);
        Assert.Null(imported.SuggestedSegmentLength); Assert.Null(imported.ExpandedTransfer);
    }
    [Fact]
    public void TooShortSelectionOrSegmentLimitCannotOfferRecompute()
    {
        var spectrum = SignalTransferFixture.Spectrum(); var original = spectrum.Source;
        var shortSpectrum = new SignalTransferSpectrum(original with { Options = original.Options with { SampleCount = 1024 } }, spectrum.Bins.Select(b => b.Density));
        var input = new SignalTransferInput(shortSpectrum, 90, 160); var scan = Scan(input);
        var d = new ModalInputDiagnosis(scan, scan.Poles[0], input);
        Assert.Equal(2048, d.RequestedSegmentLength); Assert.Null(d.SuggestedSegmentLength);
        scan = Scan(input, damping: .00001); d = new(scan, scan.Poles[0], input);
        Assert.True(d.RequestedSegmentLength > 65536); Assert.Null(d.SuggestedSegmentLength);
    }
    [Fact]
    public void EdgeTruncationAloneDoesNotRequestLongerSegments()
    {
        var input = new SignalTransferInput(SignalTransferFixture.Spectrum(), 90, 160);
        var scan = Scan(input, low: 119, damping: .05); var d = new ModalInputDiagnosis(scan, scan.Poles[0], input);
        Assert.True(d.NeedsCoverage); Assert.True(d.CanExpandAnalysis); Assert.False(d.NeedsResolution);
        Assert.Null(d.SuggestedSegmentLength);
    }
    [Fact]
    public void NoCandidateDoesNotInventBandwidthAndDifferentSourceIsRejected()
    {
        var input = new SignalTransferInput(SignalTransferFixture.Spectrum(), 90, 160); var scan = Scan(input);
        var d = new ModalInputDiagnosis(scan, null, input);
        Assert.False(d.NeedsCoverage); Assert.False(d.NeedsResolution); Assert.Null(d.SuggestedSegmentLength);
        Assert.Throws<ArgumentException>(() => new ModalInputDiagnosis(scan, scan.Poles[0], new(SignalTransferFixture.Spectrum(1), 90, 160)));
    }
}
