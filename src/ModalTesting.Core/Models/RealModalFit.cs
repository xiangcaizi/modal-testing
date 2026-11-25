using System.Numerics;

namespace ModalTesting.Core.Models;

public enum RealModalBasis { TransferUnitMass, DrivingPoint }
public sealed record RealModalSeed(string PoleKey, double FrequencyHz, double DampingRatio);
public sealed record RealModalMode(string PoleKey, double FrequencyHz, double DampingRatio, double StaticCompliance);
public sealed record RealModalFitData(string Algorithm, string SourceFingerprint, double MinimumHz, double MaximumHz,
    RealModalBasis Basis, int ForcePolarity, string SeedSource, IReadOnlyList<RealModalSeed> Seeds, IReadOnlyList<RealModalMode> Modes,
    double UpperResidual, double LowerResidual, int Iterations, SharedRefinementStop Stop,
    RealModalSearchSettings? SearchSettings = null, double? InitialRelativeError = null);
public sealed record RealModalParameter(int Number, double FrequencyHz, double DampingRatio, double StaticCompliance,
    double? MassKg, double? DampingNsPerM, double? StiffnessNPerM, double InputGain, double ResponseGain)
{
    public double DampingPercent => DampingRatio * 100;
}

/// <summary>Real modal coefficients fitted to complex FRF data; mass normalization is explicit.</summary>
public sealed class RealModalFit
{
    public const string Algorithm = "real-modal-variable-projection-v1";
    public const string BoundedAlgorithm = "real-modal-bounded-variable-projection-v2";
    public const int MaximumIterations = 100;
    public RealModalFit(AdvancedModalResult baseline, RealModalFitData data)
    {
        if (data is null || data.Algorithm is not (Algorithm or BoundedAlgorithm) || data.SourceFingerprint != baseline.SourceFingerprint ||
            data.MinimumHz != baseline.Options.MinimumHz || data.MaximumHz != baseline.Options.MaximumHz ||
            !Enum.IsDefined(data.Basis) || data.ForcePolarity is not (1 or -1) || data.SeedSource is not ("original" or "refinement" or "real-modal") ||
            data.Seeds is null || data.Modes is null || data.Seeds.Count is < 1 or > 8 || data.Modes.Count != data.Seeds.Count ||
            data.Modes.Count != baseline.Selected.Count || data.Iterations is < 0 or > MaximumIterations || !Enum.IsDefined(data.Stop) ||
            !double.IsFinite(data.UpperResidual) || !double.IsFinite(data.LowerResidual)) throw new ArgumentException("实模态结果与输入、频段或模型定义不一致。");
        var bounded=data.Algorithm==BoundedAlgorithm;
        if(bounded)
        {
            if(data.SearchSettings is null || data.InitialRelativeError is not { } initial || !double.IsFinite(initial) || initial<0 || data.Stop==SharedRefinementStop.Boundary)
                throw new ArgumentException("有界精修缺少实际约束或独立的停止原因。");
            data.SearchSettings.Validate(baseline.Selected.Select(p=>p.PoleKey).ToArray());
            if(data.SearchSettings.SourceId!=data.SeedSource) throw new ArgumentException("精修初值来源不一致。");
        }
        else if(data.SearchSettings is not null || data.InitialRelativeError is not null || data.SeedSource=="real-modal") throw new ArgumentException("旧精修算法不能携带新的搜索约束。");
        for (var i = 0; i < data.Seeds.Count; i++)
        {
            var s = data.Seeds[i]; var m = data.Modes[i];
            if (s is null || m is null || s.PoleKey != baseline.Selected[i].PoleKey || m.PoleKey != s.PoleKey ||
                !double.IsFinite(s.FrequencyHz) || s.FrequencyHz<=0 || !bounded && (s.FrequencyHz <= data.MinimumHz || s.FrequencyHz >= data.MaximumHz) ||
                !double.IsFinite(s.DampingRatio) || s.DampingRatio<=0 || s.DampingRatio>=1 || !bounded && (s.DampingRatio is < .0001 or > .199) ||
                !bounded && i > 0 && s.FrequencyHz <= data.Seeds[i-1].FrequencyHz || !double.IsFinite(m.FrequencyHz) || m.FrequencyHz<=0 ||
                !double.IsFinite(m.DampingRatio) || m.DampingRatio<=0 || m.DampingRatio>=1 || !bounded && (m.DampingRatio is < .0001 or > .199) || !double.IsFinite(m.StaticCompliance) ||
                data.Basis == RealModalBasis.DrivingPoint && m.StaticCompliance < 0) throw new ArgumentException("实模态初值、参数或归一化无效。");
        }
        var bounds=new List<RealModalBounds>();
        for (var i = 0; i < data.Seeds.Count; i++)
        {
            var (low, high) = FrequencyBounds(data.Seeds, i, data.MinimumHz, data.MaximumHz);
            var b=bounded?data.SearchSettings!.Bounds[i]:new RealModalBounds(data.Seeds[i].PoleKey,low,high,.0001,.199);
            var m=data.Modes[i];
            if (m.FrequencyHz < b.MinimumFrequencyHz * (1-1e-12) || m.FrequencyHz > b.MaximumFrequencyHz * (1+1e-12) ||
                m.DampingRatio < b.MinimumDampingRatio * (1-1e-12) || m.DampingRatio > b.MaximumDampingRatio * (1+1e-12)) throw new ArgumentException("实模态参数超出保存的搜索范围。");
            bounds.Add(b);
        }
        Data = data with { Seeds = Array.AsReadOnly(data.Seeds.ToArray()), Modes = Array.AsReadOnly(data.Modes.ToArray()),
            SearchSettings=data.SearchSettings is { } settings ? settings with { Bounds=Array.AsReadOnly(bounds.ToArray()) } : null };
        Bounds=Array.AsReadOnly(bounds.ToArray());
        Boundaries=Array.AsReadOnly(data.Modes.Select((m,i)=>new RealModalBoundary(i+1,m.PoleKey,m.FrequencyHz,m.DampingRatio,Bounds[i],
            RealModalBoundary.Classify(m.FrequencyHz,Bounds[i].MinimumFrequencyHz,Bounds[i].MaximumFrequencyHz),
            RealModalBoundary.Classify(m.DampingRatio,Bounds[i].MinimumDampingRatio,Bounds[i].MaximumDampingRatio))).ToArray());
        Samples = Array.AsReadOnly(baseline.Band.Select(s => new FrfSample(s.FrequencyHz, ResponseAt(s.FrequencyHz))).ToArray());
        if (Samples.Any(s => !double.IsFinite(s.Magnitude))) throw new ArgumentException("实模态重构溢出。");
        var scale = baseline.Band.Max(s => s.Magnitude);
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentException("实模态需要非零、有限的频响输入。");
        RelativeError = Math.Sqrt(baseline.Band.Zip(Samples,(a,b)=>Math.Pow(((a.Value-b.Value)/scale).Magnitude,2)).Sum()/baseline.Band.Sum(s=>Math.Pow(s.Magnitude/scale,2)));
        if (!double.IsFinite(RelativeError)) throw new ArgumentException("实模态残差计算溢出。");
        Parameters = Array.AsReadOnly(Data.Modes.Select((m,i) =>
        {
            var w = 2*Math.PI*m.FrequencyHz;
            double? mass = Data.Basis == RealModalBasis.TransferUnitMass ? 1 : m.StaticCompliance > 0 ? 1/(m.StaticCompliance*w*w) : null;
            var stiffness = mass*w*w; var damping = mass*2*m.DampingRatio*w;
            if (mass is { } v && (!double.IsFinite(v) || !double.IsFinite(stiffness!.Value) || !double.IsFinite(damping!.Value))) throw new ArgumentException("实模态动力学参数溢出。");
            return new RealModalParameter(i+1,m.FrequencyHz,m.DampingRatio,m.StaticCompliance,mass,damping,stiffness,Data.ForcePolarity,
                Data.Basis == RealModalBasis.TransferUnitMass ? m.StaticCompliance*w*w : 1);
        }).ToArray());
        var reasons = new List<string>();
        if (Data.Stop != SharedRefinementStop.Converged) reasons.Add(StopDescription);
        reasons.AddRange(Boundaries.Where(b=>b.TouchesBoundary).Select(b=>$"第 {b.Number} 阶：{b.Summary}"));
        for(var i=0;i<Data.Modes.Count;i++)
            if(Data.Modes[i].FrequencyHz<=Data.MinimumHz || Data.Modes[i].FrequencyHz>=Data.MaximumHz) reasons.Add($"第 {i+1} 阶中心不在分析频段内，参数依据不足");
        if (RelativeError > .05) reasons.Add($"复数相对误差 {100*RelativeError:G4}% 超过 5%");
        var df = baseline.Band.Zip(baseline.Band.Skip(1),(a,b)=>b.FrequencyHz-a.FrequencyHz).Max();
        if (Data.Modes.Any(m=>2*m.DampingRatio*m.FrequencyHz < 2*df)) reasons.Add("部分模态带宽小于两个频率间隔，阻尼需复核");
        if (Data.Modes.Any(m=>Math.Abs(m.StaticCompliance) < scale*1e-10)) reasons.Add("部分模态贡献接近零，不能据此确定有效动力学参数");
        ReviewReasons = reasons.AsReadOnly();
    }
    public RealModalFitData Data { get; }
    public IReadOnlyList<FrfSample> Samples { get; }
    public IReadOnlyList<RealModalParameter> Parameters { get; }
    public IReadOnlyList<RealModalBounds> Bounds { get; }
    public IReadOnlyList<RealModalBoundary> Boundaries { get; }
    public string StopDescription => Data.Stop switch { SharedRefinementStop.Converged=>"满足数值停止条件", SharedRefinementStop.IterationLimit=>"达到迭代上限", SharedRefinementStop.NoProgress=>"未找到进一步有效下降", _=>"旧结果触及边界（未单独保存停止原因）" };
    public IReadOnlyList<string> InitializationNotes => Data.Seeds.SelectMany((s,i)=>
    {
        var b=Bounds[i];var notes=new List<string>();
        if(s.FrequencyHz<b.MinimumFrequencyHz || s.FrequencyHz>b.MaximumFrequencyHz) notes.Add($"第 {i+1} 阶频率初值 {s.FrequencyHz:G7} Hz 调整至 {Math.Clamp(s.FrequencyHz,b.MinimumFrequencyHz,b.MaximumFrequencyHz):G7} Hz");
        if(s.DampingRatio<b.MinimumDampingRatio || s.DampingRatio>b.MaximumDampingRatio) notes.Add($"第 {i+1} 阶阻尼初值 {100*s.DampingRatio:G6}% 调整至 {100*Math.Clamp(s.DampingRatio,b.MinimumDampingRatio,b.MaximumDampingRatio):G6}%");
        return notes;
    }).ToArray();
    public double RelativeError { get; }
    public IReadOnlyList<string> ReviewReasons { get; }
    public bool NeedsReview => ReviewReasons.Count > 0;
    public string Interpretation => Data.Basis == RealModalBasis.TransferUnitMass
        ? "传递频响 · 归一化质量 m=1 kg，不是测得的真实质量；输入、响应参与系数必须一并使用。"
        : "同点同向模型 · 质量、刚度、阻尼为测点等效值；该测量关系由用户声明。";
    public Complex ResponseAt(double hz)
    {
        var w=2*Math.PI*hz; var h=new Complex(Data.UpperResidual-Data.LowerResidual/(w*w),0);
        foreach(var m in Data.Modes) { var r=hz/m.FrequencyHz; h+=m.StaticCompliance/new Complex(1-r*r,2*m.DampingRatio*r); }
        return Data.ForcePolarity*h;
    }
    public static (double Low,double High) FrequencyBounds(IReadOnlyList<RealModalSeed> seeds,int i,double minimum,double maximum) =>
        (Math.Max(Math.Max(seeds[i].FrequencyHz*.8,minimum*(1+1e-9)),i==0?0:(seeds[i-1].FrequencyHz+seeds[i].FrequencyHz)/2),
         Math.Min(Math.Min(seeds[i].FrequencyHz*1.2,maximum*(1-1e-9)),i==seeds.Count-1?double.MaxValue:(seeds[i].FrequencyHz+seeds[i+1].FrequencyHz)/2));
}
