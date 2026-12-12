using System.Text.Json.Serialization;

namespace ModalTesting.Core.Models;

public enum RealModalSeedSource { Original, ComplexRefinement, PreviousRealModal }
public enum ModalBoundState { Interior, Lower, Upper, Fixed }
public sealed record RealModalBounds(string PoleKey, double MinimumFrequencyHz, double MaximumFrequencyHz,
    double MinimumDampingRatio, double MaximumDampingRatio)
{
    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(PoleKey)) throw new ArgumentException("模态标识不能为空。");
        if(!ValidRange(MinimumFrequencyHz,MaximumFrequencyHz) || !double.IsFinite(Math.Pow(2*Math.PI*MaximumFrequencyHz,2)))
            throw new ArgumentException("频率范围无效：需要 0 < 下限 ≤ 上限，且数值有限。");
        if(!ValidRange(MinimumDampingRatio,MaximumDampingRatio) || MaximumDampingRatio>=1)
            throw new ArgumentException("阻尼范围无效：需要 0% < 下限 ≤ 上限 < 100%。");
    }
    private static bool ValidRange(double low,double high) => double.IsFinite(low) && double.IsFinite(high) && low > 0 && high >= low &&
        (high == low || Math.Log(high) > Math.Log(low));
}

/// <summary>Resolved per-pole bounds are authoritative. Defaults describe how the editable table was generated.</summary>
public sealed record RealModalSearchSettings(RealModalSeedSource SeedSource, double FrequencyPercent,
    double MinimumDampingRatio, double MaximumDampingRatio, IReadOnlyList<RealModalBounds> Bounds)
{
    public static (double Low, double High) SuggestedDampingRange(IEnumerable<RealModalSeed> seeds)
    {
        var values = seeds.Select(s => s.DampingRatio).ToArray();
        return values.Length == 0 ? (.0001, .199) :
            (Math.Max(double.Epsilon, Math.Min(.0001, values.Min() / 2)), Math.Min(Math.BitDecrement(1d), Math.Max(.199, values.Max() * 1.5)));
    }
    [JsonIgnore] public string SourceId => SeedSource switch { RealModalSeedSource.Original=>"original",RealModalSeedSource.ComplexRefinement=>"refinement",_=>"real-modal" };
    public void Validate(IReadOnlyList<string> keys)
    {
        if (!Enum.IsDefined(SeedSource) || !double.IsFinite(FrequencyPercent) || FrequencyPercent<=0 ||
            !double.IsFinite(MinimumDampingRatio) || !double.IsFinite(MaximumDampingRatio) || MinimumDampingRatio<=0 ||
            MaximumDampingRatio>=1 || MaximumDampingRatio<MinimumDampingRatio || Bounds is null || Bounds.Count!=keys.Count || keys.Count is <1 or >8)
            throw new ArgumentException("搜索设置无效；请填写正的频率偏移比例和 0%—100% 以内的阻尼范围。");
        for(var i=0;i<keys.Count;i++)
        {
            if(Bounds[i] is not { } b || b.PoleKey!=keys[i]) throw new ArgumentException("逐阶搜索范围与已选模态不一致。");
            b.Validate();
        }
    }
    public static IReadOnlyList<RealModalSeed> Seeds(AdvancedModalResult baseline,RealModalSeedSource source) => source switch
    {
        RealModalSeedSource.Original => baseline.SelectedPoles.Select(p=>new RealModalSeed(p.Key,p.FrequencyHz,p.DampingRatio)).ToArray(),
        RealModalSeedSource.ComplexRefinement when baseline.Refinement is { } r => r.Data.Poles.Select(p=>new RealModalSeed(p.OriginalKey,p.FrequencyHz,p.DampingRatio)).ToArray(),
        RealModalSeedSource.PreviousRealModal when baseline.RealModal is { } r => r.Data.Modes.Select(p=>new RealModalSeed(p.PoleKey,p.FrequencyHz,p.DampingRatio)).ToArray(),
        _ => throw new ArgumentException("所选初值来源尚无计算结果。")
    };
    public static RealModalBounds DefaultBounds(RealModalSeed seed,double percent,double lowDamping,double highDamping,double bandLow,double bandHigh) =>
        new(seed.PoleKey,Math.Max(bandLow,seed.FrequencyHz*(1-percent/100)),Math.Min(bandHigh,seed.FrequencyHz*(1+percent/100)),lowDamping,highDamping);
}

public sealed record RealModalBoundary(int Number, string PoleKey, double FrequencyHz,double DampingRatio,
    RealModalBounds Bounds, ModalBoundState FrequencyState, ModalBoundState DampingState)
{
    public bool TouchesBoundary => FrequencyState is ModalBoundState.Lower or ModalBoundState.Upper || DampingState is ModalBoundState.Lower or ModalBoundState.Upper;
    public string FrequencyRange => $"{Bounds.MinimumFrequencyHz:G7}—{Bounds.MaximumFrequencyHz:G7} Hz";
    public string DampingRange => $"{100*Bounds.MinimumDampingRatio:G6}—{100*Bounds.MaximumDampingRatio:G6}%";
    public string Summary => string.Join("；",new[]{Describe("频率",FrequencyState,FrequencyHz,"Hz"),Describe("阻尼",DampingState,100*DampingRatio,"%")}.Where(s=>s.Length>0)) is {Length:>0} text ? text : "未触及边界";
    private static string Describe(string name,ModalBoundState state,double value,string unit) => state switch
    {
        ModalBoundState.Lower=>$"{name}达到下限 {value:G7} {unit}",ModalBoundState.Upper=>$"{name}达到上限 {value:G7} {unit}",
        ModalBoundState.Fixed=>$"{name}固定为 {value:G7} {unit}",_=>""
    };
    public static ModalBoundState Classify(double value,double low,double high)
    {
        if(low==high) return ModalBoundState.Fixed;
        var fromLow=Math.Log(value/low);var fromHigh=Math.Log(high/value);
        if(Math.Min(fromLow,fromHigh)>=1e-7) return ModalBoundState.Interior;
        return fromLow<=fromHigh ? ModalBoundState.Lower : ModalBoundState.Upper;
    }
}
