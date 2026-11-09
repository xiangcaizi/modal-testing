using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Signals;

public sealed record SignalRegion(Guid Id, string Name, string Note, SignalAnalysisOptions Options, bool Compare)
{
    public void Validate(long samples)
    {
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(Name) || Name.Length > 80 || Name != Name.Trim() || Name.Any(char.IsControl) ||
            Note is null || Note.Length > 1000 || Options?.Calibrations is null)
            throw new FormatException("区段需要唯一标识、1—80 字名称、最多 1000 字备注及完整换算参数。");
        Options.Validate(samples);
    }
}

public sealed record SignalRegionGroup(Guid? ActiveId, SignalRegion[] Regions,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SignalFrequencyBand? Band = null)
{
    public const int MaximumRegions = 16;
    public void Validate(long samples, double? rateHz = null)
    {
        if (Regions is null || Regions.Length > MaximumRegions || Regions.Any(r => r is null) ||
            Regions.Select(r => r.Id).Distinct().Count() != Regions.Length ||
            Regions.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Regions.Length ||
            ActiveId is { } id && !Regions.Any(r => r.Id == id))
            throw new FormatException("区段集合最多包含 16 个名称和标识不重复的区段。");
        foreach (var region in Regions) region.Validate(samples);
        if (Regions.Select(r => r.Options.Channel).Distinct().Count() > 1)
            throw new FormatException("同一分析集合仅支持同一通道的区段。");
        Band?.Validate(rateHz);
        if (Band?.ReferenceId is { } reference && !Regions.Any(r => r.Id == reference && r.Compare))
            throw new FormatException("频段参考须为已勾选的区段。");
    }
}

public sealed record SignalRecordingIdentity(Guid Id, long Samples, double RateHz, SignalCompletion Completion,
    DateTimeOffset StartedUtc, SignalOrigin Origin,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? ChannelCount = null)
{
    public static SignalRecordingIdentity From(ISignalReader reader) => new(reader.Header.Id, reader.SampleCount,
        reader.Header.ActualRateHz, reader.Footer.Completion, reader.Header.StartedUtc, reader.Header.Origin, reader.Header.Channels.Count == 2 ? null : reader.Header.Channels.Count);
    public bool Matches(ISignalReader reader) => this == From(reader);
    public void Validate()
    {
        if (ChannelCount is < 1 or > 64 || Id == Guid.Empty || Samples < 256 || !VoltageCaptureSettings.ValidRate(RateHz) || !Enum.IsDefined(Completion) ||
            StartedUtc == default || StartedUtc.Offset != TimeSpan.Zero || !Enum.IsDefined(Origin))
            throw new FormatException("区段集合的原始记录身份无效。");
    }
}

// Portable parameters, not raw data or a trusted cache of numerical results.
public sealed record SignalRegionCollection(string Format, int Version, string RecordingFile,
    SignalRecordingIdentity Identity, SignalRegionGroup Group)
{
    public void Validate()
    {
        if (Format != "modal-testing-signal-regions" || Version is not (1 or 2 or 3) || string.IsNullOrWhiteSpace(RecordingFile) ||
            RecordingFile.Length > 4096 || Identity is null || Group is null || Group.Regions is not { Length: > 0 })
            throw new FormatException("分析集合版本或结构无效。");
        Identity.Validate(); Group.Validate(Identity.Samples, Identity.RateHz);
        if (Version == 1 && Group.Band is not null) throw new FormatException("旧集合版本不支持频段设置。");
        if (Version < 3 && (Identity.ChannelCount is not null || Group.Regions.Any(r => r.Options.Calibrations?.Channels is not null)))
            throw new FormatException("旧集合版本不支持通道列表。");
        foreach (var region in Group.Regions) region.Options.Validate(Identity.Samples, Identity.ChannelCount ?? 2);
    }
}

public sealed record SignalRegionResult(SignalRegion Region, SignalAnalysisResult Result);

public static class SignalRegionComparison
{
    public static bool SameSettings(SignalAnalysisOptions a, SignalAnalysisOptions b) => a.Channel == b.Channel &&
        a.SegmentLength == b.SegmentLength && a.Window == b.Window && a.OverlapPercent == b.OverlapPercent &&
        a.RemoveMean == b.RemoveMean && a.CalibrationForChannel() == b.CalibrationForChannel();

    public static void Validate(IReadOnlyList<SignalRegionResult> rows)
    {
        if (rows.Count is < 2 or > 4 || rows.Select(r => r.Region.Id).Distinct().Count() != rows.Count)
            throw new ArgumentException("请选择 2—4 个不同区段进行比较。");
        var first = rows[0].Result;
        foreach (var row in rows)
        {
            row.Region.Validate(row.Result.Footer.SampleCount);
            if (row.Region.Options != row.Result.Options)
                throw new ArgumentException("区段参数已经变化，请重新计算后比较。");
            if (row.Result.Header.Id != first.Header.Id || row.Result.Header.StartedUtc != first.Header.StartedUtc ||
                row.Result.Header.Origin != first.Header.Origin || row.Result.Header.ActualRateHz != first.Header.ActualRateHz ||
                row.Result.Footer.SampleCount != first.Footer.SampleCount || row.Result.Footer.Completion != first.Footer.Completion ||
                !SameSettings(first.Options, row.Result.Options))
                throw new ArgumentException("比较需要同一记录、通道、灵敏度、单位及 FFT/Welch 参数。");
        }
    }
}
