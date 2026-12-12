using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Signals;

/// <summary>One reference/response pair from a continuous recording, with the exact analysis calibration.</summary>
public sealed record SignalTransferSource(SignalHeader Header, SignalFooter Footer, SignalAnalysisOptions Options,
    int ResponseChannel, string SampleFingerprint, long ReferenceOverloads, long ResponseOverloads,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SignalImpactReview? Impacts = null)
{
    public long AverageCount => Impacts?.AcceptedCount ?? 1 + (Options.SampleCount - Options.SegmentLength) / (Options.SegmentLength * (100 - Options.OverlapPercent) / 100);
    public long UnusedTailSamples => Impacts is null ? Options.SampleCount - (Options.SegmentLength + (AverageCount - 1) * Options.SegmentLength * (100 - Options.OverlapPercent) / 100) : 0;
    // Methods keep display text out of serialized source metadata and its existing fingerprint.
    public string DescribeAverages() => Impacts is null ? $"{AverageCount} 段 Welch 平均" : $"{AverageCount} 次敲击平均";
    public string DescribeProcessing() => Impacts is null
        ? $"{(Options.Window == SignalWindow.Hann ? "Hann 窗" : "矩形窗")}；重叠 {Options.OverlapPercent}%；{(Options.RemoveMean ? "逐段去均值" : "保留均值")}"
        : $"矩形窗；无重叠；逐次扣除预触发 {Impacts.Settings.PreTriggerSamples} 点均值";
    public string SingleAverageAdvice() => Impacts is null
        ? "只有一个 Welch 分段，相干不可用；增加选段长度或减少分段点数后重算（减少点数会降低频率分辨率）。"
        : "只有一次已接受敲击，相干不可用；需复核并接受更多独立敲击后重算，仅延长静置记录不会增加敲击次数。";
    public void Validate()
    {
        if (Header is null || Footer is null || Options is null) throw new ArgumentException("H1 来源不完整。");
        Options.Validate(Footer.SampleCount, Header.Channels.Count);
        if (Impacts is { } impacts)
        {
            impacts.Validate(Options, Header.Channels.Count);
            if (impacts.AcceptedCount == 0 || !impacts.Responses.Contains(ResponseChannel) || ReferenceOverloads != 0 || ResponseOverloads != 0)
                throw new ArgumentException("敲击 H1 必须来自已接受且无过载的片段。");
        }
        if (ResponseChannel < 0 || ResponseChannel >= Header.Channels.Count || ResponseChannel == Options.Channel ||
            Options.CalibrationForChannel().Kind != SignalSensorKind.Force || Options.Calibrations!.ForChannel(ResponseChannel).Kind != SignalSensorKind.Acceleration)
            throw new ArgumentException("H1 需要一个力参考通道和不同的加速度响应通道，请先设置各通道灵敏度。");
        if (SampleFingerprint is null || SampleFingerprint.Length != 64 || SampleFingerprint.Any(c => !Uri.IsHexDigit(c)) ||
            ReferenceOverloads < 0 || ReferenceOverloads > Options.SampleCount || ResponseOverloads < 0 || ResponseOverloads > Options.SampleCount ||
            !Enum.IsDefined(Footer.Completion) || Footer.FinishedUtc < Header.StartedUtc)
            throw new ArgumentException("H1 来源指纹或记录状态无效。");
    }
    public SignalChannelSetup? Setup(int channel) => Header.Configuration?.ForPhysicalChannel(Header.Channels[channel].PhysicalChannel);
}

