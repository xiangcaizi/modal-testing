using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class SignalInspectionTests
{
    [Fact]
    public async Task ZoomedWaveformShowsEveryOriginalSampleWithAbsoluteTimeAndScale()
    {
        var values = Enumerable.Range(0, 8000).Select(i => Math.Sin(i * .37)).ToArray();
        var result = await new SignalWaveformReader().ReadAsync(new SignalFixture.Reader(values, 4096.25), 1, 2301, 72, 100, 98.0665);
        Assert.True(result.IsRaw); Assert.Equal(72, result.Points.Count);
        for (var i = 0; i < 72; i++)
        {
            Assert.Equal((2301 + i) / 4096.25, result.Points[i].Seconds);
            Assert.Equal(values[2301 + i] * 98.0665, result.Points[i].Value);
        }
    }
    [Fact]
    public async Task OverviewRetainsNarrowPositiveAndNegativeSpikesAcrossReadBoundaries()
    {
        var values = new double[210000]; values[65535] = 7; values[65536] = -9; values[209999] = 4;
        var reader = new SignalFixture.Reader(values);
        var result = await new SignalWaveformReader().ReadAsync(reader, 0, 0, values.Length, 800);
        Assert.False(result.IsRaw); Assert.InRange(result.Points.Count, 1, 800); Assert.InRange(reader.LargestRead, 1, 65536);
        Assert.Contains(new SignalTimePoint(65535d / 4096, 7), result.Points); Assert.Contains(new SignalTimePoint(16, -9), result.Points);
        Assert.Contains(new SignalTimePoint(209999d / 4096, 4), result.Points);
        Assert.True(result.Points.Zip(result.Points.Skip(1)).All(p => p.First.Seconds < p.Second.Seconds));
    }
    [Theory]
    [InlineData(0, 0)] [InlineData(-1, 16)] [InlineData(0, 10001)]
    public async Task InvalidDisplayRangesAreRejected(long start, long count) =>
        await Assert.ThrowsAsync<ArgumentException>(() => new SignalWaveformReader().ReadAsync(new SignalFixture.Reader(new double[10000]), 0, start, count, 100));
    [Fact]
    public async Task WaveformHonorsCancellationBeforeRead()
    {
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        var reader = new SignalFixture.Reader(new double[10000]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SignalWaveformReader().ReadAsync(reader, 0, 0, 10000, 100, token: cancel.Token));
        Assert.Equal(0, reader.LargestRead);
    }
    [Fact]
    public async Task AnalysisReportsMonotonicProgressAndPreviewMatchesTheComputedCoverage()
    {
        var values = Enumerable.Range(0, 131097).Select(i => Math.Sin(i * .25)).ToArray();
        var reports = new List<SignalOperationProgress>(); var options = new SignalAnalysisOptions(0, 10, 131080, 1024, 75, SignalWindow.Hann, true);
        var result = await new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(values), options, progress: new InlineProgress(reports.Add));
        var preview = SignalAnalysisPreview.Create(options, 4096, values.Length);
        Assert.Equal(preview.AverageCount, result.AverageCount); Assert.Equal(preview.UnusedTailSamples, result.UnusedTailSamples);
        Assert.Equal(0, reports[0].Percent); Assert.Equal(100, reports[^1].Percent);
        Assert.True(reports.Zip(reports.Skip(1)).All(p => p.First.Completed <= p.Second.Completed));
    }
    [Fact]
    public async Task AnalysisCancellationDuringProgressDoesNotReturnAResult()
    {
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SignalAnalyzer().AnalyzeAsync(new SignalFixture.Reader(new double[2048]),
            new(0, 0, 2048, 1024, 50, SignalWindow.Hann, true), cancel.Token, new InlineProgress(_ => cancel.Cancel())));
    }
    private sealed class InlineProgress(Action<SignalOperationProgress> action) : IProgress<SignalOperationProgress>
    { public void Report(SignalOperationProgress value) => action(value); }
}
