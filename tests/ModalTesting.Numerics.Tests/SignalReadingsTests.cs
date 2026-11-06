using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SignalReadingsTests
{
    [Fact]
    public async Task QualityIncludesFullSelectionAndTailUsingRawVoltageDespiteCalibration()
    {
        var values = new double[2000]; values[0] = 999; values[1999] = -999;
        values[101] = 9.8; values[102] = -9.799; values[103] = 10; values[104] = -10; values[1099] = 11;
        var options = new SignalAnalysisOptions(0, 100, 1000, 256, 0, SignalWindow.Hann, true);
        var plain = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), options);
        var calibrated = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), options with
        { Calibrations = new(new(SignalSensorKind.Force, 10, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton), SignalCalibration.Voltage) });
        var quality = plain.Quality!; Assert.Equal(quality, calibrated.Quality);
        Assert.Equal(1000, quality.Count); Assert.Equal(4, quality.NearLimitCount); Assert.Equal(3, quality.OverloadCount);
        Assert.Equal(103, quality.FirstOverloadSample); Assert.Equal(1099, quality.LastOverloadSample); Assert.Equal(1099, quality.PeakSample);
        Assert.Equal(11, quality.AbsolutePeakVolts); Assert.Equal(110, quality.RangeUsagePercent, 10);
        Assert.Equal(232, plain.UnusedTailSamples); Assert.Equal(1100, calibrated.Statistics.Maximum, 10);
        var selected = values.Skip(100).Take(1000).ToArray();
        Assert.Equal(selected.Average(), quality.MeanVolts, 12);
        Assert.Equal(Math.Sqrt(selected.Average(x => Math.Pow(x - selected.Average(), 2))), quality.AcRmsVolts, 12);
    }

    [Theory]
    [InlineData(0)] [InlineData(3)] [InlineData(-10)]
    public async Task ConstantAndZeroSignalsRemainAnalyzableWithoutInferringDisconnectedSensors(double voltage)
    {
        var result = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(Enumerable.Repeat(voltage, 1024).ToArray()), new(0, 0, 1024, 1024, 50, SignalWindow.Hann, true));
        Assert.True(result.Quality!.IsConstant); Assert.False(result.Quality.HasDominantOffset); Assert.Equal(0, result.Quality.AcRmsVolts);
        Assert.Empty(SignalReadings.FindPeaks(result.Spectrum, 0, 0, 2048));
        Assert.Equal(voltage == -10 ? 1024 : 0, result.Quality.OverloadCount);
    }

    [Theory]
    [InlineData(0, false)] [InlineData(2, true)]
    public async Task OffsetHeuristicUsesUnwindowedRawSamplesEvenWithMeanRemoval(double offset, bool expected)
    {
        var values = Enumerable.Range(0, 4096).Select(i => offset + Math.Sin(2 * Math.PI * 128 * i / 4096)).ToArray();
        var result = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), new(0, 0, 4096, 4096, 50, SignalWindow.Hann, true));
        Assert.Equal(expected, result.Quality!.HasDominantOffset); Assert.Equal(offset, result.Quality.MeanVolts, 10);
        Assert.Equal(Math.Sqrt(.5), result.Quality.AcRmsVolts, 10);
    }

    [Theory]
    [InlineData(0, 1)] [InlineData(1, .5)] [InlineData(2, 1d / 3)]
    public async Task AnalyticalTonesProduceActualGridPeaksForEverySpectrumKind(int curve, double expected)
    {
        var values = Enumerable.Range(0, 8192).Select(i => .25 + Math.Sin(2 * Math.PI * 128 * i / 4096) + .4 * Math.Sin(2 * Math.PI * 320 * i / 4096)).ToArray();
        var result = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), new(0, 0, 8192, 4096, 50, SignalWindow.Hann, true));
        var peaks = SignalReadings.FindPeaks(result.Spectrum, curve, 0, 2048);
        Assert.Equal(new double[] { 128, 320 }, peaks.Select(p => p.FrequencyHz)); Assert.Equal(expected, peaks[0].Value, 10);
        Assert.Equal(320, Assert.Single(SignalReadings.FindPeaks(result.Spectrum, curve, 200, 400)).FrequencyHz);
        Assert.Empty(SignalReadings.FindPeaks(result.Spectrum, curve, 128.1, 128.2));
        var snapped = SignalReadings.FrequencyAt(result, curve, 127.6); Assert.Equal(128, snapped.Bin); Assert.Equal(expected, snapped.Value, 10);
        Assert.Equal(2048, SignalReadings.FrequencyAt(result, curve, 2048).Bin);
    }

    [Fact]
    public void PeakSearchRejectsRangeEdgesAsArtificialPeaksAndHandlesFlatTopsDeterministically()
    {
        double[] values = [100, 0, 5, 5, 5, 0, 3, 2, 1, 0, 90];
        var spectrum = values.Select((v, i) => new SignalSpectrumPoint(i, v, v, v)).ToArray();
        Assert.Equal(new[] { 3, 6 }, SignalReadings.FindPeaks(spectrum, 0, 0, 10).Select(p => p.Bin));
        Assert.Empty(SignalReadings.FindPeaks(spectrum, 0, 7, 9));
        foreach (var bounds in new[] { (double.NaN, 10d), (-1d, 10d), (5d, 5d), (0d, 11d) })
            Assert.Throws<ArgumentException>(() => SignalReadings.FindPeaks(spectrum, 0, bounds.Item1, bounds.Item2));
        var many = Enumerable.Range(0, 101).Select(i => new SignalSpectrumPoint(i, i % 2, i % 2, i % 2)).ToArray();
        Assert.Equal(Enumerable.Range(0, 10).Select(i => i * 2 + 1), SignalReadings.FindPeaks(many, 0, 0, 100).Select(p => p.Bin));
    }
}
