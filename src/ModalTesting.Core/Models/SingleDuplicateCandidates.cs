namespace ModalTesting.Core.Models;

/// <summary>Observations about two selected, disjoint tracks; never a physical identity or deletion decision.</summary>
public sealed record SingleDuplicatePair(ModalPole A, ModalPole B, int MissingOrder, double FrequencyDifference,
    double DampingDifference, bool FailedOrder, bool CoexistingPoles, bool AmbiguousPartner)
{
    public string Key => A.Key + "/" + B.Key;
    public string Label => $"A {A.FrequencyHz:G6} Hz（{A.Order} 阶） / B {B.FrequencyHz:G6} Hz（{B.Order} 阶）";
    public string Evidence => $"两条候选链相隔模型阶次 {MissingOrder}；频率差 {FrequencyDifference:P3}，阻尼相对差 {DampingDifference:P2}。\n" +
        (FailedOrder ? "中间阶次计算失败，断链不能作为重复证据。\n" : "") +
        (CoexistingPoles ? "扫描中存在同阶同时出现的相近极点，可能是不同模态。\n" : "") +
        (AmbiguousPartner ? "存在多个可能配对的候选，身份有歧义。\n" : "") +
        "以上仅提示断链相近，不确认同一物理模态。曲线和误差来自同一份输入，误差更小不保证模态数或参数更准确。";
}

public static class SingleDuplicateCandidates
{
    public static IReadOnlyList<SingleDuplicatePair> Find(AdvancedModalResult scan, IEnumerable<string> selectedKeys)
    {
        ArgumentNullException.ThrowIfNull(scan); ArgumentNullException.ThrowIfNull(selectedKeys);
        var keys = selectedKeys.ToArray(); var byKey = scan.Poles.ToDictionary(p => p.Key);
        if (keys.Length > 16 || keys.Distinct().Count() != keys.Length || keys.Any(k => !byKey.ContainsKey(k)))
            throw new ArgumentException("复核需要当前扫描中不超过 16 个且不重复的勾选候选。");
        var roots = SingleScanDiagnostics.ChainRoots(scan);
        var chains = scan.Poles.GroupBy(p => roots[p.Key]).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Order).ToArray());
        bool Near(ModalPole a, ModalPole b) => Math.Abs(a.FrequencyHz-b.FrequencyHz)/Math.Min(a.FrequencyHz,b.FrequencyHz) <= scan.Options.FrequencyTolerance &&
            Math.Abs(a.DampingRatio-b.DampingRatio)/Math.Min(a.DampingRatio,b.DampingRatio) <= scan.Options.DampingTolerance;
        var pairs = new List<SingleDuplicatePair>();
        for (var i=0;i<keys.Length;i++) for (var j=i+1;j<keys.Length;j++)
        {
            var a=byKey[keys[i]]; var b=byKey[keys[j]];
            if (roots[a.Key]==roots[b.Key] || !Near(a,b)) continue;
            var ca=chains[roots[a.Key]]; var cb=chains[roots[b.Key]];
            if (ca[0].Order>cb[0].Order) { (a,b)=(b,a);(ca,cb)=(cb,ca); }
            if (cb[0].Order-ca[^1].Order!=4) continue;
            var missing=ca[^1].Order+2;
            var coexist=scan.Orders.Any(o=>o.Poles.Any(x=>Near(x,a)&&o.Poles.Any(y=>x.Key!=y.Key&&Near(y,b))));
            pairs.Add(new(a,b,missing,Math.Abs(a.FrequencyHz-b.FrequencyHz)/Math.Min(a.FrequencyHz,b.FrequencyHz),
                Math.Abs(a.DampingRatio-b.DampingRatio)/Math.Min(a.DampingRatio,b.DampingRatio),scan.Orders.Single(o=>o.Order==missing).Failure is not null,coexist,false));
        }
        return pairs.Select(p=>p with { AmbiguousPartner=new[]{p.A.Key,p.B.Key}.Any(k=>pairs.Count(x=>x.A.Key==k||x.B.Key==k)>1) })
            .OrderBy(p=>p.A.FrequencyHz).ThenBy(p=>p.MissingOrder).ThenBy(p=>p.Key,StringComparer.Ordinal).ToArray();
    }
}
