using System.Numerics;
using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Models;

public enum SharedRefinementWeighting { EqualChannel, H1OutputNoise }
public enum SharedRefinementStop { Converged, IterationLimit, NoProgress, Boundary }
public sealed record RefinedModalPole(string OriginalKey, double FrequencyHz, double DampingRatio)
{
    [System.Text.Json.Serialization.JsonIgnore] public Complex Pole => new(-2 * Math.PI * FrequencyHz * DampingRatio, 2 * Math.PI * FrequencyHz * Math.Sqrt(1 - DampingRatio * DampingRatio));
}
public sealed record RefinedModalChannel(Guid MeasurementId, IReadOnlyList<ModalResidue> Residues, double UpperResidual, double LowerResidual);
public sealed record SharedRefinementData(string Algorithm, SharedRefinementWeighting Weighting, bool AssumptionsConfirmed,
    int Iterations, SharedRefinementStop Stop, IReadOnlyList<RefinedModalPole> Poles, IReadOnlyList<RefinedModalChannel> Channels, string? NoiseSourceFingerprint = null, ComplexModalSearchSettings? SearchSettings = null, IReadOnlyList<RealModalSeed>? Seeds = null, double? InitialWeightedError = null);

/// <summary>Deterministic weights from the saved input. No residual-derived noise or invented precision.</summary>
public sealed class SharedRefinementWeights
{
    public SharedRefinementWeights(AdvancedSharedModalInput input, SharedRefinementWeighting weighting) : this(new ModalRefinementInput(input), weighting) { }
    public SharedRefinementWeights(ModalRefinementInput input, SharedRefinementWeighting weighting)
    {
        if (!Enum.IsDefined(weighting)) throw new ArgumentException("精修权重方式无效。");
        var scale = input.Channels.Max(c => c.Samples.Max(s => s.Magnitude));
        var deviations = new List<double[]>(); var evidence = new List<string>();
        for (var c = 0; c < input.Channels.Count; c++)
        {
            var channel = input.Channels[c];
            if (weighting == SharedRefinementWeighting.EqualChannel)
            {
                deviations.Add(Enumerable.Repeat(channel.Samples.Max(s => s.Magnitude), channel.Samples.Count).ToArray());
                evidence.Add(channel.Name + "：按本通道最大幅值归一化；没有使用统计噪声权重。");
                continue;
            }
            var transfer = input.Transfers[c] ?? throw new ArgumentException(channel.Name + "：缺少 H1 自谱、互谱和平均信息，不能估计噪声权重。");
            var quality = transfer.Spectrum.Quality;
            if (quality.UnavailableReason.Length > 0) throw new ArgumentException(channel.Name + "：" + quality.UnavailableReason);
            var byHz = transfer.Spectrum.Bins.Select((b, i) => (b.FrequencyHz, Variance: quality.Variances[i])).ToDictionary(b => b.FrequencyHz, b => b.Variance);
            var std = channel.Samples.Select(s =>
            {
                if (!byHz.TryGetValue(s.FrequencyHz, out var variance) || variance is not { } v)
                    throw new ArgumentException(channel.Name + "：所选频段存在无法估计方差的频点（包括直流、Nyquist 或力谱缺口）。");
                var result = Math.Sqrt(v) / Math.Pow(2 * Math.PI * s.FrequencyHz, 2);
                if (!double.IsFinite(result)) throw new ArgumentException("噪声估计超出数值范围。");
                return result;
            }).ToArray();
            if (std.Max() <= scale * 1e-14) throw new ArgumentException(channel.Name + "：方差接近全零，无法据此建立可靠的噪声权重。");
            deviations.Add(std); evidence.Add(channel.Name + "：" + quality.Summary);
        }
        var maximum = deviations.Max(d => d.Max());
        // Bound the largest/smallest row multiplier to 1000 for noise weighting (weight ratio 1e6).
        Floor = weighting == SharedRefinementWeighting.H1OutputNoise ? Math.Max(maximum * .001, scale * 1e-6) : 0;
        ClampedPoints = deviations.Sum(d => d.Count(s => s < Floor));
        Multipliers = Array.AsReadOnly(deviations.Select(d => (IReadOnlyList<double>)Array.AsReadOnly(d.Select(s => maximum / Math.Max(s, Floor)).ToArray())).ToArray());
        if (Multipliers.SelectMany(m => m).Any(v => !double.IsFinite(v) || v <= 0)) throw new ArgumentException("权重尺度无效。");
        Evidence = string.Join("\n", evidence) + (weighting == SharedRefinementWeighting.H1OutputNoise
            ? $"\n标准差下限 {Floor:G6} m/N；{ClampedPoints} 个频点受限。采用对角近似，未估计频点间或响应间协方差；不提供参数置信区间。" : "");
    }
    public IReadOnlyList<IReadOnlyList<double>> Multipliers { get; }
    public double Floor { get; }
    public int ClampedPoints { get; }
    public string Evidence { get; }
}

