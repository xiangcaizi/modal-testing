using System.Numerics;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Models;

public enum UnitOrigin { FileHeader, UserSelection, Derived }

public readonly record struct FrfSample(double FrequencyHz, Complex Value)
{
    public double Magnitude => Value.Magnitude;
    // The phase of a zero complex response is undefined.
    public double PhaseDegrees => Value == Complex.Zero ? double.NaN : Value.Phase * 180 / Math.PI;
}

/// <summary>Immutable samples in SI, with the original values and unit provenance retained.</summary>
public sealed class FrequencyResponse
{
    public FrequencyResponse(IEnumerable<FrfSample> samples, FrfUnit sourceUnit, UnitOrigin unitOrigin, string source)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(sourceUnit);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (!Enum.IsDefined(unitOrigin))
            throw new ArgumentOutOfRangeException(nameof(unitOrigin));

        var original = samples.ToArray();
        if (original.Length < 2)
            throw new ArgumentException("频响数据至少需要两个频率点。", nameof(samples));

        var normalized = new FrfSample[original.Length];
        for (var i = 0; i < original.Length; i++)
        {
            var point = original[i];
            if (!double.IsFinite(point.FrequencyHz) || point.FrequencyHz < 0 ||
                (i > 0 && point.FrequencyHz <= original[i - 1].FrequencyHz))
                throw new ArgumentException($"第 {i + 1} 个数据点的频率必须有限、非负且严格递增。", nameof(samples));
            if (!double.IsFinite(point.Magnitude))
                throw new ArgumentException($"第 {i + 1} 个数据点的频响及幅值必须为有限数。", nameof(samples));

            var value = point.Value * sourceUnit.ScaleToSi;
            if (!double.IsFinite(value.Magnitude) ||
                (point.Value.Real != 0 && value.Real == 0) ||
                (point.Value.Imaginary != 0 && value.Imaginary == 0))
                throw new ArgumentException($"第 {i + 1} 个数据点的单位换算超出数值范围。", nameof(samples));
            normalized[i] = new FrfSample(point.FrequencyHz, value);
        }

        OriginalSamples = Array.AsReadOnly(original);
        Samples = Array.AsReadOnly(normalized);
        SourceUnit = sourceUnit;
        UnitOrigin = unitOrigin;
        Source = source;
    }

    public IReadOnlyList<FrfSample> OriginalSamples { get; }
    public IReadOnlyList<FrfSample> Samples { get; }
    public FrfUnit SourceUnit { get; }
    public UnitOrigin UnitOrigin { get; }
    public string Source { get; }
    public double MinimumFrequencyHz => Samples[0].FrequencyHz;
    public double MaximumFrequencyHz => Samples[^1].FrequencyHz;
}
