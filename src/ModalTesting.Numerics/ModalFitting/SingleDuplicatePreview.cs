using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

public enum DuplicateChoice { Both, OnlyA, OnlyB }
public sealed record DuplicateVariant(DuplicateChoice Choice, string Label, IReadOnlyList<string> Keys,
    AdvancedModalResult? Model, double? LocalError, string? Failure);

/// <summary>Three independent LSFD previews of the same draft. No recommendation or persistent-state mutation.</summary>
public sealed record SingleDuplicatePreview(SingleDuplicatePair Pair, double MinimumHz, double MaximumHz, IReadOnlyList<DuplicateVariant> Variants)
{
    public static SingleDuplicatePreview Calculate(AdvancedModalResult scan, IReadOnlyList<string> keys, string pairKey, CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var pair=SingleDuplicateCandidates.Find(scan,keys).SingleOrDefault(p=>p.Key==pairKey) ?? throw new ArgumentException("当前勾选中没有这组断链候选，请重新打开复核。");
        var spacing=scan.Band.Zip(scan.Band.Skip(1),(a,b)=>b.FrequencyHz-a.FrequencyHz).Max();
        var width=Math.Max(3*spacing,5*Math.Max(pair.A.FrequencyHz*pair.A.DampingRatio,pair.B.FrequencyHz*pair.B.DampingRatio));
        var low=Math.Max(scan.Band[0].FrequencyHz,Math.Min(pair.A.FrequencyHz,pair.B.FrequencyHz)-width);
        var high=Math.Min(scan.Band[^1].FrequencyHz,Math.Max(pair.A.FrequencyHz,pair.B.FrequencyHz)+width);
        var local=scan.Band.Where(s=>s.FrequencyHz>=low&&s.FrequencyHz<=high).ToArray();
        var results=new List<DuplicateVariant>();
        foreach(var choice in Enum.GetValues<DuplicateChoice>())
        {
            token.ThrowIfCancellationRequested();
            var kept=keys.Where(k=>choice==DuplicateChoice.Both || k!=(choice==DuplicateChoice.OnlyA?pair.B.Key:pair.A.Key)).ToArray();
            var label=choice switch {DuplicateChoice.Both=>"保留两者（当前勾选）",DuplicateChoice.OnlyA=>"仅保留 A",_=>"仅保留 B"};
            try
            {
                var model=AdvancedModalIdentifier.Reconstruct(scan,kept,token);
                var scale=local.Max(p=>p.Magnitude);
                if (!(scale>0)) throw new ArgumentException("局部频段没有可比较的信号能量。");
                var error=Math.Sqrt(local.Sum(p=>Math.Pow(((p.Value-model.ResponseAt(p.FrequencyHz))/scale).Magnitude,2))/local.Sum(p=>Math.Pow(p.Magnitude/scale,2)));
                if(!double.IsFinite(error)) throw new ArithmeticException("局部误差无法计算。");
                results.Add(new(choice,label,Array.AsReadOnly(kept),model,error,null));
            }
            catch(Exception e) when(e is ArgumentException or ArithmeticException or InvalidOperationException or MathNet.Numerics.NonConvergenceException)
            { results.Add(new(choice,label,Array.AsReadOnly(kept),null,null,e.Message)); }
        }
        token.ThrowIfCancellationRequested();
        return new(pair,low,high,results.AsReadOnly());
    }
}
