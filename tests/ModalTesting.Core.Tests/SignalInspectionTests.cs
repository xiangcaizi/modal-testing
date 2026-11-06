using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;

public sealed class SignalInspectionTests
{
    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(50, 5, 0)]
    [InlineData(75, 9, 0)]
    public void PreviewUsesActualRateAndTheSameSegmentCoverage(int overlap, long averages, long tail)
    {
        var plan = SignalAnalysisPreview.Create(new(0, 100, 3072, 1024, overlap, SignalWindow.Hann, true), 4096.25, 8192);
        Assert.Equal(100 / 4096.25, plan.StartSeconds); Assert.Equal(3172 / 4096.25, plan.EndSeconds);
        Assert.Equal(4096.25 / 1024, plan.FrequencySpacingHz); Assert.Equal(1024 / 4096.25, plan.SegmentSeconds);
        Assert.Equal(averages, plan.AverageCount); Assert.Equal(tail, plan.UnusedTailSamples);
    }
    [Fact]
    public void PreviewExposesUnusedTailAndRejectsTooShortSelections()
    {
        var options = new SignalAnalysisOptions(0, 0, 3093, 1024, 50, SignalWindow.Hann, true);
        Assert.Equal(21, SignalAnalysisPreview.Create(options, 4096, 4000).UnusedTailSamples);
        Assert.Throws<ArgumentException>(() => SignalAnalysisPreview.Create(options with { SampleCount = 100 }, 4096, 4000));
    }
    [Fact]
    public void SelectionSnapsToSamplesAtFractionalRateAndFullEndIsPreserved()
    {
        var range = SignalSampleRange.FromSeconds(10.2 / 4096.25, 40.9 / 4096.25, 4096.25, 100);
        Assert.Equal(10, range.Start); Assert.Equal(31, range.Count);
        Assert.Equal(100, SignalSampleRange.FromSeconds(0, 100 / 4096.25, 4096.25, 100).End);
    }
    [Theory]
    [InlineData(double.NaN, 1)] [InlineData(0, double.PositiveInfinity)] [InlineData(-1, 1)]
    [InlineData(1, 0)] [InlineData(0, 3)] [InlineData(0, .00001)]
    public void InvalidOrSubSampleSelectionsAreRejected(double start, double end) =>
        Assert.Throws<ArgumentException>(() => SignalSampleRange.FromSeconds(start, end, 4096, 8192));
}
