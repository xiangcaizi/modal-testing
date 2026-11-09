namespace ModalTesting.Core.Signals;

public sealed record ProjectSignalAnalysis(string Algorithm, SignalAnalysisOptions Options)
{
    public const string CurrentAlgorithm = "signal-fft-welch-v1";
}

// Paths are absolute in memory. The storage layer writes paths relative to the project.
public sealed record ProjectSignalRecord(SignalRecentRecord Record, string? Sha256 = null, ProjectSignalAnalysis? Analysis = null, string Name = "")
{
    public void Validate()
    {
        if (Record is null || Name is null || Name.Length > 256 || Name.Any(char.IsControl)) throw new ArgumentException("工程信号记录或名称无效。");
        Record.Validate();
        if (Record.StartedUtc == default || Record.StartedUtc.Offset != TimeSpan.Zero ||
            !Acquisition.VoltageCaptureSettings.ValidRate(Record.RateHz) ||
            Sha256 is not null && (Sha256.Length != 64 || Sha256.Any(c => !Uri.IsHexDigit(c))))
            throw new ArgumentException("工程信号的时间、采样率或文件摘要无效。");
        if (Analysis is { } analysis)
        {
            if (analysis.Algorithm != ProjectSignalAnalysis.CurrentAlgorithm || analysis.Options?.Calibrations is null)
                throw new ArgumentException("不支持此信号分析算法。");
            analysis.Options.Validate(Record.Samples, Record.Draft.Inputs().Count);
            var draft = Record.Draft;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            if (!double.TryParse(draft.StartSeconds, System.Globalization.NumberStyles.Float, culture, out var start) ||
                !double.TryParse(draft.EndSeconds, System.Globalization.NumberStyles.Float, culture, out var end) ||
                !int.TryParse(draft.SegmentLength, System.Globalization.NumberStyles.Integer, culture, out var length))
                throw new ArgumentException("已保存分析的草稿数值无效。");
            var range = SignalSampleRange.FromSeconds(start, end, Record.RateHz, Record.Samples);
            var calibrations = draft.Inputs().Select(c => new SignalCalibration(c.Kind,
                c.Kind == SignalSensorKind.Voltage ? 1 : double.Parse(c.Sensitivity, culture), c.SensitivityUnit, c.OutputUnit)).ToArray();
            var expected = new SignalAnalysisOptions(draft.Channel, range.Start, range.Count, length, draft.OverlapPercent, draft.Window, draft.RemoveMean);
            if (analysis.Options with { Calibrations = null } != expected ||
                !Enumerable.Range(0, calibrations.Length).Select(i => analysis.Options.Calibrations!.ForChannel(i)).SequenceEqual(calibrations))
                throw new ArgumentException("上次分析与当前草稿参数不一致。");
        }
    }
}

public sealed class ProjectSignals
{
    public const int MaximumRecords = 128;
    public ProjectSignals(Guid? activeId, IReadOnlyList<ProjectSignalRecord> records)
    {
        if (records is null || records.Count > MaximumRecords || records.Any(r => r is null))
            throw new ArgumentException("工程最多包含 128 份信号记录。");
        foreach (var record in records) record.Validate();
        if (records.Select(r => r.Record.Id).Distinct().Count() != records.Count ||
            records.Select(r => r.Record.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != records.Count ||
            activeId is { } id && !records.Any(r => r.Record.Id == id))
            throw new ArgumentException("工程信号身份、路径重复或活动记录不存在。");
        ActiveId = activeId; Records = Array.AsReadOnly(records.ToArray());
    }
    public Guid? ActiveId { get; }
    public IReadOnlyList<ProjectSignalRecord> Records { get; }
}
