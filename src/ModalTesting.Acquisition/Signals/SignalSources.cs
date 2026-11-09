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
            i.Settings.Inputs.Select((c, n) =>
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
    public DemoSignalSource(double rate = 4096, bool paced = true, long? sampleCount = null, IReadOnlyList<int>? channels = null)
    {
        if (sampleCount is <= 0) throw new ArgumentOutOfRangeException(nameof(sampleCount));
        this.paced = paced; total = sampleCount;
        channelIndices = (channels ?? new[] { 0, 1 }).ToArray();
        if (channelIndices.Length is < 1 or > 16 || channelIndices.Any(i => i is < 0 or > 15) || channelIndices.Distinct().Count() != channelIndices.Length)
            throw new ArgumentException("演示源提供 16 个不同的输入通道。");
        Header = new(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "解析信号演示（非实测）", "DEMO",
            rate, rate, channelIndices.Select(i => new SignalChannel($"演示 {i + 1}", $"demo/{i}", "V", "DC", 10, 0)).ToArray());
        if (channelIndices.Length != 2) Header = Header.WithSetup(SignalSetup.VoltageChannels(channelIndices.Length));
    }
    private readonly int[] channelIndices;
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
            var samples = new double[count * channelIndices.Length];
            for (var n = 0; n < count; n++)
            {
                var t = (start + n) / Header.ActualRateHz;
                for (var c = 0; c < channelIndices.Length; c++)
                    samples[n * channelIndices.Length + c] = Value(channelIndices[c], t);
            }
            yield return new(start, channelIndices.Length, samples); start += count;
            if (!paced) await Task.Yield();
        }
    }
    public void Dispose() { }
    public static double Value(int channel, double seconds) => channel switch
    {
        0 => .25 + Math.Sin(2 * Math.PI * 128 * seconds) + .4 * Math.Sin(2 * Math.PI * 320 * seconds),
        1 => .6 * Math.Sin(2 * Math.PI * 128 * seconds + Math.PI / 4),
        _ => (.2 + .03 * channel) * Math.Sin(2 * Math.PI * (32 + 16 * channel) * seconds)
    };
}
