namespace ModalTesting.Core.Signals;

public enum SignalWindow { Rectangular, Hann }
public sealed record SignalAnalysisOptions(int Channel, long StartSample, long SampleCount, int SegmentLength,
    int OverlapPercent, SignalWindow Window, bool RemoveMean, SignalCalibrationSet? Calibrations = null)
{
    public SignalCalibration CalibrationForChannel() => (Calibrations ?? SignalCalibrationSet.Voltage).ForChannel(Channel);
    public void Validate(long totalSamples, int? channelCount = null)
    {
        var count = Calibrations?.Count ?? 2;
        if (channelCount is { } expected && expected != count) throw new ArgumentException("换算设置的通道数量与原始记录不一致。");
        if (Channel < 0 || Channel >= count || StartSample < 0 || SampleCount < SegmentLength || StartSample > totalSamples - SampleCount ||
            SegmentLength is < 256 or > 65536 || (SegmentLength & (SegmentLength - 1)) != 0 ||
            OverlapPercent is not (0 or 50 or 75) || !Enum.IsDefined(Window))
            throw new ArgumentException("请选择记录内的时间段，至少包含一个 FFT 分段；FFT 点数为 256—65536 的 2 次幂，重叠为 0、50 或 75%。");
        Calibrations?.Validate();
    }
}
public sealed record SignalStatistics(long Count, double Mean, double Minimum, double Maximum, double Rms, double StandardDeviation)
{
    public double PeakToPeak => Maximum - Minimum;
}
public sealed record SignalTimePoint(double Seconds, double Value);
public sealed record SignalSpectrumPoint(double FrequencyHz, double FftPeakAmplitude, double PowerSpectrum, double PowerDensity);
public sealed record SignalAnalysisResult(SignalHeader Header, SignalFooter Footer, SignalAnalysisOptions Options, SignalStatistics Statistics,
    IReadOnlyList<SignalTimePoint> Waveform, IReadOnlyList<SignalSpectrumPoint> Spectrum, long AverageCount, long UnusedTailSamples, SignalQuality? Quality = null);
public sealed record SignalAnalysisRecipe(string Format, int Version, string RecordingFile, Guid RecordingId,
    long RecordingSamples, double ActualRateHz, SignalCompletion Completion, SignalAnalysisOptions Options);
