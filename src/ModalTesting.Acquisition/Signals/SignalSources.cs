using System.Diagnostics;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Acquisition.Signals;

public sealed class VoltageSignalSource : ISignalSource
{
    private readonly IVoltageStream stream;
    public VoltageSignalSource(IVoltageStream stream)
    {
        this.stream = stream ?? throw new ArgumentNullException(nameof(stream));
        var i = stream.Info;
        Header = new(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Hardware, i.Device.Product + " / " + i.Device.Name,
            i.Device.SerialNumber, i.Settings.RequestedRateHz, i.ActualRateHz,
            new[] { i.Settings.Channel1, i.Settings.Channel2 }.Select((c, n) =>
                new SignalChannel($"通道 {n + 1}", c.PhysicalChannel, "V", c.Coupling.ToString(), c.RangeVolts, c.ExcitationAmps)).ToArray());
    }
    public SignalHeader Header { get; }
    public IAsyncEnumerable<RawVoltageBlock> ReadAsync(CancellationToken cancellationToken = default) => stream.ReadAsync(cancellationToken);
    public void Dispose() => stream.Dispose();
}

// Explicitly labelled analytical fixture, never impersonates a connected NI device.
public sealed class DemoSignalSource : ISignalSource
{
    private readonly bool paced;
    private readonly long? total;
    private int read;
    public DemoSignalSource(double rate = 4096, bool paced = true, long? sampleCount = null)
    {
        if (sampleCount is <= 0) throw new ArgumentOutOfRangeException(nameof(sampleCount));
        this.paced = paced; total = sampleCount;
        Header = new(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "解析信号演示（非实测）", "DEMO",
            rate, rate, [new("演示 1", "demo/0", "V", "DC", 10, 0), new("演示 2", "demo/1", "V", "DC", 10, 0)]);
    }
    public SignalHeader Header { get; }
    public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref read, 1) != 0) throw new InvalidOperationException("记录数据源只能读取一次。");
        var clock = Stopwatch.StartNew();
        var size = Math.Clamp((int)(Header.ActualRateHz / 10), 128, 4096);
        for (long start = 0; total is null || start < total;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = (int)Math.Min(size, (total ?? long.MaxValue) - start);
            if (paced)
            {
                var remaining = (start + count) / Header.ActualRateHz - clock.Elapsed.TotalSeconds;
                if (remaining > 0) await Task.Delay(TimeSpan.FromSeconds(remaining), cancellationToken).ConfigureAwait(false);
            }
            var samples = new RawVoltageSample[count];
            for (var n = 0; n < count; n++)
            {
                var t = (start + n) / Header.ActualRateHz;
                samples[n] = new(.25 + Math.Sin(2 * Math.PI * 128 * t) + .4 * Math.Sin(2 * Math.PI * 320 * t),
                    .6 * Math.Sin(2 * Math.PI * 128 * t + Math.PI / 4));
            }
            yield return new(start, samples); start += count;
            if (!paced) await Task.Yield();
        }
    }
    public void Dispose() { }
}