public sealed class SignalTransferSpectrum
{
    public const string Algorithm = "continuous-welch-h1-v1";
    public const string ImpactAlgorithm = "recorded-impact-ensemble-h1-v1";
    public string AlgorithmId => Source.Impacts is null ? Algorithm : ImpactAlgorithm;
    public const double RelativeForceFloor = 1e-8;
    public SignalTransferSpectrum(SignalTransferSource source, IEnumerable<SpectralDensity> densities)
    {
        source.Validate(); Source = source;
        var n = source.Options.SegmentLength;
        var values = densities.Take(n / 2 + 2).ToArray();
        if (values.Length != n / 2 + 1) throw new ArgumentException("H1 谱点数与分段长度不符。");
        foreach (var d in values)
            if (!double.IsFinite(d.Force) || !double.IsFinite(d.Response) || d.Force < 0 || d.Response < 0 ||
                !double.IsFinite(d.Cross.Magnitude) || d.Cross.Magnitude > Math.Sqrt(d.Force) * Math.Sqrt(d.Response) * (1 + 1e-8))
                throw new ArgumentException("H1 自谱或互谱无效。");
        var floor = values.Max(d => d.Force) * RelativeForceFloor;
        Bins = Array.AsReadOnly(values.Select((d, k) =>
        {
            Complex? h = d.Force > floor && d.Force > 0 ? d.Cross / d.Force : null;
            if (h is { } value && !double.IsFinite(value.Magnitude)) throw new ArgumentException("H1 超出数值范围。");
            double? coherence = h is not null && source.AverageCount >= 2 && d.Response > 0
                ? Math.Clamp(Math.Pow(d.Cross.Magnitude / Math.Sqrt(d.Force) / Math.Sqrt(d.Response), 2), 0, 1) : null;
            return new SpectralBin(k * source.Header.ActualRateHz / n, d, h, coherence);
        }).ToArray());
        var warnings = new List<string>();
        if (source.AverageCount == 1) warnings.Add(source.SingleAverageAdvice());
        if (source.Impacts is null && source.Options.OverlapPercent > 0) warnings.Add("重叠分段并非独立试验次数，相干高不等于测量准确。");
        if (source.Header.Origin == SignalOrigin.Simulation) warnings.Add("模拟数据，不能作为实测精度证据。");
        if (source.Footer.Completion == SignalCompletion.Interrupted) warnings.Add("中断记录：只使用已保存且校验通过的连续部分。");
        if (source.ReferenceOverloads + source.ResponseOverloads > 0) warnings.Add("选段存在疑似过载，禁止将此结果用于模态拟合。");
        if (Bins.Any(b => b.H1 is null)) warnings.Add("力谱低于峰值 −80 dB 的频点保留为空；不插值或补零。");
        warnings.Add(source.Impacts is null ? "按连续信号 Welch 分段计算；敲击瞬态需另行检查触发、窗及响应衰减。" :
            $"敲击复核：{source.Impacts.Candidates.Count} 个候选中接受 {source.AverageCount} 次；矩形窗，逐段扣除预触发均值。质量阈值是辅助筛查，不代表实测精度保证。");
        Warnings = warnings.AsReadOnly();
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
        writer.Write(AlgorithmId); writer.Write(JsonSerializer.Serialize(source));
        foreach (var d in values) { writer.Write(d.Force); writer.Write(d.Response); writer.Write(d.Cross.Real); writer.Write(d.Cross.Imaginary); }
        writer.Flush(); Fingerprint = Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        Quality = new(this);
    }
    public SignalTransferSource Source { get; }
    public IReadOnlyList<SpectralBin> Bins { get; }
    public IReadOnlyList<string> Warnings { get; }
    public string Fingerprint { get; }
    public SignalTransferQuality Quality { get; }
    public SignalTransferBandStatistics StatisticsForBand(double minimumHz, double maximumHz)
    {
        if (!double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) || minimumHz < 0 || minimumHz >= maximumHz)
            throw new ArgumentException("统计频段须为非负、有限且递增的区间。");
        return SignalTransferBandStatistics.Calculate(Bins.Where(b => b.FrequencyHz >= minimumHz && b.FrequencyHz <= maximumHz));
    }
}

/// <summary>An explicitly selected, gap-free positive-frequency band converted to receptance.</summary>
public sealed class SignalTransferInput
{
    public const string Conversion = "continuous-accelerance-to-receptance-v1";
    public SignalTransferInput(SignalTransferSpectrum spectrum, double minimumHz, double maximumHz)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        if (!double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) || minimumHz <= 0 || minimumHz >= maximumHz || maximumHz > spectrum.Bins[^1].FrequencyHz)
            throw new ArgumentException("模态频段须为记录频率范围内的正频率区间。");
        if (spectrum.Source.ReferenceOverloads + spectrum.Source.ResponseOverloads > 0) throw new ArgumentException("选段存在疑似过载，请重新选择时间段或重新采集。");
        var bins = spectrum.Bins.Where(b => b.FrequencyHz >= minimumHz && b.FrequencyHz <= maximumHz).ToArray();
        if (bins.Length < 12 || bins.Any(b => b.H1 is null)) throw new ArgumentException("所选频段须至少有 12 个连续有效 H1 频点；力谱缺口不能补零，请缩小频段。");
        Spectrum = spectrum; MinimumHz = minimumHz; MaximumHz = maximumHz;
        var s = spectrum.Source;
        Response = new(bins.Select(b => new FrfSample(b.FrequencyHz, -b.H1!.Value / Math.Pow(2 * Math.PI * b.FrequencyHz, 2))),
            FrfUnit.MetresPerNewton, UnitOrigin.Derived,
            $"{(s.Impacts is null ? "连续记录 H1" : "敲击分段 H1")} · {s.Header.Channels[s.ResponseChannel].Name} / {s.Header.Channels[s.Options.Channel].Name} · {s.Header.Id} · {spectrum.Fingerprint}");
    }
    public SignalTransferSpectrum Spectrum { get; }
    public double MinimumHz { get; }
    public double MaximumHz { get; }
    public FrequencyResponse Response { get; }
}
