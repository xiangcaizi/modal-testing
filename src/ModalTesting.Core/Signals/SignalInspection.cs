namespace ModalTesting.Core.Signals;

public sealed record SignalSampleRange(long Start, long Count)
{
    public long End => Start + Count;
    public static SignalSampleRange FromSeconds(double start, double end, double rate, long total)
    {
        if (!double.IsFinite(rate) || rate <= 0 || total < 0 || !double.IsFinite(start) || !double.IsFinite(end) ||
            start < 0 || end <= start || end > total / rate)
            throw new ArgumentException("请输入记录范围内的起止时间，终点须大于起点。");
        var first = Math.Clamp(checked((long)Math.Round(start * rate)), 0, total);
        var last = Math.Clamp(checked((long)Math.Round(end * rate)), 0, total);
        if (last <= first) throw new ArgumentException("所选区段不足一个样本，请扩大范围。");
        return new(first, last - first);
    }
}

public sealed record SignalAnalysisPreview(long StartSample, long SampleCount, double StartSeconds, double EndSeconds,
    double FrequencySpacingHz, double SegmentSeconds, long AverageCount, long UnusedTailSamples)
{
    public static SignalAnalysisPreview Create(SignalAnalysisOptions options, double rate, long total)
    {
        options.Validate(total);
        if (!double.IsFinite(rate) || rate <= 0) throw new ArgumentOutOfRangeException(nameof(rate));
        var hop = options.SegmentLength * (100 - options.OverlapPercent) / 100;
        var averages = 1 + (options.SampleCount - options.SegmentLength) / hop;
        return new(options.StartSample, options.SampleCount, options.StartSample / rate,
            (options.StartSample + options.SampleCount) / rate, rate / options.SegmentLength,
            options.SegmentLength / rate, averages, options.SampleCount - options.SegmentLength - (averages - 1) * hop);
    }
}

public sealed record SignalOperationProgress(string Stage, long Completed, long Total, string Unit)
{
    public double Percent => Total <= 0 ? 0 : Math.Clamp(100d * Completed / Total, 0, 100);
}

public sealed record SignalWaveform(IReadOnlyList<SignalTimePoint> Points, long StartSample, long SampleCount, bool IsRaw);
