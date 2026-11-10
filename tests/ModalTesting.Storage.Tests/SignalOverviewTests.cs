using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class SignalOverviewTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-uniform-overview-").FullName;
    private const int Count = 262145;
    private static double Value(int sample) => sample == 13 ? 9 : sample == Count-14 ? -8 : sample % 2 == 0 ? 1 : -1;
    private async Task<string> Write(string name, int blockSize, bool finish)
    {
        var path = Path.Combine(directory, name);
        await using var writer = await SignalFileWriter.CreateAsync(path, SignalFixture.Header());
        for (var start = 0; start < Count; start += blockSize)
            await writer.AppendAsync(new(start, Enumerable.Range(start, Math.Min(blockSize, Count-start)).Select(i => new RawVoltageSample(Value(i), -Value(i)))));
        if (finish) await writer.CompleteAsync(new(Count, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        return path;
    }
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task OverviewIsIndependentOfAcquisitionBlockSizesAndKeepsPeaksAcrossTheWholeRecord(bool finish)
    {
        using var small = await SignalFileReader.OpenAsync(await Write("small.mtsignal", 31, finish));
        using var large = await SignalFileReader.OpenAsync(await Write("large.mtsignal", 4096, finish));
        Assert.Equal(Count, small.SampleCount); Assert.Equal(Count, large.SampleCount);
        for (var c = 0; c < 2; c++)
        {
            var points = small.Overview(c);
            Assert.Equal(points, large.Overview(c));
            Assert.InRange(points.Count, 1024, 4096);
            Assert.True(points.Zip(points.Skip(1)).All(p => p.First.Seconds < p.Second.Seconds));
            var quarters = Enumerable.Range(0, 4).Select(q => points.Count(p => p.Seconds >= q*small.DurationSeconds/4 && p.Seconds < (q+1)*small.DurationSeconds/4)).ToArray();
            Assert.InRange(quarters.Max()-quarters.Min(), 0, 3);
            Assert.Contains(points, p => p.Value == (c == 0 ? 9 : -9));
            Assert.Contains(points, p => p.Value == (c == 0 ? -8 : 8));
            var raw = await small.ReadChannelAsync(c, 0, Count);
            Assert.Equal(Enumerable.Range(0, Count).Select(i => c == 0 ? Value(i) : -Value(i)), raw);
        }
    }
    public void Dispose() => Directory.Delete(directory, true);
}
