using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class SignalStorageMonitorTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "signal-space-" + Guid.NewGuid().ToString("N"));
    public SignalStorageMonitorTests() => Directory.CreateDirectory(directory);
    private string Target => Path.Combine(directory, "record.mtsignal");

    [Theory]
    [InlineData(256, SignalStorageHealth.Stop)]
    [InlineData(257, SignalStorageHealth.Warning)]
    [InlineData(512, SignalStorageHealth.Warning)]
    [InlineData(2048, SignalStorageHealth.Normal)]
    public void CapacityBoundariesAccountForReservedSpace(long mib, SignalStorageHealth health)
    {
        var status = new SignalStorageMonitor(directory, () => 100000, new Probe(_ => mib * 1048576)).Check(4096, 4096);
        Assert.Equal(health, status.Health); Assert.Equal(100000, status.FileBytes);
        Assert.Equal((mib - 256) * 1048576 / 100000d, status.RemainingSeconds!.Value, 8);
    }
    [Fact]
    public void RemainingTimeUsesActualRateAndWarnsBeforeTenMinutes()
    {
        var monitor = new SignalStorageMonitor(directory, () => 1638400, new Probe(_ => 1024L * 1048576));
        Assert.Equal(SignalStorageHealth.Warning, monitor.Check(102400, 102400).Health);
        Assert.Equal(SignalStorageHealth.Normal, monitor.Check(102400, 4096).Health);
    }
    [Fact]
    public void UnknownSpaceIsAnExplicitStopInsteadOfAFabricatedEstimate()
    {
        var status = new SignalStorageMonitor(directory, () => 123, new Probe(_ => throw new IOException("probe unavailable"))).Check(0, 4096);
        Assert.Equal(SignalStorageHealth.Stop, status.Health); Assert.Null(status.AvailableBytes); Assert.Null(status.RemainingSeconds);
        Assert.Contains("probe unavailable", status.Message); Assert.Equal(123, status.FileBytes);
    }
    [Fact]
    public void PreflightWritesOnlyATemporaryProbeAndPreservesExistingRecording()
    {
        string? queried = null;
        var probe = new Probe(path => { queried = path; return 10L * 1024 * 1048576; });
        SignalStorageMonitor.CheckDestination(Target, 4096, probe);
        Assert.Equal(directory, queried); Assert.Empty(Directory.GetFileSystemEntries(directory));
        File.WriteAllText(Target, "original");
        Assert.Throws<IOException>(() => SignalStorageMonitor.CheckDestination(Target, 4096, probe));
        Assert.Equal("original", File.ReadAllText(Target));
    }
    [Fact]
    public void LowOrUnknownSpaceDoesNotCreateARecording()
    {
        Assert.Throws<IOException>(() => SignalStorageMonitor.CheckDestination(Target, 4096, new Probe(_ => SignalStorageMonitor.ReserveBytes)));
        Assert.Throws<IOException>(() => SignalStorageMonitor.CheckDestination(Target, 4096, new Probe(_ => throw new UnauthorizedAccessException())));
        Assert.Empty(Directory.GetFileSystemEntries(directory));
    }
    [Fact]
    public void WindowsProbeReadsTheChosenDirectoryAndRejectsMissingLocations()
    {
        var probe = new WindowsSignalSpaceProbe(); Assert.True(probe.AvailableBytes(directory) > 0);
        Assert.Throws<IOException>(() => probe.AvailableBytes(Path.Combine(directory, "missing")));
    }
    [Fact]
    public async Task ReportedFileBytesIncludeTheHeaderBlocksAndFooter()
    {
        long before, after;
        await using (var writer = await SignalFileWriter.CreateAsync(Target, SignalFixture.Header()))
        {
            before = writer.BytesWritten; Assert.True(before > 44);
            await writer.AppendAsync(SignalFixture.Block(0));
            Assert.Equal(before + 48 + 1024 * 16, writer.BytesWritten);
            await writer.CompleteAsync(new(1024, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "")); after = writer.BytesWritten;
            Assert.True(after > before + 48 + 1024 * 16);
        }
        Assert.Equal(new FileInfo(Target).Length, after);
    }
    private sealed class Probe(Func<string, long> read) : ISignalSpaceProbe { public long AvailableBytes(string path) => read(path); }
    public void Dispose() => Directory.Delete(directory, true);
}
