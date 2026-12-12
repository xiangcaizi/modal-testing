using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Models;

public enum ModalIdentificationMethod { Lscf, VectorFitting }
public enum SingleModalResultKind { Original, ComplexRefinement, RealModal }

public sealed record ModalScanOptions(double MinimumHz, double MaximumHz, int MinimumOrder = 4, int MaximumOrder = 24,
    double FrequencyTolerance = .01, double DampingTolerance = .10, int StableTransitions = 2)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ModalIdentificationMethod Method { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ModalDampingRange? DampingRange { get; init; }
    [JsonIgnore] public ModalDampingRange EffectiveDampingRange => DampingRange ?? ModalDampingRange.Default;
    [JsonIgnore] public string MethodLabel => Method == ModalIdentificationMethod.VectorFitting ? "VF" : "LSCF";
    [JsonIgnore] public string AlgorithmId => Method == ModalIdentificationMethod.VectorFitting ? AdvancedModalResult.VectorFittingAlgorithm : AdvancedModalResult.Algorithm;
    public void Validate()
    {
        EffectiveDampingRange.Validate();
        if (!Enum.IsDefined(Method)) throw new ArgumentException("未知的模态识别方法。");
        if (!double.IsFinite(MinimumHz) || !double.IsFinite(MaximumHz) || MinimumHz <= 0 || MaximumHz <= MinimumHz ||
            MinimumOrder < 2 || MaximumOrder > 32 || MinimumOrder % 2 != 0 || MaximumOrder % 2 != 0 || MaximumOrder < MinimumOrder + 4 ||
            !double.IsFinite(FrequencyTolerance) || FrequencyTolerance is < .0001 or > .05 ||
            !double.IsFinite(DampingTolerance) || DampingTolerance is < .01 or > .5 || StableTransitions is < 1 or > 4)
            throw new ArgumentException("频段须为正且递增；模型阶次为 2—32 的偶数，至少扫描 3 个阶次；频率容差 0.01—5%，阻尼容差 1—50%，连续稳定比较 1—4 次。");
    }
}

public enum PoleStability { New, Frequency, FrequencyAndDamping }
public sealed record ModalPole(int Order, int Index, double FrequencyHz, double DampingRatio,
    PoleStability Stability, int Consecutive, int? PreviousIndex, double? FrequencyChange, double? DampingChange)
{
    [JsonIgnore] public string Key => $"{Order}:{Index}";
    [JsonIgnore] public double DampingPercent => 100 * DampingRatio;
    [JsonIgnore] public Complex Pole => new(-DampingRatio * 2 * Math.PI * FrequencyHz,
        2 * Math.PI * FrequencyHz * Math.Sqrt(1 - DampingRatio * DampingRatio));
}
public sealed record VectorFittingOrderInfo(int Iterations, int BestIteration, int RelocationRank, int ResidueRank,
    double RationalRelativeError, int FlippedPoles);
public sealed record ModalOrderResult(int Order, int EffectiveRank, int ExcludedPoles, string? Failure, IReadOnlyList<ModalPole> Poles)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public VectorFittingOrderInfo? VectorFitting { get; init; }
}
public sealed record ModalResidue(string PoleKey, double Real, double Imaginary);

