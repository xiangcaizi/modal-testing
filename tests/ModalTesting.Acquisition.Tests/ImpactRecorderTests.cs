using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.Tests;

public sealed class ImpactRecorderTests
{
    private static AcquisitionSettings Settings(int pre = 4) => new(1024, 256, pre, 2,
        AcquisitionSettings.Default.Force, AcquisitionSettings.Default.Response);
    private static VoltageSample[] Samples(int trigger = 20, int count = 400) => Enumerable.Range(0, count)
        .Select(i => new VoltageSample(i == trigger ? .02 : i == 2 ? -.05 : 0, i * .001)).ToArray();
    private sealed class Source(AcquisitionSettings settings, IEnumerable<SampleBlock> blocks) : IAcquisitionSource
    {
        public AcquisitionSettings Settings => settings;
        public CaptureOrigin Origin => CaptureOrigin.Simulation;
        public string Description => "independent edge fixture";
        public bool Disposed { get; private set; }
        public async IAsyncEnumerable<SampleBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            try { foreach (var block in blocks) { cancellationToken.ThrowIfCancellationRequested(); await Task.Yield(); yield return block; } }
            finally { Disposed = true; }
        }
    }
    private sealed class ImmediateProgress(Action<CaptureState> callback) : IProgress<CaptureState>
    { public void Report(CaptureState state) => callback(state); }
    private static Source Stream(AcquisitionSettings settings, VoltageSample[] samples, int size) => new(settings,
        Enumerable.Range(0, (samples.Length + size - 1) / size).Select(i => new SampleBlock(i * size, samples.Skip(i * size).Take(size))));

    [Theory]
    [InlineData(1)] [InlineData(7)] [InlineData(20)] [InlineData(31)] [InlineData(256)]
    public async Task ExactEdgeAndPreTriggerDoNotDependOnBlockBoundaries(int size)
    {
        var input = Samples(); var source = Stream(Settings(), input, size); var states = new List<CaptureState>();
        var result = await new ImpactRecorder().CaptureAsync(source, new ImmediateProgress(states.Add));
        Assert.Equal(16, result.StartSample); Assert.Equal(20, result.TriggerSample);
        Assert.Equal(input.Skip(16).Take(256), result.Samples);
        Assert.Equal(2, result.Settings.Force.ToSi(result.Samples[4].ForceVolts));
        Assert.Equal(new[] { CaptureState.Armed, CaptureState.Recording }, states);
        Assert.True(source.Disposed);
    }

    [Theory]
    [InlineData(1)] [InlineData(128)]
    public async Task MinimumAndMaximumPreTriggerKeepExactRecordLength(int pre)
    {
        var input = Samples(150, 450); var result = await new ImpactRecorder().CaptureAsync(Stream(Settings(pre), input, 13));
        Assert.Equal(input.Skip(150 - pre).Take(256), result.Samples);
        Assert.Equal(150, result.TriggerSample);
    }

    [Fact]
    public async Task InitialHighLevelIsNotAnEdgeAfterWarmup()
    {
        var input = Samples();
        for (var i = 0; i < 10; i++) input[i] = new(.04, 0);
        var result = await new ImpactRecorder().CaptureAsync(Stream(Settings(), input, 7));
        Assert.Equal(20, result.TriggerSample);
    }

    [Theory]
    [InlineData(-1)] [InlineData(1)]
    public async Task GapOrOverlapFailsAndDisposesStream(int offset)
    {
        var input = Samples();
        var source = new Source(Settings(), new[] { new SampleBlock(0, input.Take(25)), new SampleBlock(25 + offset, input.Skip(25).Take(100)) });
        await Assert.ThrowsAsync<InvalidDataException>(() => new ImpactRecorder().CaptureAsync(source));
        Assert.True(source.Disposed);
    }

    [Theory]
    [InlineData(10)] [InlineData(100)]
    public async Task EndWithoutTriggerOrBeforeRecordCompletionFails(int length)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => new ImpactRecorder().CaptureAsync(Stream(Settings(), Samples(count: length), 17)));
    }

    [Fact]
    public async Task StopDuringRecordingReturnsNoPartialRecordAndCanRestart()
    {
        using var stop = new CancellationTokenSource(); var source = Stream(Settings(), Samples(), 7);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ImpactRecorder().CaptureAsync(source,
            new ImmediateProgress(state => { if (state == CaptureState.Recording) stop.Cancel(); }), stop.Token));
        Assert.True(source.Disposed);
        Assert.Equal(256, (await new ImpactRecorder().CaptureAsync(Stream(Settings(), Samples(), 7))).Samples.Count);
    }

    [Fact]
    public async Task OutOfRangeVoltageAndNonzeroInitialIndexAreRejected()
    {
        var values = Samples(); values[21] = new(10.01, 0);
        await Assert.ThrowsAsync<InvalidDataException>(() => new ImpactRecorder().CaptureAsync(Stream(Settings(), values, 100)));
        await Assert.ThrowsAsync<InvalidDataException>(() => new ImpactRecorder().CaptureAsync(new Source(Settings(), new[] { new SampleBlock(5, Samples()) })));
    }
}
