using System.Numerics;

namespace ModalTesting.Core.Models;

// StaticVector has units sqrt(m/N); its outer product is the static modal compliance matrix.
public sealed record MatrixRealMode(string PoleKey, double FrequencyHz, double DampingRatio, IReadOnlyList<double> StaticVector);
public sealed record MatrixRealModalData(string Algorithm, string SourceFingerprint, double MinimumHz, double MaximumHz,
    IReadOnlyList<RealModalSeed> Seeds, IReadOnlyList<MatrixRealMode> Modes,
    IReadOnlyList<double> UpperResiduals, IReadOnlyList<double> LowerResiduals, int Iterations, SharedRefinementStop Stop,
    RealModalSearchSettings? SearchSettings = null, IReadOnlyList<MatrixRealMode>? InitialModes = null, double? InitialRelativeError = null);
public sealed record MatrixModalParameter(int Number, double FrequencyHz, double DampingRatio, int ReferenceIndex,
    string Reference, double? MassKg, double? DampingNsPerM, double? StiffnessNPerM, IReadOnlyList<double> Shape)
{
    public double DampingPercent => DampingRatio * 100;
}

/// <summary>Reciprocal real-mode matrix model. A modal coordinate is normalized to its strongest measured DOF.</summary>
public sealed class MatrixRealModalFit
{
    public const string Algorithm = "matrix-real-modal-rank-one-lm-v1";
    public const string LegacyBoundedAlgorithm = "matrix-real-modal-user-bounds-v2";
    public const string BoundedAlgorithm = "matrix-real-modal-user-bounds-v3";
    public const int MaximumIterations = 120;
    public static void ValidateInput(PolyreferenceReconstruction baseline)
    {
        var input = baseline.Scan.Input;
        if (input.Layout.Rows.Count is < 1 or > 3 || !input.Layout.Rows.SequenceEqual(input.Layout.Columns))
            throw new ArgumentException("耦合动力学需要 1—3 个相同的输入/响应自由度及完整方阵；请核对测点和方向。");
        if (baseline.Selected.Count is < 1 or > 8)
            throw new ArgumentException("耦合动力学支持 1—8 个已重构模态。");
        var poles = baseline.Selected.OrderBy(p => p.FrequencyHz).ToArray();
        if (poles.Any(p => p.RepeatedCluster) || poles.Zip(poles.Skip(1), (a, b) => (b.FrequencyHz-a.FrequencyHz)/a.FrequencyHz < 1e-4).Any(v => v))
            throw new ArgumentException("当前实模态归一化需要可分辨的单根模态；重根组请保留多参考复数模型。");
        if (input.Values.Sum(c => c.Count) > 60000)
            throw new ArgumentException("耦合动力学首版最多处理 6 万个复数频点，请缩小识别频段。");
    }

