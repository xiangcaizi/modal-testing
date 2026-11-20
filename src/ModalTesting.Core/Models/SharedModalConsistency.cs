using System.Numerics;

namespace ModalTesting.Core.Models;

public sealed record SharedConsistencyOptions(double MinimumMac = .95, double MaximumRelativeError = .10,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SharedCandidateReviewOptions? Review = null)
{
    public void Validate()
    {
        Review?.Validate();
        if (!double.IsFinite(MinimumMac) || MinimumMac is < .8 or > 1 || !double.IsFinite(MaximumRelativeError) || MaximumRelativeError is < .001 or > .5)
            throw new ArgumentException("复 MAC 下限须为 0.8—1，逐阶重构相对误差上限须为 0.1%—50%。");
    }
}
public sealed record SharedChannelEstimate(Guid MeasurementId, IReadOnlyList<ModalResidue> Residues, double UpperResidual, double LowerResidual);
public sealed record SharedOrderEstimate(int Order, string? Failure, IReadOnlyList<SharedChannelEstimate> Channels);
public sealed record SharedPoleEvidence(string PoleKey, double? Mac, int Consecutive, int SupportedResponses, double? MaximumRelativeError, bool Passed, string Reason);
public sealed record SharedModePair(string FirstKey, string SecondKey, double FirstHz, double SecondHz, double GapHz, double WidthRatio, double? Mac, string Reason);

