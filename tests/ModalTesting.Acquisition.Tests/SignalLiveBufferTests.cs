using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.TestSupport;

namespace ModalTesting.Acquisition.Tests;

public sealed class SignalLiveBufferTests
{
    [Theory]
    [InlineData(1000)] [InlineData(4096)] [InlineData(102400)]
    public void PreviewRemainsBoundedAndKeepsOriginalSamplesAtBothEnds(double rate)
    {
        var buffer = new SignalLiveBuffer(rate);
        for (var i = 0; i < 300; i++) buffer.Append(SignalFixture.Block(i * 4096L, 4096));
        var preview = buffer.Snapshot(); var end = 300 * 4096L;
        Assert.Equal((int)(rate * 5), buffer.Capacity); Assert.Equal(buffer.Capacity, buffer.Count);
        Assert.Equal(end - buffer.Capacity, preview.Channel1[0].Sample); Assert.Equal(end - 1, preview.Channel1[^1].Sample);
        Assert.InRange(preview.Channel1.Count, 1, 3002); Assert.InRange(preview.Channel2.Count, 1, 3002);
        Assert.All(preview.Channel1, p => Assert.Equal(p.Sample, p.Volts));
        Assert.All(preview.Channel2, p => Assert.Equal(-p.Sample, p.Volts));
        Assert.True(preview.Channel1.Zip(preview.Channel1.Skip(1)).All(p => p.First.Sample < p.Second.Sample));
    }
    [Fact]
    public void DecimationPreservesSingleSampleSpikesInEachChannelAndSnapshotIsImmutable()
    {
        var buffer = new SignalLiveBuffer(4096);
        buffer.Append(new RawVoltageBlock(0, Enumerable.Range(0, 4096).Select(i => new RawVoltageSample(i == 501 ? 9 : i == 502 ? -8 : 0, i == 503 ? -7 : 0))));
        var snapshot = buffer.Snapshot();
        Assert.Contains(snapshot.Channel1, p => p.Sample == 501 && p.Volts == 9);
        Assert.Contains(snapshot.Channel1, p => p.Sample == 502 && p.Volts == -8);
        Assert.Contains(snapshot.Channel2, p => p.Sample == 503 && p.Volts == -7);
        for (var i = 1; i < 10; i++) buffer.Append(SignalFixture.Block(i * 4096, 4096));
        Assert.Equal(0, snapshot.Channel1[0].Sample); Assert.DoesNotContain(buffer.Snapshot().Channel1, p => p.Sample == 501);
        Assert.Throws<InvalidDataException>(() => buffer.Append(SignalFixture.Block(0)));
    }
}
