using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition;

/// <summary>One-shot rising-edge capture; incomplete records are never returned.</summary>
public sealed class ImpactRecorder
{
    public async Task<ImpactRecord> CaptureAsync(IAcquisitionSource source,
        IProgress<CaptureState>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var settings = source.Settings;
        var pre = new Queue<VoltageSample>(settings.PreTriggerSamples);
        var captured = new List<VoltageSample>(settings.SampleCount);
        long expected = 0, start = 0;
        double previousForce = 0;
        var triggered = false;
        progress?.Report(CaptureState.Armed);
        await foreach (var block in source.ReadAsync(cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (block.StartSample != expected) throw new InvalidDataException("采样块不连续：检测到丢样、重复或乱序，未保存不完整记录。");
            foreach (var sample in block.Samples)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Math.Abs(sample.ForceVolts) > settings.Force.RangeVolts || Math.Abs(sample.ResponseVolts) > settings.Response.RangeVolts)
                    throw new InvalidDataException("原始电压超出声明量程，设备数据无效。");
                var force = settings.Force.ToSi(sample.ForceVolts);
                if (!triggered && pre.Count == settings.PreTriggerSamples && previousForce < settings.TriggerNewtons && force >= settings.TriggerNewtons)
                {
                    triggered = true; start = expected - settings.PreTriggerSamples;
                    captured.AddRange(pre); progress?.Report(CaptureState.Recording);
                }
                if (triggered)
                {
                    captured.Add(sample);
                    if (captured.Count == settings.SampleCount)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return new ImpactRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, source.Origin, source.Description,
                            settings, start, captured);
                    }
                }
                else
                {
                    if (pre.Count == settings.PreTriggerSamples) pre.Dequeue();
                    pre.Enqueue(sample);
                }
                previousForce = force; expected++;
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        throw new InvalidDataException(triggered ? "数据流在记录完成前结束；未保存不完整敲击。" : "数据流结束，未检测到有效正向触发；请检查阈值和模拟场景。");
    }
}
