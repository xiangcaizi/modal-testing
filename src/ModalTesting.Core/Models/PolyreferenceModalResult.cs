using System.Numerics;

namespace ModalTesting.Core.Models;

/// <summary>Polynomial degree is not the number of physical modes: the companion dimension is degree × references.</summary>
public sealed record PolyreferenceScanOptions(int MinimumDegree = 2, int MaximumDegree = 12,
    double FrequencyTolerance = .01, double DampingTolerance = .10,
    double ParticipationMacMinimum = .95, int StableTransitions = 2)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ModalDampingRange? DampingRange { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public ModalDampingRange EffectiveDampingRange => DampingRange ?? ModalDampingRange.Default;
    public void Validate(FrfMatrixInput input)
    {
        EffectiveDampingRange.Validate();
        ArgumentNullException.ThrowIfNull(input);
        var references = input.Layout.Columns.Count;
        if (MinimumDegree < 2 || MaximumDegree > 24 || MinimumDegree % 2 != 0 || MaximumDegree % 2 != 0 ||
            MaximumDegree < MinimumDegree + 4 || references > 8 || MaximumDegree * references > 128 ||
            !double.IsFinite(FrequencyTolerance) || FrequencyTolerance is < .0001 or > .05 ||
            !double.IsFinite(DampingTolerance) || DampingTolerance is < .01 or > .5 ||
            !double.IsFinite(ParticipationMacMinimum) || ParticipationMacMinimum is < .5 or > 1 || StableTransitions is < 1 or > 4)
            throw new ArgumentException("pLSCF 多项式次数须为 2—24 的偶数，至少扫描 3 次；最多 8 个参考，次数×参考数不超过 128。请检查稳定判据。");
        if (input.Frequencies.Count < 4 * (MaximumDegree + 1) * references ||
            2L * input.Frequencies.Count * (MaximumDegree + 1) * references > 8_000_000)
            throw new ArgumentException("频率行不足或计算规模过大，请降低多项式次数或缩小输入规模。");
    }
}

/// <summary>Participation is a unit-length complex row in canonical reference order, with arbitrary overall phase removed.</summary>
public sealed record PolyreferencePole(int Degree, int Index, double FrequencyHz, double DampingRatio,
    IReadOnlyList<Complex> Participation, double EigenpairResidual, bool RepeatedCluster,
    int? PreviousIndex = null, double? FrequencyChange = null, double? DampingChange = null,
    double? ParticipationMac = null, int StableTransitions = 0)
{
    public string Key => $"{Degree}:{Index}";
    public Complex Pole => new(-DampingRatio * 2 * Math.PI * FrequencyHz,
        2 * Math.PI * FrequencyHz * Math.Sqrt(1 - DampingRatio * DampingRatio));
}

public sealed record PolyreferenceOrderResult(int Degree, int CompanionDimension, int EffectiveRank,
    double? EquationRelativeError, string? Failure, IReadOnlyList<PolyreferencePole> Poles);

