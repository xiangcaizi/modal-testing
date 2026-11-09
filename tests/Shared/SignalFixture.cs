using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public static class SignalFixture
{
    public static SignalSetup Setup()
    {
        var pair = SignalSetup.VoltagePair();
        return new(pair.Id, 2, pair.Channels.Select((c, i) => c with
        {
            Name = i == 0 ? "力锤" : "响应", Point = i == 0 ? "P1" : "P2",
            Sensor = new(Guid.NewGuid(), Guid.NewGuid(), i == 0 ? "测试力锤" : "测试加速度计", "", "", "单轴", 1,
                i == 0 ? new(SignalSensorKind.Force, 10, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton)
                : new(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G))
        }).ToArray());
    }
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
