using System.Diagnostics;
using System.Threading.Channels;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Acquisition.Signals;

public sealed class ContinuousSignalRecorder
{
    // The reader never waits for UI or a slow disk. Exhausting the finite queue is an explicit failure.
    public async Task<SignalCaptureOutcome> RecordAsync(ISignalSource source, ISignalSink sink,
        IProgress<SignalCaptureProgress>? progress = null, CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(sink);
        using var cancelRead = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var queue = Channel.CreateBounded<RawVoltageBlock>(new BoundedChannelOptions(32) { SingleReader = true, SingleWriter = true });
        Exception? readError = null, writeError = null;
        var producer = Task.Run(async () =>
        {
            long expected = 0;
            try
            {
                await foreach (var block in source.ReadAsync(cancelRead.Token).ConfigureAwait(false))
                {
                    if (block.StartSample != expected) throw new InvalidDataException("采样块不连续，已终止录制；已有完整数据保留。");
                    if (!queue.Writer.TryWrite(block)) throw new IOException("磁盘保存速度不足，记录缓冲已满；已停止，未静默丢弃样本。");
                    expected = checked(expected + block.Samples.Count);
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
        RawVoltageBlock? latest = null;
        try
        {
            await foreach (var block in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                await sink.AppendAsync(block).ConfigureAwait(false);
                written = checked(written + block.Samples.Count); latest = block;
                if (clock.ElapsedMilliseconds >= 200)
                {
                    progress?.Report(new(written, source.Header.ActualRateHz, block)); clock.Restart();
                }
            }
        }
        catch (Exception error) { writeError = error; cancelRead.Cancel(); }
        await producer.ConfigureAwait(false);
        var failure = writeError ?? readError;
        var completion = failure is not null ? SignalCompletion.Interrupted : stop.IsCancellationRequested ? SignalCompletion.Stopped : SignalCompletion.SourceEnded;
        var message = failure is AggregateException aggregate ? string.Join("；", aggregate.Flatten().InnerExceptions.Select(e => e.Message)) : failure?.Message ?? "";
        if (message.Length > 4096) message = message[..4096];
        if (writeError is null)
        {
            try { await sink.CompleteAsync(new(written, DateTimeOffset.UtcNow, completion, message)).ConfigureAwait(false); }
            catch (Exception error) { completion = SignalCompletion.Interrupted; message = "结束记录失败：" + error.Message; }
        }
        if (latest is not null) progress?.Report(new(written, source.Header.ActualRateHz, latest));
        return new(written, completion, message);
    }
}
