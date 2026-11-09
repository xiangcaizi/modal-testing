using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Acquisition.Signals;

/// <summary>A fixed five-second raw ring; snapshots retain chronological extrema, never analysis samples.</summary>
public sealed class SignalLiveBuffer
{
    private readonly double[][] channels;
    private long end;
    private int count;
    public SignalLiveBuffer(double rateHz, int channelCount = 2)
    {
        if (!VoltageCaptureSettings.ValidRate(rateHz)) throw new ArgumentOutOfRangeException(nameof(rateHz));
        if (channelCount is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(channelCount));
        channels = Enumerable.Range(0, channelCount).Select(_ => new double[(int)Math.Ceiling(rateHz * 5)]).ToArray();
    }
    public int Capacity => channels[0].Length;
    public int Count => count;
    public void Append(RawVoltageBlock block)
    {
        if (block.StartSample != end || block.ChannelCount != channels.Length) throw new InvalidDataException("预览输入必须连续，通道数保持一致。");
        for (var i = 0; i < block.SampleCount; i++)
        {
            var slot = (int)(end % Capacity);
            for (var c = 0; c < channels.Length; c++) channels[c][slot] = block.Value(i, c);
            end++;
        }
        count = Math.Min(Capacity, count + block.SampleCount);
    }
    public SignalLivePreview Snapshot() => new(channels.Select(Read).ToArray());
    private IReadOnlyList<SignalPreviewPoint> Read(double[] values)
    {
        var points = new List<SignalPreviewPoint>(3002);
        var begin = end - count; var width = Math.Max(1, (count + 1499) / 1500);
        double At(long sample) => values[(int)(sample % Capacity)];
        void Add(long sample) { if (points.Count == 0 || points[^1].Sample != sample) points.Add(new(sample, At(sample))); }
        if (count > 0) Add(begin);
        for (var start = begin; start < end; start += width)
        {
            var minimum = start; var maximum = start;
            for (var sample = start + 1; sample < Math.Min(end, start + width); sample++)
            {
                if (At(sample) < At(minimum)) minimum = sample;
                if (At(sample) > At(maximum)) maximum = sample;
            }
            Add(Math.Min(minimum, maximum)); Add(Math.Max(minimum, maximum));
        }
        if (count > 0) Add(end - 1);
        return points.AsReadOnly();
    }
}
