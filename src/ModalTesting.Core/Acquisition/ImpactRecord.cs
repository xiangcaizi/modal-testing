namespace ModalTesting.Core.Acquisition;

public readonly record struct VoltageSample(double ForceVolts, double ResponseVolts);

/// <summary>Unmodified synchronous voltage samples, calibration and trigger provenance.</summary>
public sealed class ImpactRecord
{
    public ImpactRecord(Guid id, DateTimeOffset capturedUtc, CaptureOrigin origin, string source,
        AcquisitionSettings settings, long startSample, IEnumerable<VoltageSample> samples)
    {
        ArgumentNullException.ThrowIfNull(settings); ArgumentNullException.ThrowIfNull(samples);
        var copy = samples.Take(settings.SampleCount + 1).ToArray();
        if (id == Guid.Empty || capturedUtc == default || capturedUtc.Offset != TimeSpan.Zero || !Enum.IsDefined(origin) ||
            string.IsNullOrWhiteSpace(source) || source.Length > 4096 || startSample < 0 || startSample > long.MaxValue - settings.SampleCount ||
            copy.Length != settings.SampleCount || copy.Any(s => !double.IsFinite(s.ForceVolts) || !double.IsFinite(s.ResponseVolts) ||
                Math.Abs(s.ForceVolts) > settings.Force.RangeVolts || Math.Abs(s.ResponseVolts) > settings.Response.RangeVolts))
            throw new ArgumentException("敲击记录的来源、时间、点数或原始电压无效。");
        var trigger = settings.PreTriggerSamples;
        if (settings.Force.ToSi(copy[trigger - 1].ForceVolts) >= settings.TriggerNewtons ||
            settings.Force.ToSi(copy[trigger].ForceVolts) < settings.TriggerNewtons)
            throw new ArgumentException("记录的触发位置不符合力通道正向越阈值条件。");
        Id = id; CapturedUtc = capturedUtc; Origin = origin; Source = source; Settings = settings; StartSample = startSample;
        Samples = Array.AsReadOnly(copy);
        ForcePeakNewtons = copy.Max(s => Math.Abs(settings.Force.ToSi(s.ForceVolts)));
        ResponsePeakSi = copy.Max(s => Math.Abs(settings.Response.ToSi(s.ResponseVolts)));
        HasOverload = copy.Any(s => Math.Abs(s.ForceVolts) >= settings.Force.RangeVolts || Math.Abs(s.ResponseVolts) >= settings.Response.RangeVolts);
        // A deliberately conservative review hint, not a general double-impact classifier.
        var released = false;
        for (var i = trigger + 1; i < copy.Length; i++)
        {
            var force = settings.Force.ToSi(copy[i].ForceVolts);
            if (force < .2 * settings.TriggerNewtons) released = true;
            if (released && force >= settings.TriggerNewtons)
            {
                if (i - trigger >= Math.Ceiling(.003 * settings.SampleRateHz)) { HasPossibleDoubleImpact = true; break; }
                released = false;
            }
        }
    }
    public Guid Id { get; }
    public DateTimeOffset CapturedUtc { get; }
    public CaptureOrigin Origin { get; }
    public string Source { get; }
    public AcquisitionSettings Settings { get; }
    public long StartSample { get; }
    public long TriggerSample => StartSample + Settings.PreTriggerSamples;
    public IReadOnlyList<VoltageSample> Samples { get; }
    public double ForcePeakNewtons { get; }
    public double ResponsePeakSi { get; }
    public bool HasOverload { get; }
    public bool HasPossibleDoubleImpact { get; }
    public string QualitySummary => string.Join("；", new[] { HasOverload ? "电压达到量程，疑似削顶" : null,
        HasPossibleDoubleImpact ? "疑似连击，请检查波形" : null }.Where(s => s is not null)) is { Length: > 0 } warning
        ? warning : "未检出削顶或明显连击；仍需人工复核";
}

public sealed record ImpactEntry
{
    public ImpactEntry(ImpactRecord record, ImpactDecision decision, string reason)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (!Enum.IsDefined(decision) || reason is null || reason.Length > 500 ||
            (decision == ImpactDecision.Rejected && string.IsNullOrWhiteSpace(reason)) ||
            (decision != ImpactDecision.Rejected && reason.Length != 0)) throw new ArgumentException("敲击复核状态或拒绝原因无效。");
        Record = record; Decision = decision; Reason = reason;
    }
    public ImpactRecord Record { get; }
    public ImpactDecision Decision { get; }
    public string Reason { get; }
}

public sealed class AcquisitionSession
{
    public const int MaximumRecords = 100;
    public const int MaximumTotalSamples = 1_000_000;
    public AcquisitionSession(AcquisitionSettings settings, IEnumerable<ImpactEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(settings); ArgumentNullException.ThrowIfNull(entries);
        var copy = entries.Take(MaximumRecords + 1).ToArray();
        if (copy.Length > MaximumRecords || copy.Any(e => e is null) ||
            copy.Sum(e => (long)e.Record.Samples.Count) > MaximumTotalSamples ||
            copy.Select(e => e.Record.Id).Distinct().Count() != copy.Length)
            throw new ArgumentException("敲击记录超限、为空或 ID 重复（最多 100 条、合计 100 万点）。");
        Settings = settings; Entries = Array.AsReadOnly(copy);
    }
    public AcquisitionSettings Settings { get; }
    public IReadOnlyList<ImpactEntry> Entries { get; }
}
