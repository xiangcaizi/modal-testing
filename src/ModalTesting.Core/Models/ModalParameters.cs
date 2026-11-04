using ModalTesting.Core.Units;

namespace ModalTesting.Core.Models;

/// <summary>One real mode. Mass and stiffness may be absent or signed for transfer responses.</summary>
public sealed class ModalMode
{
    public ModalMode(double frequencyHz, double dampingRatio, double? mass, double? stiffness, IEnumerable<double> shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (!double.IsFinite(frequencyHz) || frequencyHz <= 0)
            throw new ArgumentOutOfRangeException(nameof(frequencyHz), "固有频率必须有限且大于零。");
        if (!double.IsFinite(dampingRatio) || dampingRatio < 0 || dampingRatio >= 1)
            throw new ArgumentOutOfRangeException(nameof(dampingRatio), "当前支持 0 ≤ 阻尼比 < 1 的实模态。");
        if (mass.HasValue != stiffness.HasValue || (mass.HasValue && (!double.IsFinite(mass.Value) || !double.IsFinite(stiffness!.Value))))
            throw new ArgumentException("质量和刚度应同时提供有限数值，或同时缺省。");
        var values = shape.ToArray();
        if (values.Length == 0 || values.Any(v => !double.IsFinite(v)))
            throw new ArgumentException("每阶模态至少需要一个有限的振型系数。", nameof(shape));
        FrequencyHz = frequencyHz;
        DampingRatio = dampingRatio;
        Mass = mass;
        Stiffness = stiffness;
        Shape = Array.AsReadOnly(values);
    }

    public double FrequencyHz { get; }
    public double DampingRatio { get; }
    public double DampingPercent => DampingRatio * 100;
    public double? Mass { get; }
    public double? Stiffness { get; }
    public IReadOnlyList<double> Shape { get; }
}

/// <summary>Imported reference modes in SI, preserving raw values and declared/selected units.</summary>
public sealed class ModalParameters
{
    public ModalParameters(IEnumerable<ModalMode> modes, IEnumerable<double> locations, CmpUnitSystem sourceUnit,
        UnitOrigin unitOrigin, string source)
    {
        ArgumentNullException.ThrowIfNull(modes);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(sourceUnit);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (!Enum.IsDefined(unitOrigin)) throw new ArgumentOutOfRangeException(nameof(unitOrigin));
        var originals = modes.ToArray();
        var points = locations.ToArray();
        if (originals.Length == 0 || points.Length == 0 || points.Any(p => !double.IsFinite(p)))
            throw new ArgumentException("至少需要一阶模态和一个有限测点位置。");
        if (originals.Any(m => m is null || m.Shape.Count != points.Length))
            throw new ArgumentException("每阶振型系数数量必须与测点数量一致。", nameof(modes));

        OriginalModes = Array.AsReadOnly(originals);
        OriginalLocations = Array.AsReadOnly(points);
        Modes = Array.AsReadOnly(originals.Select(m => new ModalMode(m.FrequencyHz, m.DampingRatio,
            m.Mass is { } mass ? Scale(mass, sourceUnit.MassScaleToKg) : null,
            m.Stiffness is { } stiffness ? Scale(stiffness, sourceUnit.StiffnessScaleToNewtonsPerMetre) : null,
            m.Shape)).ToArray());
        LocationsMetres = Array.AsReadOnly(points.Select(p => Scale(p, sourceUnit.LocationScaleToMetres)).ToArray());
        SourceUnit = sourceUnit;
        UnitOrigin = unitOrigin;
        Source = source;
    }

    private static double Scale(double value, double factor)
    {
        var converted = value * factor;
        if (!double.IsFinite(converted) || (value != 0 && converted == 0))
            throw new ArgumentException("CMP 单位换算超出数值范围。");
        return converted;
    }

    public IReadOnlyList<ModalMode> OriginalModes { get; }
    public IReadOnlyList<double> OriginalLocations { get; }
    /// <summary>Mass in kg, stiffness in N/m; frequencies in Hz, damping as a ratio.</summary>
    public IReadOnlyList<ModalMode> Modes { get; }
    public IReadOnlyList<double> LocationsMetres { get; }
    public CmpUnitSystem SourceUnit { get; }
    public UnitOrigin UnitOrigin { get; }
    public string Source { get; }
}
