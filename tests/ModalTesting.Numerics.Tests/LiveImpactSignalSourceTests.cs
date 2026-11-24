using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class LiveImpactSignalSourceTests
{
    private static readonly LiveImpactCaptureSettings Settings = new(3, 1024, new(10, 64));
    [Fact]
    public async Task CaptureProgressReportsTheSameTriggerWhileRemainingSamplesDecrease()
    {
        var data = new SignalImpactFixture.Reader(10000, [1000, 3000, 5000, 8000]);
        var updates = new List<LiveImpactProgress>();
        using var live = new LiveImpactSignalSource(new Source(data, 137), data.Header.Configuration!.Setup, Settings, new InlineProgress(updates.Add));
        await foreach (var _ in live.ReadAsync()) { }
        var capturing = updates.Where(p => p.Capturing && p.TriggerSample == 1000).ToArray();
        Assert.True(capturing.Length > 2);
        var remaining = capturing.Select(p => p.TriggerSample!.Value + Settings.SegmentLength - p.Samples).ToArray();
        Assert.Equal(remaining.OrderDescending(), remaining);
        Assert.All(remaining, value => Assert.InRange(value, 1, Settings.SegmentLength));
        Assert.True(updates[^1].TargetReached);
        Assert.All(updates.Where(p => !p.Capturing), p => Assert.Null(p.TriggerSample));
    }
    [Theory]
    [InlineData(1)] [InlineData(137)] [InlineData(4096)]
    public async Task BlockBoundariesDoNotChangeAcceptedSamplesAndEnsembleMatchesOffline(int blockSize)
    {
        var data = new SignalImpactFixture.Reader(10000, [1000, 3000, 5000, 8000]);
        var raw = new Source(data, blockSize);
        using var live = new LiveImpactSignalSource(raw, data.Header.Configuration!.Setup, Settings);
        var written = new List<double>();
        await foreach (var block in live.ReadAsync())
        {
            Assert.Equal(written.Count / 3, block.StartSample); written.AddRange(block.Interleaved);
        }
        Assert.True(live.TargetReached); Assert.Equal(6024 * 3, written.Count);
        Assert.Equal(3, live.Candidates.Count); Assert.All(live.Candidates, c => Assert.Equal(ImpactDecision.Accepted, c.Decision));
        var options = Settings.Options(data.Header, 6024);
        var offline = await new SignalImpactAnalyzer().DetectAsync(data, options, Settings.Responses(data.Header), Settings.Quality);
        Assert.Equal(offline.Candidates.Select(c => c with { Decision = ImpactDecision.Accepted }), live.Candidates);
        var spectra = await new SignalImpactAnalyzer().AnalyzeAsync(data, options, new(Settings.Quality, [0, 1], live.Candidates));
        Assert.All(spectra[0].Bins, b => Assert.InRange(b.Real!.Value, 1.999999999, 2.000000001));
        Assert.All(spectra[1].Bins, b => Assert.InRange(b.Real!.Value, -.600000001, -.599999999));
        Assert.All(spectra[0].Bins, b => Assert.InRange(b.Coherence!.Value, .999999999, 1));
        for (var i = 0; i < 6024; i++) for (var c = 0; c < 3; c++) Assert.Equal(data.Values[c][i], written[3 * i + c]);
    }
    [Fact]
    public async Task AHitInThePretriggerGuardRejectsTheWholeCandidateAndDoesNotIncrementTarget()
    {
        var data = new SignalImpactFixture.Reader(12000, [1000, 1990, 4000, 6000, 8000]);
        using var live = new LiveImpactSignalSource(new Source(data, 511), data.Header.Configuration!.Setup, Settings);
        await foreach (var _ in live.ReadAsync()) { }
        Assert.Equal(4, live.Candidates.Count); Assert.True(live.TargetReached);
        Assert.Equal(ImpactDecision.Rejected, live.Candidates[0].Decision);
        Assert.True(live.Candidates[0].Flags.HasFlag(SignalImpactFlags.DoubleImpact));
        var offline = await new SignalImpactAnalyzer().DetectAsync(data, Settings.Options(data.Header, 9024), [0, 1], Settings.Quality);
        Assert.Equal(offline.Candidates.Select(c => c.CanAccept ? c with { Decision = ImpactDecision.Accepted } : c), live.Candidates);
    }
    [Theory]
    [InlineData("overload", SignalImpactFlags.Overload)]
    [InlineData("tail", SignalImpactFlags.Tail)]
    [InlineData("pre", SignalImpactFlags.PreTrigger)]
    public async Task EveryResponseIsCheckedAndBadImpactsAreRetainedWithoutCounting(string kind, SignalImpactFlags flag)
    {
        var data = new SignalImpactFixture.Reader(11000, [1000, 4000, 6000, 8000]);
        if (kind == "overload") data.Values[1][1000] = 10;
        if (kind == "tail") for (var i = 1858; i < 1960; i++) data.Values[1][i] = 1;
        if (kind == "pre") for (var i = 936; i < 1000; i++) data.Values[1][i] = i % 2 == 0 ? 1 : -1;
        using var live = new LiveImpactSignalSource(new Source(data, 257), data.Header.Configuration!.Setup, Settings);
        await foreach (var _ in live.ReadAsync()) { }
        Assert.True(live.TargetReached); Assert.Equal(4, live.Candidates.Count);
        Assert.True(live.Candidates[0].Flags.HasFlag(flag)); Assert.Equal(ImpactDecision.Rejected, live.Candidates[0].Decision);
    }
    [Fact]
    public async Task UndoIsAppliedToTheSpecifiedAcceptedImpactAndRequiresAReplacement()
    {
        var data = new SignalImpactFixture.Reader(11000, [1000, 3000, 5000, 8000]);
        LiveImpactSignalSource? live = null; var requested = false;
        var progress = new InlineProgress(p => { if (!requested && p.Accepted == 1) { requested = true; live!.UndoAccepted(p.Candidates[0].TriggerSample); } });
        using (live = new(new Source(data, 127), data.Header.Configuration!.Setup, Settings, progress))
        {
            await foreach (var _ in live.ReadAsync()) { }
            Assert.True(live.TargetReached); Assert.Equal(4, live.Candidates.Count);
            Assert.Equal(ImpactDecision.Rejected, live.Candidates[0].Decision); Assert.Contains("人工撤销", live.Candidates[0].Reason);
        }
    }
    [Fact]
    public async Task InterruptedSegmentIsNotAcceptedAndSourceIsDisposedOnce()
    {
        var data = new SignalImpactFixture.Reader(1300, [1000]); var raw = new Source(data, 99);
        var live = new LiveImpactSignalSource(raw, data.Header.Configuration!.Setup, Settings);
        await foreach (var _ in live.ReadAsync()) { }
        live.Dispose(); live.Dispose();
        Assert.Equal(1, raw.Disposed); Assert.False(live.TargetReached);
        Assert.True(Assert.Single(live.Candidates).Flags.HasFlag(SignalImpactFlags.Incomplete));
        Assert.Equal(ImpactDecision.Rejected, live.Candidates[0].Decision);
    }
    [Fact]
    public async Task CandidateLimitStopsAfterWritingTheLastCompleteCandidate()
    {
        var hits = Enumerable.Range(0, 101).Select(i => 1000 + i * 2048).ToArray();
        var data = new SignalImpactFixture.Reader(hits[^1] + 2048, hits);
        foreach (var hit in hits) data.Values[1][hit] = 10;
        using var live = new LiveImpactSignalSource(new Source(data, 4096), data.Header.Configuration!.Setup, Settings);
        long written = 0;
        var error = await Assert.ThrowsAsync<InvalidDataException>(async () => { await foreach (var block in live.ReadAsync()) written += block.SampleCount; });
        Assert.Contains("100", error.Message); Assert.Equal(100, live.Candidates.Count); Assert.False(live.TargetReached);
        Assert.Equal(hits[99] + 1024, written);
    }
    [Fact]
    public async Task DiscontinuousInputIsRejectedBeforeItCanProduceAnotherCandidate()
    {
        var data = new SignalImpactFixture.Reader(10000, [1000, 3000, 5000]);
        using var live = new LiveImpactSignalSource(new Source(data, 1000, true), data.Header.Configuration!.Setup, Settings);
        await Assert.ThrowsAsync<InvalidDataException>(async () => { await foreach (var _ in live.ReadAsync()) { } });
        Assert.False(live.TargetReached);
    }
    private sealed class InlineProgress(Action<LiveImpactProgress> report) : IProgress<LiveImpactProgress>
    { public void Report(LiveImpactProgress value) => report(value); }
    private sealed class Source(SignalImpactFixture.Reader reader, int size, bool gap = false) : ISignalSource
    {
        public SignalHeader Header => reader.Header;
        public int Disposed;
        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken token = default)
        {
            for (var start = 0; start < reader.SampleCount; start += size)
            {
                token.ThrowIfCancellationRequested(); await Task.Yield();
                yield return new(start + (gap && start > 0 ? 1 : 0), 3,
                    Enumerable.Range(start, (int)Math.Min(size, reader.SampleCount - start)).SelectMany(i => reader.Values.Select(c => c[i])));
            }
        }
        public void Dispose() => Disposed++;
    }
}
