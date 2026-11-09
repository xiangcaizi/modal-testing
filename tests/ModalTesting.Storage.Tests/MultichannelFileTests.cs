using System.Buffers.Binary;
using System.Text;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Storage.Tests;

public sealed class MultichannelFileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("multi-signal-").FullName;
    public void Dispose() => Directory.Delete(directory, true);
    private async Task<string> Write(int channels)
    {
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "multi fixture", "TEST", 4096, 4096,
            Enumerable.Range(0, channels).Select(c => new SignalChannel($"C{c}", $"test/{c}", "V", "DC", 10, 0)).ToArray()).WithSetup(SignalSetup.VoltageChannels(channels));
        var path = Path.Combine(directory, "record.mtsignal"); await using var writer = await SignalFileWriter.CreateAsync(path, header);
        for (var block = 0; block < 260; block++)
            await writer.AppendAsync(new(block * 17L, channels, Enumerable.Range(0, 17 * channels).Select(i => (block * 17 + i / channels) * .001 + (i % channels) * .1)));
        await writer.CompleteAsync(new(4420, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "")); return path;
    }
    [Theory] [InlineData(1)] [InlineData(4)] [InlineData(16)] [InlineData(64)]
    public async Task SparseReadsOverviewAndRawValuesKeepAllChannelsAligned(int channels)
    {
        var path = await Write(channels); Assert.Equal("MTSIG003", Encoding.ASCII.GetString((await File.ReadAllBytesAsync(path))[..8]));
        using var reader = await SignalFileReader.OpenAsync(path);
        Assert.Equal(channels, reader.Header.Channels.Count); Assert.Equal(4420, reader.SampleCount);
        for (var c = 0; c < channels; c++)
        {
            Assert.Equal(Enumerable.Range(4339, 71).Select(i => i * .001 + c * .1), await reader.ReadChannelAsync(c, 4339, 71));
            Assert.Equal(c * .1, reader.Overview(c).First().Value); Assert.Equal(4.419 + c * .1, reader.Overview(c).Last().Value, 12);
        }
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadChannelAsync(channels, 0, 1));
    }
    [Theory] [InlineData("payload")] [InlineData("old-signature")]
    public async Task DamagedMultichannelDataAndDowngradedMagicAreRejected(string defect)
    {
        var path = await Write(4); var bytes = await File.ReadAllBytesAsync(path);
        if (defect == "old-signature") bytes[7] = (byte)'2';
        else bytes[12 + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8)) + 32 + 48 + 9] ^= 1;
        await File.WriteAllBytesAsync(path, bytes); await Assert.ThrowsAsync<FormatException>(() => SignalFileReader.OpenAsync(path));
    }
    [Fact]
    public async Task PartialFourChannelTailRecoversOnlyCompleteFrames()
    {
        var path = await Write(4); var bytes = await File.ReadAllBytesAsync(path);
        var dataStart = 12 + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8)) + 32;
        await File.WriteAllBytesAsync(path, bytes[..(dataStart + 259 * (48 + 17 * 4 * 8) + 60)]);
        using var reader = await SignalFileReader.OpenAsync(path);
        Assert.Equal(259 * 17, reader.SampleCount); Assert.Equal(SignalCompletion.Interrupted, reader.Footer.Completion);
    }
}