/// <summary>A separate refinement of selected common poles. The original scan and residues remain untouched.</summary>
public sealed class SharedModalRefinement
{
    public const string Algorithm = "simo-variable-projection-log-poles-h1-diagonal-v1";
    public const string SingleAlgorithm = "siso-variable-projection-log-poles-h1-diagonal-v1";
    public const string SingleExpandedAlgorithm = "siso-variable-projection-expanded-frequency-v2";
    public const string SharedBoundedAlgorithm = "simo-variable-projection-user-bounds-v2";
    public const string SharedRealAlgorithm = "simo-real-modal-variable-projection-user-bounds-v1";
    public const string SingleBoundedAlgorithm = "siso-variable-projection-user-bounds-v3";
    public const int MaximumBoundedIterations = 100;
    public const int MaximumIterations = 40;
    public const int MaximumExpandedIterations = 80;
    public SharedModalRefinement(AdvancedSharedModalInput input, IReadOnlyList<AdvancedModalResult> baseline, SharedRefinementData data) : this(new ModalRefinementInput(input), baseline, data) { }
    public SharedModalRefinement(ModalRefinementInput input, IReadOnlyList<AdvancedModalResult> baseline, SharedRefinementData data)
    {
        var real = !input.IsSingleResponse && data?.Algorithm == SharedRealAlgorithm;
        var bounded = real || data?.Algorithm == (input.IsSingleResponse ? SingleBoundedAlgorithm : SharedBoundedAlgorithm);
        var expanded = input.IsSingleResponse && data?.Algorithm == SingleExpandedAlgorithm;
        if (data is null || !bounded && !expanded && data.Algorithm != (input.IsSingleResponse ? SingleAlgorithm : Algorithm) || !Enum.IsDefined(data.Weighting) || !Enum.IsDefined(data.Stop) ||
            data.Iterations < 0 || data.Iterations > (bounded ? MaximumBoundedIterations : expanded ? MaximumExpandedIterations : MaximumIterations) || data.Poles is null || data.Channels is null ||
            data.Poles.Count is < 1 or > 8 || data.Channels.Count != input.Channels.Count ||
            (long)input.Channels.Count * input.Channels[0].Samples.Count > 40_000 ||
            data.Weighting == SharedRefinementWeighting.H1OutputNoise && !data.AssumptionsConfirmed ||
            baseline.Count != input.Channels.Count || baseline[0].Selected.Count != data.Poles.Count ||
            !data.Poles.Select(p => p?.OriginalKey).SequenceEqual(baseline[0].Selected.Select(p => p.PoleKey)))
            throw new ArgumentException("精修方法、选择、迭代或噪声假设声明无效。");
        if (input.IsSingleResponse && data.NoiseSourceFingerprint != input.Transfers[0]?.Spectrum.Fingerprint)
            throw new ArgumentException("单响应精修的噪声来源校验不一致。");
        if(bounded)
        {
            if(data.SearchSettings is null || data.Seeds is null || data.Seeds.Count!=data.Poles.Count || data.InitialWeightedError is not { } initial || !double.IsFinite(initial) || initial<0 || data.Stop==SharedRefinementStop.Boundary)
                throw new ArgumentException("自定义精修缺少搜索范围、初值或独立停止原因。");
            data.SearchSettings.Validate(baseline[0].Selected.Select(p=>p.PoleKey).ToArray());
            for(var i=0;i<data.Seeds.Count;i++)
                if(data.Seeds[i] is not { } seed || seed.PoleKey!=data.Poles[i].OriginalKey || !double.IsFinite(seed.FrequencyHz)||seed.FrequencyHz<=0||!double.IsFinite(seed.DampingRatio)||seed.DampingRatio<=0||seed.DampingRatio>=1)
                    throw new ArgumentException("保存的复数精修初值无效。");
            if(!input.IsSingleResponse && data.SearchSettings.SeedSource==ComplexModalSeedSource.Original &&
                !data.Seeds.SequenceEqual(baseline[0].SelectedPoles.Select(p=>new RealModalSeed(p.Key,p.FrequencyHz,p.DampingRatio))))
                throw new ArgumentException("共同精修的原重构初值与已选极点不一致。");
        }
        else if(data.SearchSettings is not null || data.Seeds is not null || data.InitialWeightedError is not null)
            throw new ArgumentException("旧精修算法不能携带自定义搜索范围。");
        var originals = baseline[0].SelectedPoles;
        for (var j = 0; j < data.Poles.Count; j++)
        {
            var p = data.Poles[j];
            if (p is null || !double.IsFinite(p.FrequencyHz) || !double.IsFinite(p.DampingRatio) || p.DampingRatio<=0 || p.DampingRatio>=1 || p.FrequencyHz<=0 || !bounded && (p.DampingRatio is < .0001 or > .199 ||
                p.FrequencyHz <= input.Options.MinimumHz || p.FrequencyHz >= input.Options.MaximumHz ||
                Math.Abs(p.FrequencyHz / originals[j].FrequencyHz - 1) > (expanded ? .20000001 : .05000001) || j > 0 && p.FrequencyHz <= data.Poles[j - 1].FrequencyHz ||
                expanded && (j > 0 && p.FrequencyHz < (originals[j - 1].FrequencyHz + originals[j].FrequencyHz) / 2 ||
                    j < originals.Count - 1 && p.FrequencyHz > (originals[j + 1].FrequencyHz + originals[j].FrequencyHz) / 2)))
                throw new ArgumentException("精修极点越出局部频率范围、次序或阻尼范围。");
            if(bounded)
            {
                var b=data.SearchSettings!.Bounds[j];
                if(p.FrequencyHz<b.MinimumFrequencyHz*(1-1e-12)||p.FrequencyHz>b.MaximumFrequencyHz*(1+1e-12)||p.DampingRatio<b.MinimumDampingRatio*(1-1e-12)||p.DampingRatio>b.MaximumDampingRatio*(1+1e-12))
                    throw new ArgumentException("复数精修参数超出保存的逐阶范围。");
            }
        }
        for (var c = 0; c < data.Channels.Count; c++)
        {
            var channel = data.Channels[c];
            if (channel is null || channel.MeasurementId != input.Channels[c].Id || channel.Residues is null ||
                !channel.Residues.Select(r => r?.PoleKey).SequenceEqual(data.Poles.Select(p => p.OriginalKey)) ||
                channel.Residues.Any(r => r is null || !double.IsFinite(r.Real) || !double.IsFinite(r.Imaginary)) ||
                !double.IsFinite(channel.UpperResidual) || !double.IsFinite(channel.LowerResidual)) throw new ArgumentException("精修响应参数无效。");
            if (real && channel.Residues.Any(r => r.Real != 0)) throw new ArgumentException("共同实模态必须保留实数贡献，不能载入一般复留数。");
            if (real && channel.Residues.Where((r, j) => !double.IsFinite(-2 * data.Poles[j].Pole.Imaginary * r.Imaginary)).Any())
                throw new ArgumentException("共同实模态贡献换算溢出。");
        }
        Data = data with { Poles = Array.AsReadOnly(data.Poles.ToArray()), Channels = Array.AsReadOnly(data.Channels.Select(c => c with { Residues = Array.AsReadOnly(c.Residues.ToArray()) }).ToArray()) };
        Data=Data with {SearchSettings=data.SearchSettings is { } settings?settings with {Bounds=Array.AsReadOnly(settings.Bounds.ToArray())}:null,Seeds=data.Seeds is { } seeds?Array.AsReadOnly(seeds.ToArray()):null};
        Bounds=Array.AsReadOnly(originals.Select((p,i)=>data.SearchSettings?.Bounds[i]??new RealModalBounds(p.Key,
            Math.Max(Math.Max(p.FrequencyHz*(expanded ? .8 : .95),input.Options.MinimumHz*(1+1e-9)),i==0?0:(originals[i-1].FrequencyHz+p.FrequencyHz)/2),
            Math.Min(Math.Min(p.FrequencyHz*(expanded?1.2:1.05),input.Options.MaximumHz*(1-1e-9)),i==originals.Count-1?double.MaxValue:(originals[i+1].FrequencyHz+p.FrequencyHz)/2),.0001,.199)).ToArray());
        Boundaries=Array.AsReadOnly(data.Poles.Select((p,i)=>new RealModalBoundary(i+1,p.OriginalKey,p.FrequencyHz,p.DampingRatio,Bounds[i],RealModalBoundary.Classify(p.FrequencyHz,Bounds[i].MinimumFrequencyHz,Bounds[i].MaximumFrequencyHz),RealModalBoundary.Classify(p.DampingRatio,Bounds[i].MinimumDampingRatio,Bounds[i].MaximumDampingRatio))).ToArray());
        Weights = new(input, data.Weighting);
        Samples = Array.AsReadOnly(input.Channels.Select((c, i) => (IReadOnlyList<FrfSample>)Array.AsReadOnly(c.Samples.Select(s => new FrfSample(s.FrequencyHz, ResponseAt(i, s.FrequencyHz))).ToArray())).ToArray());
        if (Samples.SelectMany(s => s).Any(s => !double.IsFinite(s.Magnitude))) throw new ArgumentException("精修重构溢出。");
        RelativeErrors = Array.AsReadOnly(input.Channels.Select((c, i) =>
        {
            var scale = c.Samples.Max(s => s.Magnitude);
            return Math.Sqrt(c.Samples.Select((s, k) => Square((s.Value - Samples[i][k].Value) / scale)).Sum() / c.Samples.Sum(s => Square(s.Value / scale)));
        }).ToArray());
        var commonScale = input.Channels.Max(c => c.Samples.Max(s => s.Magnitude));
        double Error(bool refined)
        {
            var numerator = 0d; var denominator = 0d;
            for (var c = 0; c < input.Channels.Count; c++)
                for (var k = 0; k < input.Channels[c].Samples.Count; k++)
                {
                    var h = input.Channels[c].Samples[k].Value / commonScale; var w = Weights.Multipliers[c][k];
                    var model = (refined ? Samples[c][k].Value : baseline[c].Samples[k].Value) / commonScale;
                    numerator += Square((h - model) * w); denominator += Square(h * w);
                }
            return Math.Sqrt(numerator / denominator);
        }
        BeforeWeightedError = Error(false); AfterWeightedError = Error(true);
        if (!double.IsFinite(AfterWeightedError) || AfterWeightedError > (bounded ? data.InitialWeightedError!.Value : BeforeWeightedError) * (1 + 1e-8) + 1e-12)
            throw new ArgumentException("精修目标未改善，原结果保留。");
        Review = new(input, baseline, this);
    }
    private static double Square(Complex v) => v.Real * v.Real + v.Imaginary * v.Imaginary;
    public IReadOnlyList<RealModalBounds> Bounds { get; }
    public IReadOnlyList<RealModalBoundary> Boundaries { get; }
    public string StopDescription=>Data.Stop switch {SharedRefinementStop.Converged=>"满足数值停止条件",SharedRefinementStop.IterationLimit=>"达到迭代上限",SharedRefinementStop.NoProgress=>"未找到进一步有效下降",_=>"旧结果触及边界（未单独保存停止原因）"};
    public IReadOnlyList<string> InitializationNotes=>Data.Seeds?.SelectMany((s,i)=>
    {
        var b=Bounds[i];var notes=new List<string>();
        if(s.FrequencyHz<b.MinimumFrequencyHz||s.FrequencyHz>b.MaximumFrequencyHz) notes.Add($"第 {i+1} 阶频率初值 {s.FrequencyHz:G7} Hz 调整至 {Math.Clamp(s.FrequencyHz,b.MinimumFrequencyHz,b.MaximumFrequencyHz):G7} Hz");
        if(s.DampingRatio<b.MinimumDampingRatio||s.DampingRatio>b.MaximumDampingRatio) notes.Add($"第 {i+1} 阶阻尼初值 {100*s.DampingRatio:G6}% 调整至 {100*Math.Clamp(s.DampingRatio,b.MinimumDampingRatio,b.MaximumDampingRatio):G6}%");
        return notes;
    }).ToArray()??[];
    public SharedRefinementData Data { get; }
    public SharedRefinementReview Review { get; }
    public SharedRefinementWeights Weights { get; }
    public IReadOnlyList<IReadOnlyList<FrfSample>> Samples { get; }
    public IReadOnlyList<double> RelativeErrors { get; }
    public double BeforeWeightedError { get; }
    public double AfterWeightedError { get; }
    public Complex ResponseAt(int channel, double hz)
    {
        var s = new Complex(0, 2 * Math.PI * hz); var c = Data.Channels[channel];
        var value = new Complex(c.UpperResidual - c.LowerResidual / (s.Imaginary * s.Imaginary), 0);
        for (var j = 0; j < Data.Poles.Count; j++)
        {
            var residue = new Complex(c.Residues[j].Real, c.Residues[j].Imaginary); var pole = Data.Poles[j].Pole;
            value += residue / (s - pole) + Complex.Conjugate(residue) / (s - Complex.Conjugate(pole));
        }
        return value;
    }
}
