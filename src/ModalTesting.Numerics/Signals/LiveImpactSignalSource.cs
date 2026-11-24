using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Numerics.Signals;

public sealed record LiveImpactProgress(long Samples, int Target, bool Capturing, bool TargetReached,
    IReadOnlyList<SignalImpactCandidate> Candidates, long? TriggerSample = null)
{
    public int Accepted => Candidates.Count(c => c.Decision == ImpactDecision.Accepted);
}

/// <summary>
/// A bounded streaming trigger on the original voltage samples. The recorder still owns disk writes,
/// cancellation and device cleanup. No FFT or UI work runs on the hardware read path.
/// </summary>
public sealed class LiveImpactSignalSource : ISignalSource
{
    private readonly ISignalSource source;
    private readonly IProgress<LiveImpactProgress>? progress;
    private readonly int[] channels;
    private readonly double[][] ring;
    private readonly int capacity, quietNeeded;
    private readonly double scale;
    private readonly List<SignalImpactCandidate> candidates = [];
    private readonly ConcurrentQueue<long> undo = new();
    private long expected, trigger = -1;
    private int extra, quiet;
    private bool armed = true, started, disposed;
    private double previous = double.NegativeInfinity;

    public LiveImpactSignalSource(ISignalSource source, SignalSetup setup, LiveImpactCaptureSettings settings,
        IProgress<LiveImpactProgress>? progress = null)
    {
        this.source = source; Settings = settings; this.progress = progress;
        Header = source.Header.WithSetup(setup);
        var options = settings.Options(Header, settings.SegmentLength);
        options.Validate(settings.SegmentLength, Header.Channels.Count);
        channels = new[] { options.Channel }.Concat(settings.Responses(Header)).ToArray();
        scale = Header.RecordedCalibration(options.Channel).ScalePerVolt();
        if (settings.Quality.TriggerNewtons >= Header.Channels[options.Channel].RangeVolts * scale)
            throw new ArgumentException("力触发阈值必须小于参考通道的量程。");
        capacity = settings.SegmentLength + settings.Quality.PreTriggerSamples;
        ring = channels.Select(_ => new double[capacity]).ToArray();
        quietNeeded = Math.Max(1, (int)Math.Ceiling(.003 * Header.ActualRateHz)); quiet = quietNeeded;
    }
    public SignalHeader Header { get; }
    public IepeDiagnosticSnapshot? IepeDiagnostics => source.IepeDiagnostics;
    public LiveImpactCaptureSettings Settings { get; }
    public bool TargetReached { get; private set; }
    // Only call after the recorder has joined the producer.
    public IReadOnlyList<SignalImpactCandidate> Candidates => candidates.ToArray();
    public void UndoAccepted(long triggerSample) => undo.Enqueue(triggerSample);
    private void Report() => progress?.Report(new(expected, Settings.TargetCount, trigger >= 0, TargetReached, candidates.ToArray(), trigger >= 0 ? trigger : null));

    public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken token = default)
    {
        if (started) throw new InvalidOperationException("敲击数据流不能重复启动。");
        started = true;
        await foreach (var block in source.ReadAsync(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (block.StartSample != expected || block.ChannelCount != Header.Channels.Count)
                throw new InvalidDataException("实时敲击采样块不连续或通道数变化。");
            if (expected == 0) Report();
            var used = 0;
            while (used < block.SampleCount && !TargetReached && candidates.Count < SignalImpactReview.MaximumCandidates)
            {
                token.ThrowIfCancellationRequested();
                while (undo.TryDequeue(out var previousTrigger))
                {
                    var index = candidates.FindIndex(c => c.TriggerSample == previousTrigger && c.Decision == ImpactDecision.Accepted);
                    if (index >= 0) { candidates[index] = candidates[index] with { Decision = ImpactDecision.Rejected, Reason = "人工撤销：不纳入本次平均" }; Report(); }
                }
                for (var c = 0; c < channels.Length; c++) ring[c][expected % capacity] = block.Value(used, channels[c]);
                var force = block.Value(used, channels[0]) * scale;
                if (!double.IsFinite(force)) throw new InvalidDataException("力信号换算超出有限范围。");
                if (force < Settings.Quality.TriggerNewtons * .2) { quiet = Math.Min(quiet + 1, quietNeeded); if (quiet >= quietNeeded) armed = true; }
                else quiet = 0;
                if (armed && previous < Settings.Quality.TriggerNewtons && force >= Settings.Quality.TriggerNewtons)
                {
                    if (trigger >= 0) extra++;
                    else
                    {
                        if (candidates.Count == SignalImpactReview.MaximumCandidates) throw new InvalidDataException("已达到 100 次候选上限，请结束检查原因后重新测试。");
                        trigger = expected; extra = 0; Report();
                    }
                    armed = false; quiet = 0;
                }
                previous = force; expected++; used++;
                // Wait through the full trigger separation interval, including the pretrigger guard.
                // A second hit in this guard must still reject the first, just like offline detection.
                if (trigger >= 0 && expected >= trigger + Settings.SegmentLength) FinishCandidate();
            }
            if (trigger >= 0) Report();
            yield return used == block.SampleCount ? block : new RawVoltageBlock(block.StartSample, block.ChannelCount, block.Interleaved.Take(used * block.ChannelCount));
            if (TargetReached) yield break;
            if (candidates.Count >= SignalImpactReview.MaximumCandidates)
                throw new InvalidDataException("已达到 100 次候选上限但合格次数未达标；已有记录保留，请检查原因后重新测试。");
        }
    }
    private void FinishCandidate()
    {
        var start = trigger - Settings.Quality.PreTriggerSamples;
        double[][]? values = null;
        if (start >= 0 && start + Settings.SegmentLength <= expected)
            values = ring.Select(c => Enumerable.Range(0, Settings.SegmentLength).Select(i => c[(start + i) % capacity]).ToArray()).ToArray();
        var candidate = SignalImpactAnalyzer.EvaluateCandidate(Header, Settings.Quality, channels, trigger, extra, values);
        if (candidate.CanAccept) candidate = candidate with { Decision = ImpactDecision.Accepted };
        candidates.Add(candidate); trigger = -1;
        TargetReached = candidates.Count(c => c.Decision == ImpactDecision.Accepted) >= Settings.TargetCount;
        Report();
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        try { source.Dispose(); }
        finally { if (trigger >= 0) FinishCandidate(); }
    }
}
