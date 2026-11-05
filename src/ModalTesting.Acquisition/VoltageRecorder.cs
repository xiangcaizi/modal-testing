using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition;

public sealed class VoltageRecorder
{
    public async Task<VoltageRecord> CaptureAsync(IVoltageDeviceProvider provider, VoltageCaptureSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider); ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = provider.Open(settings);
        if (stream.Info.Settings != settings) throw new InvalidDataException("设备返回的采集配置与请求不一致。");
        var samples = new List<RawVoltageSample>(settings.SampleCount);
        long expected = 0;
        await foreach (var block in stream.ReadAsync(cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (block.StartSample != expected) throw new InvalidDataException("电压采样块不连续；未保存不完整记录。");
            samples.AddRange(block.Samples.Take(settings.SampleCount - samples.Count));
            expected += block.Samples.Count;
            if (samples.Count == settings.SampleCount) break;
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (samples.Count != settings.SampleCount) throw new InvalidDataException("电压流提前结束；未保存不完整记录。");
        return new VoltageRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, stream.Info, samples);
    }
}