/// <summary>Response-residue consistency, distinct from polyreference participation-factor stability.</summary>
public sealed class SharedModalConsistency
{
    public const string Algorithm = "equal-channel-complex-mac-lsfd-v1";
    public const double SupportFraction = .01;
    public const double MinimumPeakFraction = 1e-4;
    public SharedModalConsistency(AdvancedSharedModalInput input, AdvancedModalResult scan, SharedConsistencyOptions options, IEnumerable<SharedOrderEstimate> estimates)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(scan); ArgumentNullException.ThrowIfNull(options); ArgumentNullException.ThrowIfNull(estimates);
        options.Validate();
        if (!ReferenceEquals(input.Channels[0].Response,scan.Input) || input.Options!=scan.Options) throw new ArgumentException("响应一致性检查与扫描来源不一致。");
        var rows=estimates.ToArray();
        if(rows.Length!=scan.Orders.Count) throw new ArgumentException("逐阶响应一致性记录不完整。");
        var evidence=new Dictionary<string,SharedPoleEvidence>(); var vectors=new Dictionary<string,Complex[]>();
        var snapshots=new List<SharedOrderEstimate>();
        for(var n=0;n<rows.Length;n++)
        {
            var row=rows[n];var order=scan.Orders[n];
            if(row is null || row.Order!=order.Order || row.Channels is null || row.Failure?.Length>500 || row.Failure is not null && row.Channels.Count!=0)
                throw new ArgumentException("逐阶响应一致性记录无效。");
            if(row.Failure is { } failure)
            {
                foreach(var p in order.Poles)evidence.Add(p.Key,new(p.Key,null,0,0,null,false,"本阶留数不可用："+failure));
                snapshots.Add(new(row.Order,failure,Array.Empty<SharedChannelEstimate>()));continue;
            }
            if(order.Failure is not null || order.Poles.Count==0 || row.Channels.Count!=input.Channels.Count) throw new ArgumentException("本阶没有可用极点或响应数量不符。");
            var fits=new List<AdvancedModalResult>();var copies=new List<SharedChannelEstimate>();
            for(var i=0;i<row.Channels.Count;i++)
            {
                var c=row.Channels[i];
                if(c is null || c.MeasurementId!=input.Channels[i].Definition.Id || c.Residues is null || c.Residues.Any(r=>r is null) ||
                    !c.Residues.Select(r=>r.PoleKey).SequenceEqual(order.Poles.Select(p=>p.Key))) throw new ArgumentException("逐阶留数必须覆盖该阶全部极点，并保持响应顺序。");
                fits.Add(new(input.Channels[i].Response,input.Options,scan.Orders,c.Residues,c.UpperResidual,c.LowerResidual));
                copies.Add(c with {Residues=Array.AsReadOnly(c.Residues.ToArray())});
            }
            var error=fits.Max(c=>c.RelativeError!.Value);
            foreach(var p in order.Poles)
            {
                var vector=fits.Select(c=>{var r=c.Selected.Single(r=>r.PoleKey==p.Key);return new Complex(r.Real,r.Imaginary)/c.Band.Max(s=>s.Magnitude);}).ToArray();
                var peaks=vector.Select(v=>v.Magnitude/(2*Math.PI*p.FrequencyHz*p.DampingRatio)).ToArray();
                var maximum=peaks.Max();var supported=peaks.Count(v=>double.IsFinite(v) && v>=MinimumPeakFraction && v>=maximum*SupportFraction);
                vectors[p.Key]=vector;
                double? mac=null;var passed=false;var consecutive=0;var reasons=new List<string>();
                if(p.PreviousIndex is { } index && evidence.TryGetValue($"{p.Order-2}:{index}",out var previous))
                {
                    if(vectors.TryGetValue(previous.PoleKey,out var prior)) mac=ComplexMac(vector,prior);
                    if(mac is null) reasons.Add("相邻阶次留数不可比较");
                    else if(mac<options.MinimumMac) reasons.Add($"MAC {mac:G5} 低于 {options.MinimumMac:G4}");
                    if(previous.SupportedResponses<2) reasons.Add("上一阶有效响应少于 2");
                    if(previous.MaximumRelativeError is null || previous.MaximumRelativeError>options.MaximumRelativeError) reasons.Add("上一阶重构误差不满足上限");
                    passed=mac>=options.MinimumMac && previous.SupportedResponses>=2 && previous.MaximumRelativeError<=options.MaximumRelativeError;
                    consecutive=previous.Consecutive;
                }
                else reasons.Add("无相邻阶次匹配");
                if(supported<2) reasons.Add("有效响应少于 2，相关性证据不足");
                if(error>options.MaximumRelativeError) reasons.Add($"本阶最大通道误差 {error:P2} 超过上限");
                if(p.Stability!=PoleStability.FrequencyAndDamping) reasons.Add("频率/阻尼未同时稳定");
                passed=passed && supported>=2 && error<=options.MaximumRelativeError && p.Stability==PoleStability.FrequencyAndDamping;
                evidence.Add(p.Key,new(p.Key,mac,passed ? consecutive+1 : 0,supported,error,passed,reasons.Count==0 ? "频率、阻尼、响应分量及逐阶误差均通过" : string.Join("；",reasons)));
            }
            snapshots.Add(new(row.Order,null,copies.AsReadOnly()));
        }
        Input=input;Scan=scan;Options=options;Estimates=snapshots.AsReadOnly();Evidence=Array.AsReadOnly(scan.Poles.Select(p=>evidence[p.Key]).ToArray());
        Review = options.Review is null ? null : new SharedCandidateReview(this, options.Review);
    }
    public AdvancedSharedModalInput Input { get; }
    public AdvancedModalResult Scan { get; }
    public SharedConsistencyOptions Options { get; }
    public IReadOnlyList<SharedOrderEstimate> Estimates { get; }
    public IReadOnlyList<SharedPoleEvidence> Evidence { get; }
    public SharedCandidateReview? Review { get; }
    public static double? ComplexMac(IReadOnlyList<Complex> first,IReadOnlyList<Complex> second)
    {
        if(first.Count!=second.Count || first.Count<2) throw new ArgumentException("复 MAC 需要相同维数且至少两个响应。");
        if(first.Concat(second).Any(v=>!double.IsFinite(v.Magnitude))) return null;
        var a=first.Max(v=>v.Magnitude);var b=second.Max(v=>v.Magnitude);if(a==0 || b==0)return null;
        var dot=Complex.Zero;double aa=0,bb=0;
        for(var i=0;i<first.Count;i++){var x=first[i]/a;var y=second[i]/b;dot+=Complex.Conjugate(x)*y;aa+=x.Magnitude*x.Magnitude;bb+=y.Magnitude*y.Magnitude;}
        return Math.Clamp(dot.Magnitude*dot.Magnitude/(aa*bb),0,1);
    }
    public static IReadOnlyList<SharedModePair> CompareSelected(AdvancedSharedModalResult result)
    {
        var poles=result.Scan.SelectedPoles;var pairs=new List<SharedModePair>();
        var spacing=result.Scan.Band.Zip(result.Scan.Band.Skip(1),(a,b)=>b.FrequencyHz-a.FrequencyHz).Max();
        var vectors=Enumerable.Range(0,poles.Count).Select(j=>result.Channels.Select(c=>new Complex(c.Selected[j].Real,c.Selected[j].Imaginary)/c.Band.Max(s=>s.Magnitude)).ToArray()).ToArray();
        for(var i=0;i<poles.Count;i++)for(var j=i+1;j<poles.Count;j++)
        {
            var a=poles[i];var b=poles[j];var gap=Math.Abs(a.FrequencyHz-b.FrequencyHz);var ratio=gap/(a.FrequencyHz*a.DampingRatio+b.FrequencyHz*b.DampingRatio);
            var mac=ComplexMac(vectors[i],vectors[j]);var reasons=new List<string>();
            if(ratio<1)reasons.Add("共振半宽重叠");if(gap<2*spacing)reasons.Add("间距小于两条频率行，分辨率需复核");
            if(mac>=.95)reasons.Add("响应分布高度相关，不能仅靠分量区分");if(mac is null)reasons.Add("复分量不可比较");
            pairs.Add(new(a.Key,b.Key,a.FrequencyHz,b.FrequencyHz,gap,ratio,mac,reasons.Count==0 ? "未触发重叠/相关/分辨率提示；不代表已确认可分辨" : string.Join("；",reasons)));
        }
        return pairs.AsReadOnly();
    }
}
