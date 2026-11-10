namespace ModalTesting.Core.Signals;

// Only a reference and processing parameters are persisted; results are recomputed from the archived raw file.
public sealed record SignalBackgroundReference(Guid RecordId, SignalAnalysisOptions Options);
public sealed record SignalBackgroundState(SignalBackgroundReference? Reference, double MinimumHz = 47, double MaximumHz = 53)
{
    public void Validate(ProjectSignals? signals)
    {
        if (!double.IsFinite(MinimumHz) || !double.IsFinite(MaximumHz) || MinimumHz < 0 || MinimumHz >= MaximumHz || MaximumHz > 51200)
            throw new ArgumentException("背景诊断频段须在 0—51200 Hz 内，终点大于起点。");
        if (Reference is not { } reference) return;
        var record = signals?.Records.SingleOrDefault(r => r.Record.Id == reference.RecordId)?.Record;
        if (record is null || reference.Options?.Calibrations is null)
            throw new ArgumentException("静置基线缺少匹配的工程记录或换算设置。");
        reference.Options.Validate(record.Samples, record.Draft.Inputs().Count);
    }
}

public sealed record SignalBackgroundMetrics(double AcRmsVolts, double AcRms, double? DominantHz,
    SignalBandPower Band, double BandRmsVolts, string Unit, IReadOnlyList<string> Notes);
public sealed record SignalBackgroundCheck(string Name, string Status, string Detail, bool BlocksComparison);
public sealed record SignalBackgroundComparison(IReadOnlyList<SignalBackgroundCheck> Checks, double? AcRmsChangePercent,
    double? BandRmsChangePercent)
{
    public bool Compatible => !Checks.Any(c => c.BlocksComparison);
}
