using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace ModalTesting.Core.Acquisition;

public enum SpectralWindow { Rectangular, PeriodicHann }

public sealed record SpectralOptions
{
    public SpectralOptions(SpectralWindow window = SpectralWindow.Rectangular, bool removePreTriggerMean = true)
    {
        if (!Enum.IsDefined(window)) throw new ArgumentException("不支持的窗函数。");
        Window = window; RemovePreTriggerMean = removePreTriggerMean;
    }
    public SpectralWindow Window { get; }
    public bool RemovePreTriggerMean { get; }
    public static SpectralOptions Default { get; } = new();
}

/// <summary>One-sided, ensemble-averaged spectral densities in SI units per Hz.</summary>
public readonly record struct SpectralDensity(double Force, double Response, Complex Cross);
public sealed record SpectralBin(double FrequencyHz, SpectralDensity Density, Complex? H1, double? Coherence)
{
    public double? Magnitude => H1?.Magnitude;
    public double? PhaseDegrees => H1 is { } value && value != Complex.Zero ? value.Phase * 180 / Math.PI : null;
    public double? Real => H1?.Real;
    public double? Imaginary => H1?.Imaginary;
    public string Availability => H1 is null ? "力谱不足" : Coherence is null ? "H1 有效；相干不可用" : "有效";
}

/// <summary>Immutable derived result tied to an exact set of accepted raw records.</summary>
public sealed class SpectralAnalysis
{
    public const string Algorithm = "impact-h1-v1";
    public const double RelativeForceFloor = 1e-8;
    private readonly ImpactRecord[] inputs;

    public SpectralAnalysis(AcquisitionSession session, SpectralOptions options, IEnumerable<SpectralDensity> densities)
    {
        ArgumentNullException.ThrowIfNull(options); ArgumentNullException.ThrowIfNull(densities);
        inputs = AcceptedInputs(session);
        Options = options; Settings = inputs[0].Settings;
        RecordIds = Array.AsReadOnly(inputs.Select(r => r.Id).ToArray());
        InputFingerprint = Fingerprint(inputs, options);
        var count = Settings.SampleCount / 2 + 1;
        var values = densities.Take(count + 1).ToArray();
        if (values.Length != count) throw new ArgumentException("谱点数与记录长度不符。");
        foreach (var value in values)
        {
            var bound = Math.Sqrt(value.Force) * Math.Sqrt(value.Response);
            if (!double.IsFinite(value.Force) || !double.IsFinite(value.Response) || value.Force < 0 || value.Response < 0 ||
                !double.IsFinite(value.Cross.Magnitude) || value.Cross.Magnitude > bound * (1 + 1e-8))
                throw new ArgumentException("自谱或互谱无效，或不满足谱矩阵的物理约束。");
        }
        var maximumForce = values.Max(v => v.Force);
        var bins = values.Select((density, index) =>
        {
            Complex? h1 = density.Force > maximumForce * RelativeForceFloor && density.Force > 0
                ? density.Cross / density.Force : null;
            if (h1 is { } h && !double.IsFinite(h.Magnitude)) throw new ArgumentException("频响计算超出数值范围。");
            double? coherence = h1 is not null && inputs.Length >= 2 && density.Response > 0
                ? Math.Clamp(Math.Pow(density.Cross.Magnitude / Math.Sqrt(density.Force) / Math.Sqrt(density.Response), 2), 0, 1) : null;
            return new SpectralBin(index * (double)Settings.SampleRateHz / Settings.SampleCount, density, h1, coherence);
        }).ToArray();
        Bins = Array.AsReadOnly(bins);
        var warnings = new List<string>();
        if (inputs.Length == 1) warnings.Add("只有 1 条已接受记录：相干不可用，请增加独立敲击后重新计算。");
        if (inputs.Any(r => r.Origin == CaptureOrigin.Simulation))
            warnings.Add("包含模拟记录：重复确定性信号的相干可等于 1，不能据此判断实测质量。");
        if (inputs.Any(r => r.HasPossibleDoubleImpact)) warnings.Add("已接受记录中存在疑似连击，请复核时域波形。");
        if (options.Window == SpectralWindow.PeriodicHann)
            warnings.Add("Hann 窗同时作用于力和响应，可能改变瞬态频响；敲击默认使用矩形窗，并检查响应是否充分衰减。");
        if (bins.Any(b => b.H1 is null)) warnings.Add("低于力谱峰值 −80 dB 的频点已屏蔽；此门限不是传感器噪声标定。");
        Warnings = warnings.AsReadOnly();
    }

    public SpectralOptions Options { get; }
    public AcquisitionSettings Settings { get; }
    public IReadOnlyList<Guid> RecordIds { get; }
    public string InputFingerprint { get; }
    public IReadOnlyList<SpectralBin> Bins { get; }
    public IReadOnlyList<string> Warnings { get; }
    public int AverageCount => inputs.Length;
    public double ResolutionHz => (double)Settings.SampleRateHz / Settings.SampleCount;
    public bool Matches(AcquisitionSession session) => inputs.SequenceEqual(session.Entries
        .Where(e => e.Decision == ImpactDecision.Accepted).Select(e => e.Record));

    private static string Fingerprint(ImpactRecord[] records, SpectralOptions options)
    {
        using var hash = SHA256.Create();
        using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Algorithm); writer.Write((int)options.Window); writer.Write(options.RemovePreTriggerMean); writer.Write(records.Length);
        foreach (var record in records)
        {
            var s = record.Settings;
            writer.Write(record.Id.ToByteArray()); writer.Write(record.CapturedUtc.Ticks); writer.Write((int)record.Origin);
            writer.Write(record.Source); writer.Write(record.StartSample);
            writer.Write(s.SampleRateHz); writer.Write(s.SampleCount); writer.Write(s.PreTriggerSamples); writer.Write(s.TriggerNewtons);
            foreach (var channel in new[] { s.Force, s.Response })
            {
                writer.Write(channel.Name); writer.Write(channel.Point); writer.Write(channel.Direction); writer.Write((int)channel.Quantity);
                writer.Write(channel.VoltsPerUnit); writer.Write(channel.RangeVolts);
            }
            foreach (var sample in record.Samples) { writer.Write(sample.ForceVolts); writer.Write(sample.ResponseVolts); }
        }
        writer.Flush(); stream.FlushFinalBlock(); return Convert.ToHexString(hash.Hash!);
    }

    public static ImpactRecord[] AcceptedInputs(AcquisitionSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var records = session.Entries.Where(e => e.Decision == ImpactDecision.Accepted).Select(e => e.Record).ToArray();
        if (records.Length == 0) throw new ArgumentException("请先接受至少一条敲击记录。");
        var first = records[0].Settings;
        foreach (var record in records)
        {
            var number = session.Entries.Select(e => e.Record.Id).ToList().IndexOf(record.Id) + 1;
            if (record.HasOverload) throw new ArgumentException($"第 {number} 条已接受记录存在过载，请拒绝或撤销接受后再计算。");
            var s = record.Settings;
            if (s.SampleRateHz != first.SampleRateHz || s.SampleCount != first.SampleCount || s.PreTriggerSamples != first.PreTriggerSamples ||
                s.Force.Point != first.Force.Point || s.Force.Direction != first.Force.Direction ||
                s.Response.Point != first.Response.Point || s.Response.Direction != first.Response.Direction)
                throw new ArgumentException($"第 {number} 条已接受记录的采样率、长度、预触发或测点方向不一致。当前一次只处理一组，请将其他组撤销接受。");
        }
        return records;
    }
}
