using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SignalBandAnalyzerTests
{
    [Theory]
    [InlineData(SignalWindow.Hann, 4096, 50)]
    [InlineData(SignalWindow.Hann, 2048, 75)]
    [InlineData(SignalWindow.Rectangular, 4096, 0)]
    public async Task TwoToneBandPowerMatchesIndependentAnalyticalValues(SignalWindow window, int length, int overlap)
    {
        const double rate = 4096.25;
        var values = Enumerable.Range(0, 8192).Select(i => .25 + Math.Sin(2 * Math.PI * 128 * i / 4096) + .4 * Math.Sin(2 * Math.PI * 320 * i / 4096)).ToArray();
        var result = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values, rate), new(0, 0, values.Length, length, overlap, window, true));
        var band = SignalBandAnalyzer.Calculate(result, new(100, 200));
        Assert.Equal(.5, band.MeanSquare, 10); Assert.Equal(Math.Sqrt(.5), band.Rms, 10);
        Assert.Equal(.58, band.FullMeanSquare, 10); Assert.Equal(100 * .5 / .58, band.SharePercent!.Value, 9);
        Assert.Equal(Math.Ceiling(100 / (rate / length)) * rate / length, band.FirstHz, 9);
        Assert.Equal(Math.Floor(200 / (rate / length)) * rate / length, band.LastHz, 9);
        Assert.True(result.Statistics.Rms > Math.Sqrt(band.FullMeanSquare));
    }

    [Theory]
    [InlineData(false, 4, 13)] [InlineData(true, 0, 9)]
    public async Task FullBandIncludesDcAndNyquistWithTheirExistingWeights(bool removeMean, double dc, double total)
    {
        var result = await Analyze(Enumerable.Range(0, 4096).Select(i => 2d + (i % 2 == 0 ? 3 : -3)).ToArray(), removeMean);
        Assert.Equal(dc, SignalBandAnalyzer.Calculate(result, new(0, .1)).MeanSquare, 10);
        Assert.Equal(9, SignalBandAnalyzer.Calculate(result, new(2047.9, 2048)).MeanSquare, 10);
        Assert.Equal(total, SignalBandAnalyzer.Calculate(result, new(0, 2048)).MeanSquare, 10);
    }

    [Fact]
    public async Task FrequencyBandUsesWholeWelchEstimateRatherThanFirstFftSegment()
    {
        var result = await Analyze(Enumerable.Range(0, 8192).Select(i => (i < 4096 ? 1 : 3) * Math.Sin(2 * Math.PI * 128 * i / 4096)).ToArray());
        Assert.Equal(1, result.Spectrum[128].FftPeakAmplitude, 10);
        Assert.Equal(2.5, SignalBandAnalyzer.Calculate(result, new(100, 200)).MeanSquare, 10);
    }

    [Theory]
    [InlineData(SignalSensorKind.Force, SignalOutputUnit.Newton, 10)]
    [InlineData(SignalSensorKind.Acceleration, SignalOutputUnit.G, 10)]
    [InlineData(SignalSensorKind.Acceleration, SignalOutputUnit.MetresPerSecondSquared, 98.0665)]
    public async Task PhysicalUnitsScaleRmsLinearlyAndMeanSquareQuadratically(SignalSensorKind kind, SignalOutputUnit unit, double scale)
    {
        var values = Enumerable.Range(0, 4096).Select(i => Math.Sin(2 * Math.PI * 128 * i / 4096)).ToArray();
        var calibration = new SignalCalibration(kind, 100, kind == SignalSensorKind.Force ? SignalSensitivityUnit.MillivoltsPerNewton : SignalSensitivityUnit.MillivoltsPerG, unit);
        var result = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), new(0, 0, 4096, 4096, 0, SignalWindow.Hann, true, new(calibration, SignalCalibration.Voltage)));
        var power = SignalBandAnalyzer.Calculate(result, new(100, 200));
        Assert.Equal(.5 * scale * scale, power.MeanSquare, 7); Assert.Equal(Math.Sqrt(.5) * scale, power.Rms, 8); Assert.Equal(100, power.SharePercent!.Value, 9);
    }

    [Fact]
    public async Task GridSelectionReportsNarrowBandsAndRejectsBandsWithoutBins()
    {
        var result = await Analyze(new double[4096]);
        var one = SignalBandAnalyzer.Calculate(result, new(127.9, 128.1));
        Assert.True(one.IsNarrow); Assert.Equal(1, one.BinCount); Assert.Equal(128, one.FirstHz); Assert.Equal(128, one.LastHz);
        Assert.Equal(0, one.Rms); Assert.Null(one.SharePercent);
        Assert.Throws<ArgumentException>(() => SignalBandAnalyzer.Calculate(result, new(.1, .2)));
    }

    [Theory]
    [InlineData(-1, 2)] [InlineData(3, 2)] [InlineData(1, 1)]
    [InlineData(0, double.PositiveInfinity)] [InlineData(double.NaN, 1)] [InlineData(1, 2049)]
    public async Task InvalidRangesCannotProduceMetrics(double minimum, double maximum)
    {
        var result = await Analyze(new double[4096]);
        Assert.Throws<ArgumentException>(() => SignalBandAnalyzer.Calculate(result, new(minimum, maximum)));
    }

    [Theory]
    [InlineData("negative")] [InlineData("nan")] [InlineData("spacing")] [InlineData("overflow")] [InlineData("count")]
    public async Task InvalidSpectraAndOverflowAreRejected(string defect)
    {
        var result = await Analyze(new double[4096]); var points = result.Spectrum.ToArray();
        if (defect == "count") points = points[..^1];
        else if (defect == "overflow") points = points.Select(p => p with { PowerDensity = double.MaxValue }).ToArray();
        else points[5] = points[5] with { PowerDensity = defect == "negative" ? -1 : defect == "nan" ? double.NaN : 1, FrequencyHz = defect == "spacing" ? 20 : 5 };
        Assert.Throws<ArgumentException>(() => SignalBandAnalyzer.Calculate(result with { Spectrum = points }, new(0, 2048)));
    }

    [Fact]
    public async Task ReferenceChangesAndUndefinedZeroRatiosAreExplicit()
    {
        var reader = new SignalFixture.Reader(Enumerable.Range(0, 8192).Select(i => (i < 4096 ? 1 : 2) * Math.Sin(2 * Math.PI * 128 * i / 4096)).ToArray());
        var options = new SignalAnalysisOptions(0, 0, 4096, 4096, 0, SignalWindow.Hann, true, SignalCalibrationSet.Voltage);
        var a = await new SignalAnalyzer().AnalyzeAsync(reader, options); var b = await new SignalAnalyzer().AnalyzeAsync(reader, options with { StartSample = 4096 });
        SignalRegionResult[] rows = [new(new(Guid.NewGuid(), "A", "", a.Options, true), a), new(new(Guid.NewGuid(), "B", "", b.Options, true), b)];
        var result = SignalBandAnalyzer.Compare(rows, new(100, 200, rows[0].Region.Id));
        Assert.Equal(100, result.Rows[1].RmsChangePercent!.Value, 9); Assert.Equal(0, result.Rows[0].RmsChangePercent!.Value, 9);
        Assert.Equal(-50, SignalBandAnalyzer.Compare(rows, new(100, 200, rows[1].Region.Id)).Rows[0].RmsChangePercent!.Value, 9);
        Assert.All(SignalBandAnalyzer.Compare(rows, new(100, 200)).Rows, r => Assert.Null(r.RmsChangePercent));
        Assert.Throws<ArgumentException>(() => SignalBandAnalyzer.Compare(rows, new(100, 200, Guid.NewGuid())));
        var zero = a with { Spectrum = a.Spectrum.Select(p => p with { PowerDensity = 0 }).ToArray() };
        rows[0] = rows[0] with { Result = zero };
        var undefined = SignalBandAnalyzer.Compare(rows, new(100, 200, rows[0].Region.Id));
        Assert.Null(undefined.Rows[0].Power.SharePercent);
        Assert.All(undefined.Rows, r => { Assert.Null(r.RmsChangePercent); Assert.Contains("为零", r.ReferenceStatus); });
        rows[0] = rows[0] with { Result = zero with { Spectrum = zero.Spectrum.Select(p => p with { PowerDensity = p.FrequencyHz == 128 ? double.Epsilon : 0 }).ToArray() } };
        rows[1] = rows[1] with { Result = b with { Spectrum = b.Spectrum.Select(p => p with { PowerDensity = p.FrequencyHz == 128 ? 1e306 : 0 }).ToArray() } };
        var extreme = SignalBandAnalyzer.Compare(rows, new(100, 200, rows[0].Region.Id));
        Assert.Null(extreme.Rows[1].RmsChangePercent); Assert.Contains("超出", extreme.Rows[1].ReferenceStatus);
    }

    private static Task<SignalAnalysisResult> Analyze(double[] values, bool removeMean = true) => new SignalAnalyzer().AnalyzeAsync(
        new SignalFixture.Reader(values), new(0, 0, values.Length, 4096, 0, SignalWindow.Rectangular, removeMean, SignalCalibrationSet.Voltage));
}
