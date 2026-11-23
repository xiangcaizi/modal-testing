using System.Diagnostics;
using System.Threading.Channels;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Acquisition.Signals;

public sealed class ContinuousSignalRecorder
{
    private readonly TimeSpan monitorInterval;
    public ContinuousSignalRecorder(TimeSpan? monitorInterval = null)
    {
        this.monitorInterval = monitorInterval ?? TimeSpan.FromSeconds(1);
        if (this.monitorInterval < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(monitorInterval));
    }
    // The reader never waits for UI or a slow disk. Exhausting the finite queue is an explicit failure.
    public async Task<SignalCaptureOutcome> RecordAsync(ISignalSource source, ISignalSink sink,
        IProgress<SignalCaptureProgress>? progress = null, CancellationToken stop = default, ISignalCaptureMonitor? monitor = null)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(sink);
        using var cancelRead = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var queue = Channel.CreateBounded<RawVoltageBlock>(new BoundedChannelOptions(32) { SingleReader = true, SingleWriter = true });
        var rate = source.Header.ActualRateHz;
        var preview = progress is null ? null : new SignalLiveBuffer(rate, source.Header.Channels.Count);
        Exception? readError = null, writeError = null;
        var producer = Task.Run(async () =>
        {
            long expected = 0;
            try
            {
                cancelRead.Token.ThrowIfCancellationRequested();
                await foreach (var block in source.ReadAsync(cancelRead.Token).ConfigureAwait(false))
                {
                    cancelRead.Token.ThrowIfCancellationRequested();
                    if (block.StartSample != expected || block.ChannelCount != source.Header.Channels.Count) throw new InvalidDataException("采样块不连续或通道数变化，已终止录制；已有完整数据保留。");
                    if (!queue.Writer.TryWrite(block)) throw new IOException("磁盘保存速度不足，记录缓冲已满；已停止，未静默丢弃样本。");
                    expected = checked(expected + block.SampleCount);
                }
            }
            catch (OperationCanceledException) when (cancelRead.IsCancellationRequested) { }
            catch (Exception error) { readError = error; }
            finally
            {
                try { source.Dispose(); }
                catch (Exception error) { readError = readError is null ? error : new AggregateException(readError, error); }
                queue.Writer.TryComplete();
            }
        });
        long written = 0;
        var clock = Stopwatch.StartNew();
        var monitorClock = Stopwatch.StartNew();
        SignalStorageStatus? storage = null;
        string? safetyStop = null;
        var phase = SignalCapturePhase.Recording;
        RawVoltageBlock? latest = null;
        void Report() => progress?.Report(new(written, rate, latest, preview?.Snapshot(), storage, phase, safetyStop ?? "", source.IepeDiagnostics));
        void CheckSpace()
        {
            if (monitor is null) return;
            storage = monitor.Check(written, rate); monitorClock.Restart();
            if (storage.Health == SignalStorageHealth.Stop && safetyStop is null)
            {
                safetyStop = storage.Message;
                phase = SignalCapturePhase.Finalizing; cancelRead.Cancel(); Report();
            }
        }
        try
        {
            CheckSpace();
            await foreach (var block in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                if (monitorClock.Elapsed >= monitorInterval) CheckSpace();
                await sink.AppendAsync(block).ConfigureAwait(false);
                written = checked(written + block.SampleCount); latest = block;
                preview?.Append(block);
                if (cancelRead.IsCancellationRequested && phase != SignalCapturePhase.Finalizing)
                { phase = SignalCapturePhase.Finalizing; Report(); }
                if (clock.ElapsedMilliseconds >= 200)
                {
                    Report(); clock.Restart();
                }
            }
        }
        catch (Exception error) { writeError = error; cancelRead.Cancel(); }
        await producer.ConfigureAwait(false);
        var failure = writeError ?? readError;
        var completion = failure is not null || safetyStop is not null ? SignalCompletion.Interrupted : stop.IsCancellationRequested ? SignalCompletion.Stopped : SignalCompletion.SourceEnded;
        var message = failure is AggregateException aggregate ? string.Join("；", aggregate.Flatten().InnerExceptions.Select(e => e.Message)) : failure?.Message ?? "";
        if (safetyStop is not null) message = safetyStop + (message.Length > 0 ? "；" + message : "");
        if (message.Length > 4096) message = message[..4096];
        phase = SignalCapturePhase.Finalizing; Report();
        if (writeError is null)
        {
            try { await sink.CompleteAsync(new(written, DateTimeOffset.UtcNow, completion, message)).ConfigureAwait(false); }
            catch (Exception error)
            {
                completion = SignalCompletion.Interrupted;
                message += (message.Length > 0 ? "；" : "") + "结束记录失败：" + error.Message;
                if (message.Length > 4096) message = message[..4096];
            }
        }
        // Refresh the final file byte count after the footer, but never change an already settled completion status.
        if (monitor is not null)
        {
            try { storage = monitor.Check(written, rate); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Final file status remains authoritative. */ }
        }
        Report();
        return new(written, completion, message);
    }
}
