using System.Runtime.CompilerServices;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Acquisition.Tests;

public sealed class ContinuousSignalRecorderTests
{
    [Fact]
    public async Task LowSpaceStopsIntakeDrainsAcceptedBlocksAndPersistsTheReason()
    {
        var source = new Source(8) { WaitAfterBlocks = true }; var sink = new Sink { OnAppend = () => source.BlocksEmitted.Task };
        var reports = new List<SignalCaptureProgress>();
        var result = await new ContinuousSignalRecorder(TimeSpan.Zero).RecordAsync(source, sink,
            new InlineProgress(reports.Add), monitor: new LowSpaceMonitor()).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(SignalCompletion.Interrupted, result.Completion); Assert.Contains("low space", result.Message);
        Assert.Equal(8192, result.SampleCount); Assert.Equal(1, source.Disposed);
        Assert.Equal(result.Message, sink.Footer!.Message); Assert.Equal(result.SampleCount, sink.Footer.SampleCount);
        Assert.Contains(reports, p => p.Phase == SignalCapturePhase.Finalizing && p.Message.Contains("low space"));
        var last = reports[^1]; Assert.Equal(0, last.Preview!.Channel1[0].Sample); Assert.Equal(8191, last.Preview.Channel1[^1].Sample);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => i * 1024L), sink.Starts);
    }
    [Fact]
    public async Task FinalizingIsReportedBeforeFooterFailureAndNeverClaimsSuccess()
    {
        var source = new Source(2); var reports = new List<SignalCaptureProgress>();
        var sink = new Sink { OnComplete = () =>
        {
            Assert.Equal(SignalCapturePhase.Finalizing, reports[^1].Phase);
            throw new IOException("footer failed");
        } };
        var result = await new ContinuousSignalRecorder().RecordAsync(source, sink, new InlineProgress(reports.Add));
        Assert.Equal(SignalCompletion.Interrupted, result.Completion); Assert.Contains("footer failed", result.Message);
        Assert.Equal(2048, result.SampleCount);
    }
    private sealed class LowSpaceMonitor : ISignalCaptureMonitor
    {
        public SignalStorageStatus Check(long count, double rate) => new(count * 16, 100, 0,
            count >= 2048 ? SignalStorageHealth.Stop : SignalStorageHealth.Normal, "low space");
    }
    private sealed class InlineProgress(Action<SignalCaptureProgress> report) : IProgress<SignalCaptureProgress>
    { public void Report(SignalCaptureProgress value) => report(value); }

    [Fact]
    public async Task FooterFailureDoesNotEraseTheEarlierLowSpaceReason()
    {
        var source = new Source(8) { WaitAfterBlocks = true };
        var sink = new Sink { OnAppend = () => source.BlocksEmitted.Task, OnComplete = () => throw new IOException("footer failed") };
        var result = await new ContinuousSignalRecorder(TimeSpan.Zero).RecordAsync(source, sink, monitor: new LowSpaceMonitor());
        Assert.Equal(SignalCompletion.Interrupted, result.Completion);
        Assert.Contains("low space", result.Message); Assert.Contains("footer failed", result.Message); Assert.Null(sink.Footer);
    }
    [Fact]
    public async Task ManualStopDrainsAlreadyAcceptedBlocksBeforeWritingTheFooter()
    {
        using var cancel = new CancellationTokenSource();
        var source = new Source(8) { WaitAfterBlocks = true };
        var sink = new Sink { OnAppend = async () => { await source.BlocksEmitted.Task; cancel.Cancel(); } };
        var r = await new ContinuousSignalRecorder().RecordAsync(source, sink, stop: cancel.Token).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(SignalCompletion.Stopped, r.Completion); Assert.Equal(8192, r.SampleCount);
        Assert.Equal(r.SampleCount, sink.Footer!.SampleCount); Assert.Equal(1, source.Disposed);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => i * 1024L), sink.Starts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadOrCleanupFailureSavesTheVerifiedPrefixWithInterruptedStatus(bool cleanup)
    {
        var source = new Source(3) { ReadFailure = !cleanup, CleanupFailure = cleanup }; var sink = new Sink();
        var r = await new ContinuousSignalRecorder().RecordAsync(source, sink);
        Assert.Equal(SignalCompletion.Interrupted, r.Completion); Assert.Equal(3072, r.SampleCount);
        Assert.Contains(cleanup ? "cleanup" : "disconnected", sink.Footer!.Message); Assert.Equal(1, source.Disposed);
    }

    [Fact]
    public async Task DiscontinuousSourceStopsBeforeAppendingTheGap()
    {
        var sink = new Sink(); var source = new Source(3) { Gap = true };
        var r = await new ContinuousSignalRecorder().RecordAsync(source, sink);
        Assert.Equal(1024, r.SampleCount); Assert.Equal(SignalCompletion.Interrupted, r.Completion); Assert.Single(sink.Starts);
    }

    [Fact]
    public async Task DiskFailureStopsTheReaderAndDoesNotWriteASuccessFooter()
    {
        var source = new Source(8) { WaitAfterBlocks = true }; var sink = new Sink { FailAt = 2 };
        var r = await new ContinuousSignalRecorder().RecordAsync(source, sink).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(SignalCompletion.Interrupted, r.Completion); Assert.Equal(1024, r.SampleCount);
        Assert.Null(sink.Footer); Assert.Equal(1, source.Disposed); Assert.Contains("disk", r.Message);
    }

    [Fact]
    public async Task SlowDiskExhaustsFiniteQueueAndReportsAnExplicitInterruption()
    {
        var source = new Source(1000); var sink = new Sink { OnAppend = () => source.Finished.Task };
        var r = await new ContinuousSignalRecorder().RecordAsync(source, sink).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(SignalCompletion.Interrupted, r.Completion); Assert.Contains("缓冲已满", r.Message);
        Assert.InRange(sink.Starts.Count, 1, 33); Assert.Equal(sink.Starts.Count * 1024, r.SampleCount);
        Assert.Equal(SignalCompletion.Interrupted, sink.Footer!.Completion); Assert.Equal(1, source.Disposed);
    }

    [Fact]
    public async Task FiniteSourceEndsNormallyWithoutPretendingToBeManualStop()
    {
        var source = new Source(3); var sink = new Sink();
        var r = await new ContinuousSignalRecorder().RecordAsync(source, sink);
        Assert.Equal(SignalCompletion.SourceEnded, r.Completion); Assert.Equal(3072, r.SampleCount);
        Assert.Equal(SignalCompletion.SourceEnded, sink.Footer!.Completion);
    }

    [Fact]
    public async Task DemoSourceDeclaresSimulationAndHasTheExpectedAnalyticalSamples()
    {
        using var source = new DemoSignalSource(4096, false, 4096);
        var values = new List<RawVoltageSample>();
        await foreach (var b in source.ReadAsync()) { Assert.Equal(values.Count, b.StartSample); values.AddRange(b.Samples); }
        Assert.Equal(4096, values.Count); Assert.Equal(SignalOrigin.Simulation, source.Header.Origin);
        Assert.Equal(.25, values[0].Channel1Volts, 12); Assert.Equal(.6 / Math.Sqrt(2), values[0].Channel2Volts, 12);
    }

    private sealed class Source(int blocks) : ISignalSource
    {
        public SignalHeader Header { get; } = SignalFixture.Header();
        public bool WaitAfterBlocks, ReadFailure, CleanupFailure, Gap;
        public int Disposed;
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource BlocksEmitted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken token = default)
        {
            for (var i = 0; i < blocks; i++) yield return SignalFixture.Block(i * 1024 + (Gap && i == 1 ? 1 : 0));
            BlocksEmitted.TrySetResult();
            if (ReadFailure) throw new IOException("device disconnected");
            if (WaitAfterBlocks) await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }
        public void Dispose() { Disposed++; Finished.TrySetResult(); if (CleanupFailure) throw new IOException("cleanup failed"); }
    }
    private sealed class Sink : ISignalSink
    {
        public Func<Task>? OnAppend; public Action? OnComplete; public int FailAt;
        public List<long> Starts { get; } = [];
        public SignalFooter? Footer;
        public async Task AppendAsync(RawVoltageBlock b)
        {
            if (Starts.Count + 1 == FailAt) throw new IOException("disk full");
            if (OnAppend is not null) await OnAppend(); Starts.Add(b.StartSample);
        }
        public Task CompleteAsync(SignalFooter footer) { OnComplete?.Invoke(); Footer = footer; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
