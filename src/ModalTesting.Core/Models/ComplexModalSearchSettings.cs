namespace ModalTesting.Core.Models;

public enum ComplexModalSeedSource { Original, PreviousComplex }
public sealed record ComplexModalSearchSettings(ComplexModalSeedSource SeedSource,double FrequencyPercent,
    double MinimumDampingRatio,double MaximumDampingRatio,IReadOnlyList<RealModalBounds> Bounds)
{
    public void Validate(IReadOnlyList<string> keys)
    {
        if(!Enum.IsDefined(SeedSource)) throw new ArgumentException("复数精修初值来源无效。");
        new RealModalSearchSettings(RealModalSeedSource.Original,FrequencyPercent,MinimumDampingRatio,MaximumDampingRatio,Bounds).Validate(keys);
    }
    public static IReadOnlyList<RealModalSeed> Seeds(AdvancedModalResult baseline,ComplexModalSeedSource source)=>source switch
    {
        ComplexModalSeedSource.Original=>baseline.SelectedPoles.Select(p=>new RealModalSeed(p.Key,p.FrequencyHz,p.DampingRatio)).ToArray(),
        ComplexModalSeedSource.PreviousComplex when baseline.Refinement is { } fit=>fit.Data.Poles.Select(p=>new RealModalSeed(p.OriginalKey,p.FrequencyHz,p.DampingRatio)).ToArray(),
        _=>throw new ArgumentException("尚无可继续的复数精修结果。")
    };
}
