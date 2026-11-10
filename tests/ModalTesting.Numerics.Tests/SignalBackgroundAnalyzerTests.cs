using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SignalBackgroundAnalyzerTests
{
    private static readonly SignalFrequencyBand Band = new(47, 53);
    private static async Task<SignalAnalysisResult> Result(double amplitude = .001, SignalSetup? setup = null, int channel = 0,
        int length = 4096, bool removeMean = true, double dc = .002)
    {
        setup ??= SignalFixture.Setup();
        var values = Enumerable.Range(0, 8192).Select(i => dc + amplitude * Math.Sin(2 * Math.PI * 50 * i / 4096)).ToArray();
        var source = new SignalFixture.Reader(values);
        var result = await new SignalAnalyzer().AnalyzeAsync(source, new(channel, 0, 8192, length, 50, SignalWindow.Hann, removeMean,
            SignalCalibrationSet.From(setup.Channels.Select(c => c.Sensor!.Calibration).ToArray())));
        return result with { Header = result.Header.WithSetup(setup) };
    }
    [Fact]
    public async Task CalibratedToneRetainsIndependentRawVoltageAndWelchBandPower()
    {
        var result = await Result(); var metrics = SignalBackgroundAnalyzer.Calculate(result, Band);
        Assert.Equal(.001 / Math.Sqrt(2), metrics.AcRmsVolts, 12);
        Assert.Equal(.001 / Math.Sqrt(2), metrics.BandRmsVolts, 12);
        Assert.Equal(.1 / Math.Sqrt(2), metrics.AcRms, 10); Assert.Equal("N", metrics.Unit);
        Assert.Equal(100, metrics.Band.SharePercent!.Value, 8); Assert.Equal(50, metrics.DominantHz);
        Assert.Contains(metrics.Notes, n => n.Contains("疑似工频"));
        Assert.True(result.Statistics.Rms > metrics.AcRms); // DC is not classified as AC noise.
    }
    [Fact]
    public async Task KnownSensorAcrossRecordsShowsAnalyticalReduction()
    {
        var setup = SignalFixture.Setup(); var baseline = await Result(setup: setup); var current = await Result(.0005, setup);
        var comparison = Compare(current, baseline);
        Assert.True(comparison.Compatible); Assert.Equal(-50, comparison.AcRmsChangePercent!.Value, 9);
        Assert.Equal(-50, comparison.BandRmsChangePercent!.Value, 9);
    }
    [Theory]
    [InlineData("sensor")] [InlineData("calibration")] [InlineData("spectrum")] [InlineData("constant")]
    [InlineData("overload")] [InlineData("interrupted")] [InlineData("same")] [InlineData("unknown")]
    public async Task IncompatibleInputsNeverProduceImprovementPercentage(string condition)
    {
        var setup = SignalFixture.Setup(); var baseline = await Result(setup: setup); var current = await Result(.0005, setup);
        current = condition switch
        {
            "sensor" => current with { Header = current.Header.WithSetup(SignalFixture.Setup()) },
            "calibration" => current with { Options = current.Options with { Calibrations = SignalCalibrationSet.Voltage } },
            "spectrum" => await Result(.0005, setup, length: 2048),
            "constant" => await Result(0, setup),
            "overload" => current with { Quality = current.Quality! with { OverloadCount = 1 } },
            "interrupted" => current with { Footer = current.Footer with { Completion = SignalCompletion.Interrupted } },
            "same" => baseline,
            "unknown" => current with { Header = SignalFixture.Header() },
            _ => current
        };
        var comparison = Compare(current, baseline);
        Assert.False(comparison.Compatible); Assert.Null(comparison.AcRmsChangePercent); Assert.Null(comparison.BandRmsChangePercent);
        Assert.Contains(comparison.Checks, c => c.BlocksComparison);
    }
    [Fact]
    public async Task SensorIdentitySurvivesSwappingLogicalAndPhysicalChannel()
    {
        var setup = SignalFixture.Setup(); var baseline = await Result(setup: setup);
        var swapped = new SignalSetup(setup.Id, setup.Revision + 1, setup.Channels.Reverse().ToArray());
        var current = await Result(.0005, swapped, channel: 1); var comparison = Compare(current, baseline);
        Assert.True(comparison.Compatible); Assert.Equal(-50, comparison.AcRmsChangePercent!.Value, 9);
        Assert.Contains(comparison.Checks, c => c.Name == "物理输入" && c.Status == "差异" && !c.BlocksComparison);
    }
    [Fact]
    public async Task ResolutionAndZeroEnergyAreReportedWithoutFalsePassOrDivisionByZero()
    {
        var zero = SignalBackgroundAnalyzer.Calculate(await Result(0, dc: 0), Band);
        Assert.Null(zero.Band.SharePercent); Assert.Null(zero.DominantHz);
        var coarse = SignalBackgroundAnalyzer.Calculate(await Result(length: 512), Band);
        Assert.Contains(coarse.Notes, n => n.Contains("分辨率不足"));
        Assert.DoesNotContain(coarse.Notes, n => n.Contains("疑似工频"));
        var result = await Result();
        Assert.Throws<ArgumentException>(() => SignalBackgroundAnalyzer.Calculate(result, new(3000, 4000)));
    }
    private static SignalBackgroundComparison Compare(SignalAnalysisResult current, SignalAnalysisResult baseline) =>
        SignalBackgroundAnalyzer.Compare(current, baseline, SignalBackgroundAnalyzer.Calculate(current, Band), SignalBackgroundAnalyzer.Calculate(baseline, Band));
}
