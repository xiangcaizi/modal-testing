using System.Numerics;

namespace ModalTesting.Core.Models;
public sealed record VersionCurveSample(double FrequencyHz, Complex Input, Complex? A, Complex? B);
public sealed record VersionCandidateChange(string Key, double FrequencyHz, int Order, string StatusA, string StatusB,
    bool SelectedA, bool SelectedB, string ReasonA, string ReasonB)
{
    public bool StatusChanged => StatusA != StatusB;
    public bool SelectionChanged => SelectedA != SelectedB;
    public bool Changed => StatusChanged || SelectionChanged;
}
public sealed partial class ModalVersionComparison
{
    public bool SingleCurvesAvailable => InputsMatch && A.Single?.Selected.Count > 0 && B.Single?.Selected.Count > 0;
    public string SingleCurveStatus => A.Single is null || B.Single is null ? "曲线对照需要选择两个单响应版本。" : !InputsMatch
        ? "输入、测点、单位或 H1 来源不同，不叠加曲线；两侧参数仍可查看。" : !SingleCurvesAvailable
        ? "两侧都提交重构后才能叠加；尚未重构的扫描仍可比较候选。" : ErrorsComparable
        ? "相同输入与频段；A 为实线、B 为虚线。按各版本保存的采用状态显示；未采用精修时使用原重构。"
        : "输入相同、频段不同；各自只画保存频段内的结果，不外推。整段误差不计算差值。";
    public IReadOnlyList<VersionCurveSample> SingleCurves()
    {
        if (!SingleCurvesAvailable) throw new ArgumentException(SingleCurveStatus);
        var a=A.Single!;var b=B.Single!;
        Complex? Value(AdvancedModalResult r,double f)=>f>=r.Band[0].FrequencyHz && f<=r.Band[^1].FrequencyHz ? r.AdoptedRefinement?.ResponseAt(0,f) ?? r.ResponseAt(f) : null;
        return a.Input.Samples.Where(s=>s.FrequencyHz>=Math.Min(a.Band[0].FrequencyHz,b.Band[0].FrequencyHz) && s.FrequencyHz<=Math.Max(a.Band[^1].FrequencyHz,b.Band[^1].FrequencyHz))
            .Select(s=>new VersionCurveSample(s.FrequencyHz,s.Value,Value(a,s.FrequencyHz),Value(b,s.FrequencyHz))).ToArray();
    }
    public bool SameSingleScan => InputsMatch && A.Single is { } a && B.Single is { } b && a.Options==b.Options &&
        a.Orders.Count==b.Orders.Count && a.Orders.Zip(b.Orders).All(pair=>pair.First.Order==pair.Second.Order && pair.First.EffectiveRank==pair.Second.EffectiveRank &&
            pair.First.ExcludedPoles==pair.Second.ExcludedPoles && pair.First.Failure==pair.Second.Failure && pair.First.Poles.SequenceEqual(pair.Second.Poles));
    // A policy-only comparison also requires identical saved LSFD evidence when both sides have it.
    public bool CandidateChangesAvailable => SameSingleScan && (A.Single!.CandidateReview is not { } a || B.Single!.CandidateReview is not { } b ||
        a.Data.Estimates.Count==b.Data.Estimates.Count && a.Data.Estimates.Zip(b.Data.Estimates).All(pair=>pair.First.Order==pair.Second.Order && pair.First.Failure==pair.Second.Failure &&
            pair.First.UpperResidual==pair.Second.UpperResidual && pair.First.LowerResidual==pair.Second.LowerResidual && pair.First.Residues.SequenceEqual(pair.Second.Residues)));
    public string CandidateComparisonStatus => !SameSingleScan ? "输入或扫描内容不同，不自动按极点键配对；请使用上方人工候选对照。" : !CandidateChangesAvailable
        ? "扫描极点相同，但逐阶估计不同；不能把状态变化仅归因于推荐规则。"
        : "输入和完整扫描内容相同；比较推荐状态与已提交选择。候选键只在这两份相同扫描中对应，不代表物理模态身份。";
    public IReadOnlyList<VersionCandidateChange> CandidateChanges()
    {
        if (!CandidateChangesAvailable) throw new ArgumentException(CandidateComparisonStatus);
        var a=A.Single!;var b=B.Single!;
        (string Status,string Reason) Evidence(AdvancedModalResult scan,ModalPole pole)
        {
            if(scan.CandidateReview?.Evidence.Single(e=>e.PoleKey==pole.Key) is { } e)
                return(e.Status switch {SharedCandidateStatus.Recommended=>"满足推荐",SharedCandidateStatus.NeedsReview=>"待复核",_=>"不推荐"},e.Reason);
            return(pole.Consecutive>=scan.Options.StableTransitions?"旧规则稳定":"旧规则未稳定","旧扫描仅检查跨阶频率/阻尼稳定，尚无逐阶质量复核。");
        }
        return a.Poles.Select(p=>
        {
            var x=Evidence(a,p);var y=Evidence(b,p);
            return new VersionCandidateChange(p.Key,p.FrequencyHz,p.Order,x.Status,y.Status,a.Selected.Any(r=>r.PoleKey==p.Key),b.Selected.Any(r=>r.PoleKey==p.Key),x.Reason,y.Reason);
        }).OrderBy(p=>p.FrequencyHz).ThenBy(p=>p.Order).ToArray();
    }
}