    public MatrixRealModalFit(PolyreferenceReconstruction baseline, MatrixRealModalData data)
    {
        ValidateInput(baseline);
        Input = baseline.Scan.Input;
        var dofs = Input.Layout.Rows.Count; var cells = dofs*dofs;
        var poles = baseline.Selected.OrderBy(p => p.FrequencyHz).ToArray();
        var bounded = data?.Algorithm is BoundedAlgorithm or LegacyBoundedAlgorithm;
        var canonicalSeeds = poles.Select(p => new RealModalSeed(p.Key,p.FrequencyHz,data?.Algorithm == BoundedAlgorithm ? p.DampingRatio : Math.Clamp(p.DampingRatio,.0001,.199))).ToArray();
        if (data is null || !bounded && data.Algorithm != Algorithm || data.SourceFingerprint != Input.Fingerprint ||
            data.MinimumHz != Input.MinimumHz || data.MaximumHz != Input.MaximumHz ||
            data.Seeds is null || data.Modes is null || data.Seeds.Count != poles.Length || data.Modes.Count != poles.Length ||
            data.UpperResiduals is null || data.LowerResiduals is null || data.UpperResiduals.Count != cells || data.LowerResiduals.Count != cells ||
            data.UpperResiduals.Concat(data.LowerResiduals).Any(v => !double.IsFinite(v)) ||
            data.Iterations is < 0 or > MaximumIterations || !Enum.IsDefined(data.Stop))
            throw new ArgumentException("耦合动力学结果的来源、频段或尺寸无效。");
        if (bounded)
        {
            if (data.SearchSettings is null || data.SearchSettings.SeedSource == RealModalSeedSource.ComplexRefinement ||
                data.InitialModes is null || data.InitialModes.Count != poles.Length || data.InitialRelativeError is not { } initial || !double.IsFinite(initial) || initial < 0 || data.Stop == SharedRefinementStop.Boundary)
                throw new ArgumentException("耦合精修缺少应用范围、初值或独立停止原因。");
            data.SearchSettings.Validate(poles.Select(p => p.Key).ToArray());
        }
        else if (data.SearchSettings is not null || data.InitialModes is not null || data.InitialRelativeError is not null)
            throw new ArgumentException("旧耦合算法不能携带自定义搜索设置。");
        for (var r = 0; r < poles.Length; r++)
        {
            var seed = data.Seeds[r]; var mode = data.Modes[r]; var pole = poles[r];
            if (seed is null || mode is null || seed.PoleKey != pole.Key || mode.PoleKey != pole.Key ||
                !double.IsFinite(seed.FrequencyHz) || seed.FrequencyHz <= 0 || !double.IsFinite(seed.DampingRatio) || seed.DampingRatio <= 0 || seed.DampingRatio >= 1 ||
                (!bounded || data.SearchSettings!.SeedSource == RealModalSeedSource.Original) && seed != canonicalSeeds[r] ||
                !double.IsFinite(mode.FrequencyHz) || !double.IsFinite(mode.DampingRatio) || mode.DampingRatio <= 0 || mode.DampingRatio >= 1 || !bounded && (mode.DampingRatio is < .0001 or > .199) ||
                mode.StaticVector is null || mode.StaticVector.Count != dofs || mode.StaticVector.Any(v => !double.IsFinite(v)))
                throw new ArgumentException("耦合动力学模态与已提交的共同极点不一致。");
            var (low, high) = RealModalFit.FrequencyBounds(canonicalSeeds, r, data.MinimumHz, data.MaximumHz);
            if (bounded)
            {
                var b = data.SearchSettings!.Bounds[r]; low = b.MinimumFrequencyHz; high = b.MaximumFrequencyHz;
                var initialMode = data.InitialModes![r];
                if (mode.DampingRatio < b.MinimumDampingRatio*(1-1e-12) || mode.DampingRatio > b.MaximumDampingRatio*(1+1e-12) ||
                    initialMode is null || initialMode.PoleKey != pole.Key || initialMode.FrequencyHz != Math.Clamp(seed.FrequencyHz,low,high) ||
                    initialMode.DampingRatio != Math.Clamp(seed.DampingRatio,b.MinimumDampingRatio,b.MaximumDampingRatio) || initialMode.StaticVector is null ||
                    initialMode.StaticVector.Count != dofs || initialMode.StaticVector.Any(v => !double.IsFinite(v)))
                    throw new ArgumentException("耦合精修阻尼或本次初值与保存范围不一致。");
            }
            if (mode.FrequencyHz < low*(1-1e-12) || mode.FrequencyHz > high*(1+1e-12))
                throw new ArgumentException("耦合动力学频率超出已保存搜索范围。");
            var anchor = Anchor(mode.StaticVector);
            if (mode.StaticVector[anchor] < 0) throw new ArgumentException("参考分量须采用正向归一化。");
        }
        for (var i = 0; i < dofs; i++) for (var j = 0; j < dofs; j++)
            if (data.UpperResiduals[i*dofs+j] != data.UpperResiduals[j*dofs+i] || data.LowerResiduals[i*dofs+j] != data.LowerResiduals[j*dofs+i])
                throw new ArgumentException("实模态矩阵残余项必须对称。");
        Data = data with { Seeds = Array.AsReadOnly(data.Seeds.ToArray()),
            SearchSettings = data.SearchSettings is { } settings ? settings with { Bounds = Array.AsReadOnly(settings.Bounds.ToArray()) } : null,
            InitialModes = data.InitialModes is { } initialModes ? Array.AsReadOnly(initialModes.Select(m => m with { StaticVector = Array.AsReadOnly(m.StaticVector.ToArray()) }).ToArray()) : null,
            Modes = Array.AsReadOnly(data.Modes.Select(m => m with { StaticVector = Array.AsReadOnly(m.StaticVector.ToArray()) }).ToArray()),
            UpperResiduals = Array.AsReadOnly(data.UpperResiduals.ToArray()), LowerResiduals = Array.AsReadOnly(data.LowerResiduals.ToArray()) };
        Samples = Array.AsReadOnly(Enumerable.Range(0,cells).Select(c => (IReadOnlyList<Complex>)Array.AsReadOnly(Input.Frequencies.Select(f => ResponseAt(c,f)).ToArray())).ToArray());
        var scale = Input.Values.Max(c => c.Max(z => z.Magnitude));
        if (!double.IsFinite(scale) || scale <= 0 || Samples.SelectMany(c => c).Any(z => !double.IsFinite(z.Magnitude)))
            throw new ArgumentException("耦合动力学输入或重构超出数值范围。");
        double total = 0, error = 0, asymmetry = 0;
        var errors = new double?[cells];
        for (var c = 0; c < cells; c++)
        {
            var power = Input.Values[c].Sum(z => Math.Pow(z.Magnitude/scale,2));
            var delta = Input.Values[c].Zip(Samples[c], (a,b) => Math.Pow(((a-b)/scale).Magnitude,2)).Sum();
            total += power; error += delta; errors[c] = power == 0 ? null : Math.Sqrt(delta/power);
            var transpose = c % dofs*dofs+c/dofs;
            asymmetry += Input.Values[c].Zip(Input.Values[transpose],(a,b) => Math.Pow(((a-b)/scale).Magnitude,2)).Sum();
        }
        RelativeErrors = Array.AsReadOnly(errors); RelativeError = Math.Sqrt(error/total); ReciprocityError = Math.Sqrt(asymmetry/total);
        if (!double.IsFinite(RelativeError) || !double.IsFinite(ReciprocityError) || errors.Any(e => e is { } v && !double.IsFinite(v)))
            throw new ArgumentException("耦合动力学误差超出数值范围。");
        var numbers=Data.Modes.OrderBy(m=>m.FrequencyHz).Select((m,i)=>(m.PoleKey,Number:i+1)).ToDictionary(p=>p.PoleKey,p=>p.Number);
        Parameters = Array.AsReadOnly(Data.Modes.Select((m,r) =>
        {
            var anchor = Anchor(m.StaticVector); var v = m.StaticVector[anchor]; var wn = 2*Math.PI*m.FrequencyHz;
            double? mass = v == 0 ? null : 1/(v*v*wn*wn); var damping = 2*m.DampingRatio*wn*mass; var stiffness = wn*wn*mass;
            if (new[] { mass,damping,stiffness }.Any(x => x is { } value && (!double.IsFinite(value) || value <= 0)))
                throw new ArgumentException("质量归一化超出数值范围，请检查模态贡献。");
            return new MatrixModalParameter(numbers[m.PoleKey],m.FrequencyHz,m.DampingRatio,anchor,Input.Layout.Rows[anchor].Label,mass,damping,stiffness,
                Array.AsReadOnly(m.StaticVector.Select(x => v == 0 ? 0 : x/v).ToArray()));
        }).ToArray());
        Bounds = Array.AsReadOnly(canonicalSeeds.Select((s,i) => data.SearchSettings?.Bounds[i] ?? new RealModalBounds(s.PoleKey,RealModalFit.FrequencyBounds(canonicalSeeds,i,data.MinimumHz,data.MaximumHz).Low,RealModalFit.FrequencyBounds(canonicalSeeds,i,data.MinimumHz,data.MaximumHz).High,.0001,.199)).ToArray());
        Boundaries = Array.AsReadOnly(data.Modes.Select((m,i) => new RealModalBoundary(numbers[m.PoleKey],m.PoleKey,m.FrequencyHz,m.DampingRatio,Bounds[i],RealModalBoundary.Classify(m.FrequencyHz,Bounds[i].MinimumFrequencyHz,Bounds[i].MaximumFrequencyHz),RealModalBoundary.Classify(m.DampingRatio,Bounds[i].MinimumDampingRatio,Bounds[i].MaximumDampingRatio))).ToArray());
        if (bounded && RelativeError > data.InitialRelativeError!.Value*(1+1e-8)+1e-12) throw new ArgumentException("耦合精修目标误差超过本次初值。");
        var reasons = new List<string>();
        reasons.AddRange(Boundaries.Where(b => b.TouchesBoundary).Select(b => $"第 {b.Number} 阶：{b.Summary}"));
        if (Data.Stop != SharedRefinementStop.Converged) reasons.Add("迭代状态："+StopLabel);
        if (RelativeError > .05) reasons.Add("整矩阵复数误差超过 5%。");
        if (errors.Any(e => e > .1)) reasons.Add("至少一条频响复数误差超过 10%，请检查逐条曲线。");
        if (ReciprocityError > .1) reasons.Add("输入互易差异超过 10%，请核对方向、测点和测量一致性。");
        var df = Input.Frequencies.Zip(Input.Frequencies.Skip(1),(a,b)=>b-a).Max();
        for (var r = 0; r < Data.Modes.Count; r++)
        {
            var m = Data.Modes[r]; var b = m.StaticVector.Sum(x => x*x);
            if (b < scale*1e-10) reasons.Add($"模态 {numbers[m.PoleKey]} 贡献接近零，质量不可靠。");
            if (2*m.FrequencyHz*m.DampingRatio < 2*df) reasons.Add($"模态 {numbers[m.PoleKey]} 阻尼带宽内频点不足。");
        }
        ReviewReasons = reasons.AsReadOnly();
    }
    public FrfMatrixInput Input { get; }
    public MatrixRealModalData Data { get; }
    public IReadOnlyList<RealModalBounds> Bounds { get; }
    public IReadOnlyList<RealModalBoundary> Boundaries { get; }
    public IReadOnlyList<MatrixModalParameter> Parameters { get; }
    public IReadOnlyList<IReadOnlyList<Complex>> Samples { get; }
    public IReadOnlyList<double?> RelativeErrors { get; }
    public double RelativeError { get; }
    public double ReciprocityError { get; }
    public IReadOnlyList<string> ReviewReasons { get; }
    public bool NeedsReview => ReviewReasons.Count > 0;
    public string StopLabel => Data.Stop switch { SharedRefinementStop.Converged => "满足数值停止条件",
        SharedRefinementStop.Boundary => "触及搜索边界", SharedRefinementStop.NoProgress => "未找到进一步下降", _ => "达到迭代上限" };
    public static int Anchor(IReadOnlyList<double> vector) => Enumerable.Range(0,vector.Count).MaxBy(i => Math.Abs(vector[i]));
    public Complex ResponseAt(int cell, double frequency)
    {
        if (cell < 0 || cell >= Input.Values.Count || !double.IsFinite(frequency) || frequency < Input.MinimumHz || frequency > Input.MaximumHz)
            throw new ArgumentOutOfRangeException(nameof(frequency), "只能在拟合频段内重构有效组合。");
        var d = Input.Layout.Rows.Count; var w = 2*Math.PI*frequency;
        var h = new Complex(Data.UpperResiduals[cell]-Data.LowerResiduals[cell]/(w*w),0);
        foreach (var m in Data.Modes)
        {
            var ratio = frequency/m.FrequencyHz;
            h += m.StaticVector[cell/d]*m.StaticVector[cell%d]/new Complex(1-ratio*ratio,2*m.DampingRatio*ratio);
        }
        return h;
    }
}