/// <summary>Immutable order scan and explicitly selected pole-residue reconstruction. Never re-fits while loading.</summary>
public sealed class AdvancedModalResult
{
    public const string Algorithm = "lscf-real-z-lsfd-v1";
    public const string VectorFittingAlgorithm = "classical-vf-equal-eight-lsfd-v1";
    public string AlgorithmId => Options.AlgorithmId;
    public AdvancedModalResult(FrequencyResponse input, ModalScanOptions options, IEnumerable<ModalOrderResult> orders,
        IEnumerable<ModalResidue>? residues = null, double upperResidual = 0, double lowerResidual = 0, SharedRefinementData? refinement = null, Signals.SignalTransferInput? transfer = null, SingleCandidateReviewData? candidateReview = null, bool refinementAdopted = false, RealModalFitData? realModal = null, SingleModalResultKind? currentResult = null)
    {
        Input = input; Options = options; Band = SelectBand(input, options);
        var scans = orders?.ToArray() ?? throw new ArgumentNullException(nameof(orders));
        if (scans.Length != (options.MaximumOrder - options.MinimumOrder) / 2 + 1) throw new ArgumentException("扫描阶次记录不完整。");
        var known = new Dictionary<string, ModalPole>();
        for (var n = 0; n < scans.Length; n++)
        {
            var scan = scans[n]; var order = options.MinimumOrder + n * 2;
            if (scan is null || scan.Order != order || scan.Poles is null || scan.Poles.Count > order / 2 ||
                scan.EffectiveRank < 0 || scan.EffectiveRank > order || scan.ExcludedPoles < 0 || scan.ExcludedPoles > order ||
                scan.Failure?.Length > 500 || (scan.Failure is not null && scan.Poles.Count != 0)) throw new ArgumentException("阶次扫描记录无效。");
            if (options.Method == ModalIdentificationMethod.VectorFitting)
            {
                if (scan.EffectiveRank != 0 || scan.Failure is not null && scan.VectorFitting is not null || scan.Failure is null &&
                    (scan.VectorFitting is not { } vf || vf.Iterations != 8 || vf.BestIteration is < 0 or > 8 ||
                     vf.RelocationRank < 0 || vf.RelocationRank > 2 * order + 1 || vf.ResidueRank < 1 || vf.ResidueRank > order + 1 ||
                     !double.IsFinite(vf.RationalRelativeError) || vf.RationalRelativeError < 0 || vf.FlippedPoles < 0 || vf.FlippedPoles > 8 * order))
                    throw new ArgumentException("VF 阶次诊断不完整或无效。");
            }
            else if (scan.VectorFitting is not null) throw new ArgumentException("LSCF 扫描不能包含 VF 诊断。");
            var previousUsed = new HashSet<int>();
            foreach (var p in scan.Poles)
            {
                if (p is null || p.Order != order || p.Index < 0 || p.Index >= scan.Poles.Count || !known.TryAdd(p.Key, p) ||
                    !double.IsFinite(p.FrequencyHz) || p.FrequencyHz <= options.MinimumHz || p.FrequencyHz >= options.MaximumHz ||
                    !options.EffectiveDampingRange.Contains(p.DampingRatio) || !Enum.IsDefined(p.Stability))
                    throw new ArgumentException("扫描极点超出支持范围。");
                if (p.PreviousIndex is { } prior)
                {
                    if (!previousUsed.Add(prior) || !known.TryGetValue($"{order - 2}:{prior}", out var before)) throw new ArgumentException("稳定比较必须来自相邻阶次且一对一匹配。");
                    var df = Math.Abs(p.FrequencyHz - before.FrequencyHz) / before.FrequencyHz;
                    var dz = Math.Abs(p.DampingRatio - before.DampingRatio) / before.DampingRatio;
                    var stability = df <= options.FrequencyTolerance ? dz <= options.DampingTolerance ? PoleStability.FrequencyAndDamping : PoleStability.Frequency : PoleStability.New;
                    if (stability == PoleStability.New || p.Stability != stability || p.FrequencyChange != df || p.DampingChange != dz ||
                        p.Consecutive != (stability == PoleStability.FrequencyAndDamping ? before.Consecutive + 1 : 0)) throw new ArgumentException("稳定判据与极点比较不一致。");
                }
                else if (p.Stability != PoleStability.New || p.Consecutive != 0 || p.FrequencyChange is not null || p.DampingChange is not null) throw new ArgumentException("新极点不能标记为稳定。");
            }
        }
        Orders = Array.AsReadOnly(scans.Select(s => s with { Poles = Array.AsReadOnly(s.Poles.ToArray()) }).ToArray());
        var selected = residues?.ToArray() ?? [];
        if (selected.Length > 16 || selected.Any(r => r is null || r.PoleKey is null || !known.ContainsKey(r.PoleKey) || !double.IsFinite(r.Real) || !double.IsFinite(r.Imaginary)) ||
            selected.Select(r => r.PoleKey).Distinct().Count() != selected.Length ||
            !double.IsFinite(upperResidual) || !double.IsFinite(lowerResidual) || (selected.Length == 0 && (upperResidual != 0 || lowerResidual != 0)))
            throw new ArgumentException("重构参数或已选极点无效。");
        Selected = Array.AsReadOnly(selected); UpperResidual = upperResidual; LowerResidual = lowerResidual;
        SelectedPoles = Array.AsReadOnly(selected.Select(r => known[r.PoleKey]).ToArray());
        Samples = Array.AsReadOnly(selected.Length == 0 ? [] : Band.Select(s => new FrfSample(s.FrequencyHz, ResponseAt(s.FrequencyHz))).ToArray());
        ResidualSamples = Array.AsReadOnly(Samples.Select((s, i) => new FrfSample(s.FrequencyHz, Band[i].Value - s.Value)).ToArray());
        if (Samples.Concat(ResidualSamples).Any(s => !double.IsFinite(s.Magnitude))) throw new ArgumentException("重构溢出。");
        var scale = Band.Max(s => s.Magnitude);
        RelativeError = selected.Length == 0 ? null : Math.Sqrt(ResidualSamples.Sum(s => Squared(s.Value / scale)) / Band.Sum(s => Squared(s.Value / scale)));
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        {
            writer.Write(input.Source); writer.Write(input.SourceUnit.Symbol); writer.Write((int)input.UnitOrigin);
            foreach (var p in input.Samples) { writer.Write(p.FrequencyHz); writer.Write(p.Value.Real); writer.Write(p.Value.Imaginary); }
        }
        SourceFingerprint = Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        Refinement = refinement is null ? null : new SharedModalRefinement(new ModalRefinementInput(this, transfer), [this], refinement);
        CandidateReview = candidateReview is null ? null : new SingleCandidateReview(this, transfer, candidateReview);
        if (refinementAdopted && !CanAdoptRefinement) throw new ArgumentException("精修尚未满足采用条件：" + RefinementAdoptionReason);
        RefinementAdopted = refinementAdopted;
        RealModal = realModal is null ? null : new RealModalFit(this, realModal);
        CurrentResult = currentResult ?? (refinementAdopted ? SingleModalResultKind.ComplexRefinement : SingleModalResultKind.Original);
        if (!Enum.IsDefined(CurrentResult) || CurrentResult == SingleModalResultKind.ComplexRefinement && Refinement is null ||
            CurrentResult == SingleModalResultKind.RealModal && RealModal is null)
            throw new ArgumentException("当前结果对应的计算数据不存在。");
    }
    private static double Squared(Complex z) => z.Real * z.Real + z.Imaginary * z.Imaginary;
    /// <summary>Selection-only constraints shared by editing and reconstruction; no least-squares solve.</summary>
    public static IReadOnlyList<ModalPole> ValidateSelection(AdvancedModalResult scan, IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(scan); ArgumentNullException.ThrowIfNull(keys);
        var values = keys.Distinct().ToArray();
        if (values.Length is < 1 or > 16)
            throw new ArgumentException($"已勾选 {values.Length} 个候选；请选择 1—16 个，同一模态只保留一个代表极点。");
        var known = scan.Poles.ToDictionary(p => p.Key);
        if (values.Any(k => k is null || !known.ContainsKey(k))) throw new ArgumentException("所选极点不属于当前扫描，请重新选择候选。");
        var selected = values.Select(k => known[k]).OrderBy(p => p.FrequencyHz).ToArray(); var selectedKeys = values.ToHashSet();
        static string Label(ModalPole p) => $"{p.FrequencyHz:G8} Hz（模型阶次 {p.Order}）";
        foreach (var p in selected)
        {
            var cursor = p;
            while (cursor.PreviousIndex is { } prior && known.TryGetValue($"{cursor.Order - 2}:{prior}", out cursor!))
                if (selectedKeys.Contains(cursor.Key))
                    throw new ArgumentException($"同一稳定链重复选择：{Label(p)} 与 {Label(cursor)}。请只保留一个代表极点。");
        }
        for (var i = 1; i < selected.Length; i++)
            if (Complex.Abs(selected[i].Pole - selected[i - 1].Pole) / selected[i].Pole.Magnitude < 1e-5)
                throw new ArgumentException($"所选极点近乎重复：{Label(selected[i - 1])} 与 {Label(selected[i])}。请只保留一个代表极点。");
        return Array.AsReadOnly(selected);
    }
    public static FrfSample[] SelectBand(FrequencyResponse input, ModalScanOptions options)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(options); options.Validate();
        if (input.SourceUnit.Quantity != FrfQuantity.DisplacementPerForce || options.MinimumHz < input.MinimumFrequencyHz || options.MaximumHz > input.MaximumFrequencyHz)
            throw new ArgumentException("高级识别需要位移/力 FRF，频段须在当前输入范围内。");
        var band = input.Samples.Where(s => s.FrequencyHz >= options.MinimumHz && s.FrequencyHz <= options.MaximumHz).ToArray();
        if (band.Length > 20_000) throw new ArgumentException($"当前频段有 {band.Length} 个频点，超过 20000 点上限；请缩小频段。降低模型阶次不会减少输入频点。");
        if (band.Length < 4 * (options.MaximumOrder + 1)) throw new ArgumentException($"当前最大模型阶次需要至少 {4 * (options.MaximumOrder + 1)} 个频点，当前 {band.Length} 点；请扩大频段或降低最大阶次。");
        var scale = band.Max(s => s.Magnitude);
        if (scale == 0) throw new ArgumentException("全零频响无法识别。");
        var values = band.Select(s => s.Value / scale).ToArray(); var mean = values.Aggregate(Complex.Zero, (a,b) => a+b) / values.Length;
        if (values.Sum(v => Squared(v - mean)) < values.Sum(Squared) * 1e-10) throw new ArgumentException("频响变化不足，无法识别模态。");
        return band;
    }
    public Complex ResponseAt(double hz)
    {
        var s = new Complex(0, 2 * Math.PI * hz); var value = new Complex(UpperResidual - LowerResidual / Math.Pow(2 * Math.PI * hz, 2), 0);
        for (var i = 0; i < Selected.Count; i++)
        { var r = new Complex(Selected[i].Real, Selected[i].Imaginary); var pole = SelectedPoles[i].Pole; value += r / (s - pole) + Complex.Conjugate(r) / (s - Complex.Conjugate(pole)); }
        return value;
    }
    public SharedModalRefinement? Refinement { get; }
    public RealModalFit? RealModal { get; }
    // Adoption is a user decision, separate from calculation and same-data review.
    // A new scan/reconstruction/refinement starts unadopted; review-only changes preserve it.
    public bool RefinementAdopted { get; }
    public bool CanAdoptRefinement => Refinement is { Data.Stop: SharedRefinementStop.Converged } r &&
        r.Review.Poles.All(p => p.Status != RefinementReviewStatus.NeedsReview);
    public SharedModalRefinement? AdoptedRefinement => RefinementAdopted ? Refinement : null;
    public SingleModalResultKind CurrentResult { get; }
    public string ResultOrigin => CurrentResult switch { SingleModalResultKind.RealModal => "实模态精修", SingleModalResultKind.ComplexRefinement => "复数精修", _ => Selected.Count == 0 ? "仅扫描" : "原重构" };
    public IReadOnlyList<FrfSample> CurrentSamples => CurrentResult switch { SingleModalResultKind.RealModal => RealModal!.Samples, SingleModalResultKind.ComplexRefinement => Refinement!.Samples[0], _ => Samples };
    public double? CurrentRelativeError => CurrentResult switch { SingleModalResultKind.RealModal => RealModal!.RelativeError, SingleModalResultKind.ComplexRefinement => Refinement!.RelativeErrors[0], _ => RelativeError };
    public double CurrentUpperResidual => CurrentResult switch { SingleModalResultKind.RealModal => RealModal!.Data.ForcePolarity * RealModal.Data.UpperResidual, SingleModalResultKind.ComplexRefinement => Refinement!.Data.Channels[0].UpperResidual, _ => UpperResidual };
    public double CurrentLowerResidual => CurrentResult switch { SingleModalResultKind.RealModal => RealModal!.Data.ForcePolarity * RealModal.Data.LowerResidual, SingleModalResultKind.ComplexRefinement => Refinement!.Data.Channels[0].LowerResidual, _ => LowerResidual };
    public Complex CurrentResponseAt(double hz) => CurrentResult switch { SingleModalResultKind.RealModal => RealModal!.ResponseAt(hz), SingleModalResultKind.ComplexRefinement => Refinement!.ResponseAt(0,hz), _ => ResponseAt(hz) };
    public AdvancedModalResult WithCurrentResult(SingleModalResultKind kind, Signals.SignalTransferInput? transfer) =>
        new(Input, Options, Orders, Selected, UpperResidual, LowerResidual, Refinement?.Data, transfer, CandidateReview?.Data, RefinementAdopted, RealModal?.Data, kind);
    public IReadOnlyList<CurrentModalParameter> CurrentParameters => ParametersFor(CurrentResult);
    public IReadOnlyList<CurrentModalParameter> ParametersFor(SingleModalResultKind kind) => Selected.Select((r, i) =>
    {
        if (kind == SingleModalResultKind.RealModal)
        {
            var m = RealModal!.Data.Modes[i]; var w = 2 * Math.PI * m.FrequencyHz; var wd = w * Math.Sqrt(1 - m.DampingRatio * m.DampingRatio);
            return new CurrentModalParameter(i + 1, r.PoleKey, SelectedPoles[i].Order, m.FrequencyHz, m.DampingRatio, 0,
                -RealModal.Data.ForcePolarity * m.StaticCompliance * w * w / (2 * wd));
        }
        var refined = kind == SingleModalResultKind.ComplexRefinement ? Refinement : null;
        return new CurrentModalParameter(i + 1, r.PoleKey, SelectedPoles[i].Order,
            refined?.Data.Poles[i].FrequencyHz ?? SelectedPoles[i].FrequencyHz,
            refined?.Data.Poles[i].DampingRatio ?? SelectedPoles[i].DampingRatio,
            refined?.Data.Channels[0].Residues[i].Real ?? r.Real,
            refined?.Data.Channels[0].Residues[i].Imaginary ?? r.Imaginary);
    }).ToArray();
    public string RefinementAdoptionReason => Refinement is not { } r ? "尚未计算精修。" : !CanAdoptRefinement
        ? "精修需复核，继续使用原重构。" + string.Join("；", r.Review.Poles.Where(p => p.Status == RefinementReviewStatus.NeedsReview).Select(p => p.Reason).Distinct())
        : r.Review.Poles.Any(p => p.Status == RefinementReviewStatus.NoiseUnavailable) ? "可人工采用；噪声依据不完整，仅依据当前残差复核。"
        : r.Review.Poles.Any(p => p.Status == RefinementReviewStatus.AssumptionsUnconfirmed) ? "可人工采用；噪声适用条件未确认，噪声比仅供观察。"
        : "可人工采用；同批数据拟合符合当前条件化门槛，不等于独立验证或真实模态确认。";
    public AdvancedModalResult WithRefinementAdoption(bool adopted, Signals.SignalTransferInput? transfer) =>
        new(Input, Options, Orders, Selected, UpperResidual, LowerResidual, Refinement?.Data, transfer, CandidateReview?.Data, adopted, RealModal?.Data);
    public SingleCandidateReview? CandidateReview { get; }
    public FrequencyResponse Input { get; }
    public ModalScanOptions Options { get; }
    public IReadOnlyList<FrfSample> Band { get; }
    public IReadOnlyList<ModalOrderResult> Orders { get; }
    public IReadOnlyList<ModalPole> Poles => Orders.SelectMany(o => o.Poles).ToArray();
    public IReadOnlyList<ModalResidue> Selected { get; }
    public IReadOnlyList<ModalPole> SelectedPoles { get; }
    public double UpperResidual { get; }
    public double LowerResidual { get; }
    public IReadOnlyList<FrfSample> Samples { get; }
    public IReadOnlyList<FrfSample> ResidualSamples { get; }
    public double? RelativeError { get; }
    public string SourceFingerprint { get; }
}
