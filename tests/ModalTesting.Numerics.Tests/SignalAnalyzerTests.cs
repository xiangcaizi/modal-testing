using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SignalAnalyzerTests
{
    [Theory]
    [InlineData(SignalSensorKind.Force, SignalOutputUnit.Newton, 10)]
    [InlineData(SignalSensorKind.Acceleration, SignalOutputUnit.G, 10)]
    [InlineData(SignalSensorKind.Acceleration, SignalOutputUnit.MetresPerSecondSquared, 98.0665)]
    public async Task CalibratedSamplesStatisticsAndFftScaleLinearlyWhilePowerScalesQuadratically(SignalSensorKind kind, SignalOutputUnit unit, double scale)
    {
        var values = Enumerable.Range(0, 8192).Select(i => .25 + Math.Sin(2 * Math.PI * 128 * i / 4096)).ToArray();
        var reader = new SignalFixture.Reader(values);
        var calibration = new SignalCalibration(kind, 100, kind == SignalSensorKind.Force ? SignalSensitivityUnit.MillivoltsPerNewton : SignalSensitivityUnit.MillivoltsPerG, unit);
        var options = new SignalAnalysisOptions(1, 0, 8192, 4096, 50, SignalWindow.Hann, true, new(SignalCalibration.Voltage, calibration));
        var result = await new SignalAnalyzer().AnalyzeAsync(reader, options);
        Assert.Equal(scale, result.Spectrum[128].FftPeakAmplitude, 8);
        Assert.Equal(.5 * scale * scale, result.Spectrum.Sum(p => p.PowerDensity), 7);
        Assert.Equal(.5 * scale * scale, result.Spectrum[128].PowerSpectrum, 7);
        Assert.Equal(.25 * scale, result.Statistics.Mean, 8);
        Assert.Equal(Math.Sqrt(.5625) * scale, result.Statistics.Rms, 8);
        Assert.Equal(Math.Sqrt(.5) * scale, result.Statistics.StandardDeviation, 8);
        Assert.Equal(-.75 * scale, result.Statistics.Minimum, 8); Assert.Equal(1.25 * scale, result.Statistics.Maximum, 8);
        Assert.Contains(result.Waveform, p => Math.Abs(p.Value - 1.25 * scale) < 1e-9);
        var other = await new SignalAnalyzer().AnalyzeAsync(reader, options with { Channel = 0 });
        Assert.Equal(1, other.Spectrum[128].FftPeakAmplitude, 10); Assert.Equal("V", other.Options.CalibrationForChannel().UnitLabel());
        Assert.Equal(.25, (await reader.ReadChannelAsync(0, 0, 1))[0]);
    }

    [Theory]
    [InlineData(SignalWindow.Rectangular, 0)]
    [InlineData(SignalWindow.Hann, 50)]
    [InlineData(SignalWindow.Hann, 75)]
    public async Task ToneAmplitudeAndIntegratedPsdAgreeWithAnalyticalVarianceAcrossReadBoundaries(SignalWindow window, int overlap)
    {
        const int n = 4096, count = n * 20 + 13;
        const double rate = 4096.25;
        var values = Enumerable.Range(0, count).Select(i => .25 + Math.Sin(2 * Math.PI * 128 * i / n) + .4 * Math.Sin(2 * Math.PI * 320 * i / n)).ToArray();
        var reader = new SignalFixture.Reader(values, rate);
        var result = await new SignalAnalyzer().AnalyzeAsync(reader, new(0, 0, count, n, overlap, window, true));
        Assert.Equal(1, result.Spectrum[128].FftPeakAmplitude, 10);
        Assert.Equal(.4, result.Spectrum[320].FftPeakAmplitude, 10);
        Assert.Equal(128 * rate / n, result.Spectrum[128].FrequencyHz, 10);
        Assert.Equal(.58, result.Spectrum.Sum(b => b.PowerDensity) * rate / n, 10);
        Assert.Equal(.5, result.Spectrum[128].PowerSpectrum, 10);
        Assert.Equal(13, result.UnusedTailSamples);
        Assert.Equal(1 + (count - n) / (n * (100 - overlap) / 100), result.AverageCount);
        Assert.Equal(values.Average(), result.Statistics.Mean, 12);
        Assert.Equal(Math.Sqrt(values.Average(x => x * x)), result.Statistics.Rms, 10);
        var mean = values.Average();
        Assert.Equal(Math.Sqrt(values.Average(x => Math.Pow(x - mean, 2))), result.Statistics.StandardDeviation, 10);
        Assert.Equal(values.Min(), result.Statistics.Minimum); Assert.Equal(values.Max(), result.Statistics.Maximum);
        Assert.InRange(reader.LargestRead, 1, 65536); Assert.InRange(result.Waveform.Count, 1, 3000);
        Assert.True(result.Waveform.Zip(result.Waveform.Skip(1)).All(p => p.First.Seconds <= p.Second.Seconds));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DcAndNyquistAreNotDoubledAndRawStatisticsAreNeverDetrended(bool removeMean)
    {
        var reader = new SignalFixture.Reader(Enumerable.Range(0, 2048).Select(i => 2d + (i % 2 == 0 ? 3 : -3)).ToArray());
        var r = await new SignalAnalyzer().AnalyzeAsync(reader, new(0, 0, 2048, 1024, 0, SignalWindow.Rectangular, removeMean));
        Assert.Equal(removeMean ? 0 : 2, r.Spectrum[0].FftPeakAmplitude, 10);
        Assert.Equal(3, r.Spectrum[^1].FftPeakAmplitude, 10);
        Assert.Equal(removeMean ? 9 : 13, r.Spectrum.Sum(p => p.PowerDensity) * 4, 10);
        Assert.Equal(2, r.Statistics.Mean, 10); Assert.Equal(Math.Sqrt(13), r.Statistics.Rms, 10);
        Assert.Equal(3, r.Statistics.StandardDeviation, 10);
    }

    [Fact]
    public async Task FirstSegmentFftIsDistinctFromWholeIntervalWelchAverage()
    {
        var values = Enumerable.Range(0, 8192).Select(i => (i < 4096 ? 1 : 3) * Math.Sin(2 * Math.PI * 128 * i / 4096)).ToArray();
        var r = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), new(0, 0, 8192, 4096, 0, SignalWindow.Rectangular, false));
        Assert.Equal(1, r.Spectrum[128].FftPeakAmplitude, 10);
        Assert.Equal(2.5, r.Spectrum[128].PowerSpectrum, 10);
        Assert.Equal(2, r.AverageCount);
    }

    [Fact]
    public async Task SelectionExcludesOutsideSamplesAndRetainsAbsoluteTimeAndExtrema()
    {
        var values = new double[12000]; values[0] = 999; values[11000] = -999; values[4001] = -5; values[4002] = 8;
        var r = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), new(1, 3000, 5000, 1024, 50, SignalWindow.Hann, true));
        Assert.Equal(-5, r.Statistics.Minimum); Assert.Equal(8, r.Statistics.Maximum);
        Assert.Contains(r.Waveform, p => p.Value == -5 && p.Seconds == 4001d / 4096);
        Assert.Contains(r.Waveform, p => p.Value == 8 && p.Seconds == 4002d / 4096);
        Assert.All(r.Waveform, p => Assert.InRange(p.Seconds, 3000d / 4096, 7999d / 4096));
    }

    [Fact]
    public async Task CancellationAndInvalidBandsDoNotProduceAResult()
    {
        var reader = new SignalFixture.Reader(new double[4096]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SignalAnalyzer().AnalyzeAsync(reader, new(0, 0, 4096, 1024, 50, SignalWindow.Hann, true), new(true)));
        foreach (var o in new[] { new SignalAnalysisOptions(0, 4000, 1024, 1024, 50, SignalWindow.Hann, true), new(0, 0, 4096, 1000, 50, SignalWindow.Hann, true), new(0, 0, 4096, 1024, 33, SignalWindow.Hann, true) })
            await Assert.ThrowsAsync<ArgumentException>(() => new SignalAnalyzer().AnalyzeAsync(reader, o));
    }
}
