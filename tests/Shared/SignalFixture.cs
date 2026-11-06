using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public static class SignalFixture
{
    public static SignalHeader Header(double rate = 4096) => new(Guid.NewGuid(), DateTimeOffset.UtcNow,
        SignalOrigin.Simulation, "Analytical fixture", "TEST", rate, rate,
        [new("Input 1", "test/0", "V", "DC", 10, 0), new("Input 2", "test/1", "V", "DC", 10, 0)]);
    public static RawVoltageBlock Block(long start, int count = 1024) => new(start,
        Enumerable.Range(0, count).Select(i => new RawVoltageSample(start + i, -start - i)));
    public sealed class Reader(double[] values, double rate = 4096) : ISignalReader
    {
        public SignalHeader Header { get; } = SignalFixture.Header(rate);
        public SignalFooter Footer { get; } = new(values.LongLength, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "");
        public long SampleCount => values.LongLength;
        public int LargestRead { get; private set; }
        public Task<double[]> ReadChannelAsync(int channel, long start, int count, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested(); LargestRead = Math.Max(LargestRead, count);
            return Task.FromResult(values.AsSpan((int)start, count).ToArray());
        }
    }
}
