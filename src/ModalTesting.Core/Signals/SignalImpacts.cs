using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Signals;

[Flags]
public enum SignalImpactFlags { None = 0, Incomplete = 1, Overload = 2, DoubleImpact = 4, Tail = 8, PreTrigger = 16 }

/// <summary>Positive force threshold, with 20% release hysteresis and 3 ms quiet time.</summary>
public sealed record SignalImpactSettings(double TriggerNewtons, int PreTriggerSamples, double TailRatioLimit = .05, double PreTriggerRatioLimit = .05)
{
    public const string Algorithm = "positive-hysteresis-review-v1";
    public void Validate(SignalAnalysisOptions options)
    {
        if (!double.IsFinite(TriggerNewtons) || TriggerNewtons <= 0 || PreTriggerSamples < 8 || PreTriggerSamples > options.SegmentLength / 2 ||
            !double.IsFinite(TailRatioLimit) || TailRatioLimit is <= 0 or > 1 || !double.IsFinite(PreTriggerRatioLimit) || PreTriggerRatioLimit is <= 0 or > 1 ||
            options.Window != SignalWindow.Rectangular || options.OverlapPercent != 0 || !options.RemoveMean || options.SegmentLength > 32768)
            throw new ArgumentException("敲击分析需使用矩形窗、无重叠、预触发去均值；每段 256—32768 点，预触发 8—半段点数，正阈值和 (0, 1] 的质量比值。");
    }
}

public sealed record SignalImpactCandidate(long TriggerSample, int AdditionalTriggers, SignalImpactFlags Flags,
    double WorstTailRatio, double WorstPreTriggerRatio, string SampleFingerprint, ImpactDecision Decision, string Reason)
{
    public bool CanAccept => Flags == SignalImpactFlags.None;
    public string Quality => Flags == SignalImpactFlags.None ? "未检出异常" : string.Join("；", new[] {
        Flags.HasFlag(SignalImpactFlags.Incomplete) ? "片段越出选区" : null,
        Flags.HasFlag(SignalImpactFlags.Overload) ? "疑似过载" : null,
        Flags.HasFlag(SignalImpactFlags.DoubleImpact) ? "疑似连击 / 片段重叠" : null,
        Flags.HasFlag(SignalImpactFlags.Tail) ? "片段尾部未充分衰减" : null,
        Flags.HasFlag(SignalImpactFlags.PreTrigger) ? "触发前信号未静止" : null }.Where(s => s is not null));
}

/// <summary>Immutable decisions and quality metrics; all selected responses share the same accepted impacts.</summary>
public sealed class SignalImpactReview
{
    public const int MaximumCandidates = 100;
    public SignalImpactReview(SignalImpactSettings settings, IReadOnlyList<int> responses, IReadOnlyList<SignalImpactCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(settings); ArgumentNullException.ThrowIfNull(responses); ArgumentNullException.ThrowIfNull(candidates);
        if (responses.Count is < 1 or > 63 || responses.Distinct().Count() != responses.Count || candidates.Count > MaximumCandidates ||
            candidates.Any(c => c is null || c.TriggerSample < 0 || c.AdditionalTriggers < 0 || ((int)c.Flags & ~31) != 0 ||
                !double.IsFinite(c.WorstTailRatio) || c.WorstTailRatio < 0 || !double.IsFinite(c.WorstPreTriggerRatio) || c.WorstPreTriggerRatio < 0 ||
                c.SampleFingerprint is null || c.SampleFingerprint.Length != 64 || c.SampleFingerprint.Any(x => !Uri.IsHexDigit(x)) ||
                !Enum.IsDefined(c.Decision) || c.Reason is null || c.Reason.Length > 500 ||
                (c.Decision == ImpactDecision.Rejected ? string.IsNullOrWhiteSpace(c.Reason) : c.Reason.Length != 0) ||
                (c.Decision == ImpactDecision.Accepted && !c.CanAccept) ||
                ((c.AdditionalTriggers > 0) != c.Flags.HasFlag(SignalImpactFlags.DoubleImpact))))
            throw new ArgumentException("敲击候选、质量指标或复核决定无效；异常片段不能接受。");
        Settings = settings; Responses = Array.AsReadOnly(responses.ToArray()); Candidates = Array.AsReadOnly(candidates.ToArray());
    }
    public SignalImpactSettings Settings { get; }
    public IReadOnlyList<int> Responses { get; }
    public IReadOnlyList<SignalImpactCandidate> Candidates { get; }
    public int AcceptedCount => Candidates.Count(c => c.Decision == ImpactDecision.Accepted);
    public void Validate(SignalAnalysisOptions options, int channelCount)
    {
        Settings.Validate(options);
        if (options.Calibrations is null || Responses.Any(c => c < 0 || c >= channelCount || c == options.Channel || options.Calibrations.ForChannel(c).Kind != SignalSensorKind.Acceleration))
            throw new ArgumentException("敲击复核响应与通道换算不一致。");
        long previousEnd = long.MinValue;
        foreach (var c in Candidates)
        {
            var start = c.TriggerSample - Settings.PreTriggerSamples;
            var incomplete = start < options.StartSample || start > options.StartSample + options.SampleCount - options.SegmentLength;
            if (c.TriggerSample < options.StartSample || c.TriggerSample >= options.StartSample + options.SampleCount || start < previousEnd ||
                incomplete != c.Flags.HasFlag(SignalImpactFlags.Incomplete) ||
                (c.WorstTailRatio > Settings.TailRatioLimit) != c.Flags.HasFlag(SignalImpactFlags.Tail) ||
                (c.WorstPreTriggerRatio > Settings.PreTriggerRatioLimit) != c.Flags.HasFlag(SignalImpactFlags.PreTrigger))
                throw new ArgumentException("敲击位置、质量标记或选区不一致。");
            previousEnd = start + options.SegmentLength;
        }
    }
}