/// <summary>Immutable scan snapshot. No automatic mode-count or physical-validity claim is made by this result.</summary>
public sealed partial class PolyreferenceModalResult
{
    public const string Algorithm = "plscf-right-matrix-real-z-v1";
    public PolyreferenceModalResult(FrfMatrixInput input, PolyreferenceScanOptions options,
        IEnumerable<PolyreferenceOrderResult> orders, double referenceSingularRatio)
    {
        options.Validate(input);
        var values = orders.ToArray();
        if (!double.IsFinite(referenceSingularRatio) || referenceSingularRatio is <= 0 or > 1 ||
            values.Length != (options.MaximumDegree - options.MinimumDegree) / 2 + 1)
            throw new ArgumentException("pLSCF 扫描记录不完整。");
        for (var i = 0; i < values.Length; i++)
        {
            var v = values[i]; var degree = options.MinimumDegree + i * 2;
            if (v.Degree != degree || v.CompanionDimension != degree * input.Layout.Columns.Count ||
                v.EffectiveRank < 0 || v.EffectiveRank > v.CompanionDimension || v.Poles.Count > v.CompanionDimension / 2 ||
                (v.Failure is not null && v.Poles.Count != 0) ||
                (v.Failure is null && (v.EquationRelativeError is not { } error || !double.IsFinite(error) || error < 0)))
                throw new ArgumentException("pLSCF 阶次记录无效。");
            foreach (var p in v.Poles)
                if (p.Degree != degree || p.Index < 0 || p.Index >= v.Poles.Count ||
                    !double.IsFinite(p.FrequencyHz) || p.FrequencyHz <= input.MinimumHz || p.FrequencyHz >= input.MaximumHz ||
                    !options.EffectiveDampingRange.Contains(p.DampingRatio) ||
                    p.Participation.Count != input.Layout.Columns.Count || p.Participation.Any(z => !double.IsFinite(z.Magnitude)) ||
                    Math.Abs(p.Participation.Sum(z => z.Magnitude * z.Magnitude) - 1) > 1e-8 ||
                    !double.IsFinite(p.EigenpairResidual) || p.EigenpairResidual < 0)
                    throw new ArgumentException("pLSCF 极点或参与信息无效。");
        }
        ValidateHistory(input, options, values);
        Input = input; Options = options; ReferenceSingularRatio = referenceSingularRatio;
        Orders = Array.AsReadOnly(values.Select(v => v with
        { Poles = Array.AsReadOnly(v.Poles.Select(p => p with { Participation = Array.AsReadOnly(p.Participation.ToArray()) }).ToArray()) }).ToArray());
        Groups = PolyreferenceGroupAssessment.Evaluate(Orders, input.Layout.Columns.Count, options);
    }
    public FrfMatrixInput Input { get; }
    public PolyreferenceScanOptions Options { get; }
    public IReadOnlyList<PolyreferenceOrderResult> Orders { get; }
    public IReadOnlyList<PolyreferenceGroup> Groups { get; }
    /// <summary>Rank diagnostic of stacked FRF reference columns; not a sensor SNR or a per-mode observability measure.</summary>
    public double ReferenceSingularRatio { get; }
    public IEnumerable<PolyreferencePole> Poles => Orders.SelectMany(o => o.Poles);
}

