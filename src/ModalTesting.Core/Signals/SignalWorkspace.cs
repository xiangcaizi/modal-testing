namespace ModalTesting.Core.Signals;

// Draft text is intentionally allowed to be incomplete; formal recipes use validated numeric options.
public sealed record SignalCalibrationInput(SignalSensorKind Kind, string Sensitivity,
    SignalSensitivityUnit SensitivityUnit, SignalOutputUnit OutputUnit)
{
    public void ValidateShape()
    {
        if (Sensitivity is null || Sensitivity.Length > 512) throw new FormatException("灵敏度草稿过长。");
        new SignalCalibration(Kind, 1, SensitivityUnit, OutputUnit).Validate();
    }
}

public sealed record SignalAnalysisDraft(int Channel, string StartSeconds, string EndSeconds, string SegmentLength,
    int OverlapPercent, SignalWindow Window, bool RemoveMean, int Curve,
    SignalCalibrationInput Channel1, SignalCalibrationInput Channel2)
{
    public void ValidateShape()
    {
        if (Channel is < 0 or > 1 || Curve is < 0 or > 2 || OverlapPercent is not (0 or 50 or 75) || !Enum.IsDefined(Window) ||
            new[] { StartSeconds, EndSeconds, SegmentLength }.Any(s => s is null || s.Length > 512) || Channel1 is null || Channel2 is null)
            throw new FormatException("分析草稿结构无效。");
        Channel1.ValidateShape(); Channel2.ValidateShape();
    }
}

public sealed record SignalRecentRecord(string Path, Guid Id, long Samples, double RateHz, SignalCompletion Completion,
    DateTimeOffset StartedUtc, SignalOrigin Origin, string Note, SignalAnalysisDraft Draft,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SignalRegionGroup? Regions = null)
{
    public bool Matches(ISignalReader reader) => reader.Header.Id == Id && reader.SampleCount == Samples &&
        reader.Header.ActualRateHz == RateHz && reader.Footer.Completion == Completion &&
        reader.Header.StartedUtc == StartedUtc && reader.Header.Origin == Origin;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Path) || Path.Length > 4096 || !System.IO.Path.IsPathFullyQualified(Path) ||
            Id == Guid.Empty || Samples < 0 || !double.IsFinite(RateHz) || RateHz <= 0 ||
            !Enum.IsDefined(Completion) || !Enum.IsDefined(Origin) || Note is null || Note.Length > 2000 || Draft is null)
            throw new FormatException("最近记录信息无效。");
        Draft.ValidateShape();
        Regions?.Validate(Samples, RateHz);
    }
}

public sealed record SignalWorkspace(string Format, int Version, Guid? ActiveId, SignalRecentRecord[] Records)
{
    public const int MaximumRecords = 30;
    public static SignalWorkspace Empty => new("modal-testing-signal-workspace", 3, null, []);
    public void Validate()
    {
        if (Format != Empty.Format || Version is not (1 or 2 or 3) || Records is null || Records.Length > MaximumRecords ||
            Records.Any(r => r is null) || Records.Select(r => r.Id).Distinct().Count() != Records.Length ||
            Records.Select(r => r.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Records.Length ||
            ActiveId is { } id && !Records.Any(r => r.Id == id))
            throw new FormatException("信号工作区版本或结构无效。");
        foreach (var record in Records) record.Validate();
        if (Version == 1 && Records.Any(r => r.Regions is not null)) throw new FormatException("旧工作区版本不支持区段集合。");
        if (Version < 3 && Records.Any(r => r.Regions?.Band is not null)) throw new FormatException("旧工作区版本不支持频段设置。");
    }
}
