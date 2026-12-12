using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SignalRangeMarginTests
{
    [Theory]
    [InlineData(.9989)][InlineData(-.9989)][InlineData(.999)][InlineData(-.999)]
    [InlineData(.9995)][InlineData(-.9995)][InlineData(1)][InlineData(-1)]
    public async Task QualityWelchAndImpactReviewUseTheSameRawVoltageMargin(double fraction)
    {
        var reader = new SignalImpactFixture.Reader(4096, [512, 2560]);
        reader.Values[0][512] = 10 * fraction;
        var options = SignalImpactFixture.Options(reader);
        var quality = (await new SignalAnalyzer().AnalyzeAsync(reader, options with { Channel = 0 })).Quality!;
        var transfers = await new SignalTransferAnalyzer().AnalyzeAsync(reader, options, [0]);
        var review = await new SignalImpactAnalyzer().DetectAsync(reader, options, [0], new(10, 64));
        var expected = Math.Abs(fraction) >= .999 ? 1 : 0;
        Assert.Equal(expected, quality.H1RangeScreenCount);
        Assert.Equal(expected, transfers[0].Source.ResponseOverloads);
        Assert.Equal(expected > 0, review.Candidates[0].Flags.HasFlag(SignalImpactFlags.Overload));
        Assert.Equal(Math.Abs(fraction) >= 1 ? 1 : 0, quality.OverloadCount);
        Assert.Equal(expected > 0 ? 512L : (long?)null, quality.FirstH1RangeScreenSample);
        Assert.Equal(quality.FirstH1RangeScreenSample, quality.LastH1RangeScreenSample);
        // Two isolated pulses: the other two non-overlapping blocks are zero.
        // The DFT phases cancel in Gfy/Gff; verify the existing estimator independently.
        var expectedH1 = (40 * (10 * fraction * SignalCalibration.StandardGravity / .1) + 25 * 50) / (40 * 40 + 25 * 25);
        Assert.Equal(expectedH1, transfers[0].Bins[100].H1!.Value.Real, 10);
        Assert.Equal(0, transfers[0].Bins[100].H1!.Value.Imaginary, 10);
        Assert.Equal(2d * (40 * 40 + 25 * 25) / (1024 * 1024 * 4), transfers[0].Bins[100].Density.Force, 12);
        // Count raw samples, independent of physical calibration, window and mean removal.
        var voltage = options with { Channel = 0, Calibrations = SignalCalibrationSet.From(Enumerable.Repeat(SignalCalibration.Voltage, 3).ToArray()), RemoveMean = false, Window = SignalWindow.Hann };
        Assert.Equal(quality, (await new SignalAnalyzer().AnalyzeAsync(reader, voltage)).Quality);
    }
}
