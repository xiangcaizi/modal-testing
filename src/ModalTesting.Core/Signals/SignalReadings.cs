namespace ModalTesting.Core.Signals;

/// <summary>Heuristics on unmodified voltage samples, independent of calibration, windows and mean removal.</summary>
public sealed record SignalQuality(long Count, double RangeVolts, double MinimumVolts, double MaximumVolts,
    double MeanVolts, double AcRmsVolts, double AbsolutePeakVolts, long PeakSample,
    long NearLimitCount, long OverloadCount, long? FirstOverloadSample, long? LastOverloadSample)
{
    public const double NearLimitFraction = .98;
    public double RangeUsagePercent => AbsolutePeakVolts / RangeVolts * 100;
    public bool IsConstant => MinimumVolts == MaximumVolts;
    public bool HasDominantOffset => !IsConstant && Math.Abs(MeanVolts) >= Math.Max(AcRmsVolts, RangeVolts * 1e-9);
}

public sealed record SignalPeak(int Bin, double FrequencyHz, double Value);
public sealed record SignalTimeReading(long Sample, double Seconds, double Volts, double Value);
public sealed record SignalFrequencyReading(int Bin, double FrequencyHz, double Value);