/// <summary>Fixed-pole, fixed-participation LSFD in original SI units; output components have arbitrary modal scaling.</summary>
public sealed class PolyreferenceReconstruction
{
    public PolyreferenceReconstruction(PolyreferenceModalResult scan, IEnumerable<PolyreferencePole> selected,
        IEnumerable<IEnumerable<Complex>> components, IEnumerable<double> upper, IEnumerable<double> lower)
    {
        Scan = scan; Selected = ValidateSelection(scan, selected.Select(p => p.Key));
        Components = Array.AsReadOnly(components.Select(v => (IReadOnlyList<Complex>)Array.AsReadOnly(v.ToArray())).ToArray());
        UpperResiduals = Array.AsReadOnly(upper.ToArray()); LowerResiduals = Array.AsReadOnly(lower.ToArray());
        var cells = scan.Input.Values.Count;
        if (Selected.Count is < 1 or > 32 || Components.Count != scan.Input.Layout.Rows.Count ||
            Components.Any(v => v.Count != Selected.Count || v.Any(z => !double.IsFinite(z.Magnitude))) ||
            UpperResiduals.Count != cells || LowerResiduals.Count != cells ||
            UpperResiduals.Concat(LowerResiduals).Any(v => !double.IsFinite(v))) throw new ArgumentException("pLSCF 重构参数无效。");
        Samples = Array.AsReadOnly(Enumerable.Range(0, cells).Select(c => (IReadOnlyList<Complex>)Array.AsReadOnly(
            scan.Input.Frequencies.Select(f => ResponseAt(c, f)).ToArray())).ToArray());
        if (Samples.SelectMany(v => v).Any(z => !double.IsFinite(z.Magnitude))) throw new ArgumentException("pLSCF 重构溢出。");
        RelativeErrors = Array.AsReadOnly(Enumerable.Range(0, cells).Select(c =>
        {
            var scale = scan.Input.Values[c].Max(z => z.Magnitude);
            if (scale == 0) return (double?)null;
            var residual = Samples[c].Select((z, k) => Complex.Abs(z / scale - scan.Input.Values[c][k] / scale)).ToArray();
            return Math.Sqrt(residual.Sum(v => v * v) / scan.Input.Values[c].Sum(z => Math.Pow(z.Magnitude / scale, 2)));
        }).ToArray());
        if (RelativeErrors.Any(e => e is { } value && !double.IsFinite(value))) throw new ArgumentException("pLSCF 重构误差溢出。");
    }
    public static IReadOnlyList<PolyreferencePole> ValidateSelection(PolyreferenceModalResult scan, IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(scan); ArgumentNullException.ThrowIfNull(keys);
        var values = keys.ToArray(); var known = scan.Poles.ToDictionary(p => p.Key);
        if (values.Length is < 1 or > 32) throw new ArgumentException($"已勾选 {values.Length} 个候选；请选择 1—32 个不同的有效极点。");
        if (values.Distinct().Count() != values.Length || values.Any(k => k is null || !known.ContainsKey(k)))
            throw new ArgumentException("请选择 1—32 个不同的有效极点。");
        var selected = values.Select(k => known[k]).ToArray(); var selectedSet = values.ToHashSet();
        var groupMap = scan.Groups.ToDictionary(g => g.Key);
        foreach (var group in scan.Groups.Where(g => g.Members.Any(selectedSet.Contains)))
        {
            var cursor = group;
            while (cursor.PreviousKey is { } key && groupMap.TryGetValue(key, out cursor!))
                if (cursor.Members.Any(selectedSet.Contains)) throw new ArgumentException($"同一重复组匹配链重复选择：{group.FrequencyHz:G8} Hz 附近，同时选了多项式次数 {group.Degree} 和 {cursor.Degree} 的分量。请保留同一次数的组分量。");
        }
        foreach (var p in selected)
        {
            var cursor = p;
            while (cursor.PreviousIndex is { } i && known.TryGetValue($"{cursor.Degree - 2}:{i}", out cursor!))
                if (selectedSet.Contains(cursor.Key)) throw new ArgumentException($"同一稳定链重复选择：{p.FrequencyHz:G8} Hz（多项式次数 {p.Degree}）与 {cursor.FrequencyHz:G8} Hz（次数 {cursor.Degree}）。请只保留一个代表极点。");
        }
        return Array.AsReadOnly(selected);
    }
    public PolyreferenceModalResult Scan { get; }
    public IReadOnlyList<PolyreferencePole> Selected { get; }
    public IReadOnlyList<IReadOnlyList<Complex>> Components { get; }
    public IReadOnlyList<double> UpperResiduals { get; }
    public IReadOnlyList<double> LowerResiduals { get; }
    public IReadOnlyList<IReadOnlyList<Complex>> Samples { get; }
    /// <summary>Null for a zero input cell: relative error would be undefined.</summary>
    public IReadOnlyList<double?> RelativeErrors { get; }
    public Complex RelativeComponent(int mode, int response)
    {
        var anchor = Enumerable.Range(0, Components.Count).MaxBy(i => Components[i][mode].Magnitude);
        var value = Components[anchor][mode];
        return value.Magnitude == 0 ? Complex.Zero : Components[response][mode] / value;
    }
    public Complex ResponseAt(int cell, double frequency)
    {
        var references = Scan.Input.Layout.Columns.Count; var s = new Complex(0, 2 * Math.PI * frequency);
        var value = new Complex(UpperResiduals[cell] - LowerResiduals[cell] / (s.Imaginary * s.Imaginary), 0);
        for (var j = 0; j < Selected.Count; j++)
        {
            var residue = Components[cell / references][j] * Selected[j].Participation[cell % references];
            value += residue / (s - Selected[j].Pole) + Complex.Conjugate(residue) / (s - Complex.Conjugate(Selected[j].Pole));
        }
        return value;
    }
}

public sealed class PolyreferenceAnalysis
{
    public PolyreferenceAnalysis(PolyreferenceModalResult scan, PolyreferenceReconstruction? reconstruction = null, MatrixRealModalData? realModal = null, CommonModalResultKind currentResult = CommonModalResultKind.Original)
    {
        ArgumentNullException.ThrowIfNull(scan);
        if (reconstruction is not null && !ReferenceEquals(scan, reconstruction.Scan)) throw new ArgumentException("多参考重构必须对应同一份扫描。");
        Scan = scan; Reconstruction = reconstruction;
        RealModal = realModal is null ? null : new MatrixRealModalFit(reconstruction ?? throw new ArgumentException("耦合动力学需要共同模态重构。"), realModal);
        if (currentResult != CommonModalResultKind.Original && (currentResult != CommonModalResultKind.RealModal || RealModal is null))
            throw new ArgumentException("所选多参考结果不存在。");
        CurrentResult = currentResult;
    }
    public CommonModalResultKind CurrentResult { get; }
    public PolyreferenceAnalysis WithCurrentResult(CommonModalResultKind kind) => new(Scan, Reconstruction, RealModal?.Data, kind);
    public PolyreferenceModalResult Scan { get; }
    public PolyreferenceReconstruction? Reconstruction { get; }
    public MatrixRealModalFit? RealModal { get; }
}
