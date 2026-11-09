using ModalTesting.Core.Signals;

namespace ModalTesting.Numerics.Signals;

/// <summary>Bounded-memory display data; analysis always reads the original samples separately.</summary>
public sealed class SignalWaveformReader
{
    public async Task<SignalWaveform> ReadAsync(ISignalReader reader, int channel, long start, long count,
        int pointBudget, double scale = 1, CancellationToken token = default)
    {
        if (channel < 0 || channel >= reader.Header.Channels.Count || start < 0 || count < 1 || start > reader.SampleCount - count ||
            pointBudget is < 16 or > 16384 || !double.IsFinite(scale) || scale <= 0)
            throw new ArgumentException("波形读取范围或绘图参数无效。");
        var raw = count <= pointBudget;
        var points = new List<SignalTimePoint>(pointBudget);
        var bins = raw ? [] : new Bin[pointBudget / 2];
        for (long offset = 0; offset < count;)
        {
            token.ThrowIfCancellationRequested();
            var length = (int)Math.Min(65536, count - offset);
            var values = await reader.ReadChannelAsync(channel, start + offset, length, token).ConfigureAwait(false);
            if (values.Length != length) throw new InvalidDataException("波形读取长度不匹配。");
            for (var i = 0; i < length; i++)
            {
                var value = values[i] * scale;
                if (!double.IsFinite(value)) throw new ArgumentException("波形换算结果超出有限数值范围。");
                var at = start + offset + i;
                if (raw) points.Add(new(at / reader.Header.ActualRateHz, value));
                else bins[Math.Min(bins.Length - 1, (int)((offset + i) * (double)bins.Length / count))].Add(at, value);
            }
            offset += length;
        }
        foreach (var bin in bins)
        {
            if (!bin.Used) continue;
            var first = bin.MinAt <= bin.MaxAt ? (bin.MinAt, bin.Min) : (bin.MaxAt, bin.Max);
            var last = bin.MinAt <= bin.MaxAt ? (bin.MaxAt, bin.Max) : (bin.MinAt, bin.Min);
            points.Add(new(first.Item1 / reader.Header.ActualRateHz, first.Item2));
            if (first.Item1 != last.Item1) points.Add(new(last.Item1 / reader.Header.ActualRateHz, last.Item2));
        }
        token.ThrowIfCancellationRequested();
        return new(points.AsReadOnly(), start, count, raw);
    }
    private struct Bin
    {
        public bool Used;
        public double Min, Max;
        public long MinAt, MaxAt;
        public void Add(long at, double value)
        {
            if (!Used || value < Min) { Min = value; MinAt = at; }
            if (!Used || value > Max) { Max = value; MaxAt = at; }
            Used = true;
        }
    }
}
