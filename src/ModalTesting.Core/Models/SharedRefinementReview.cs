using System.Numerics;

namespace ModalTesting.Core.Models;

public enum RefinementReviewStatus { NeedsReview, NoiseUnavailable, AssumptionsUnconfirmed, ConditionalFit }
public sealed record RefinementChannelReview(Guid MeasurementId, string Name, double BeforeLocalError, double AfterLocalError,
    double? BeforeResidualToNoise, double? AfterResidualToNoise, double? BeforeModalToNoise, double? AfterModalToNoise,
    bool ResidualIncreased, string NoiseUnavailable, string Reason);
public sealed record RefinementPoleReview(string PoleKey, double BeforeHz, double AfterHz, double BeforeDamping, double AfterDamping,
    double MinimumHz, double MaximumHz, int Rows, bool Covered, bool BeforeResolved, bool AfterResolved,
    RefinementReviewStatus Status, IReadOnlyList<RefinementChannelReview> Channels, string Reason)
{
    public double FrequencyChangePercent => 100 * (AfterHz / BeforeHz - 1);
    public double DampingChangePoints => 100 * (AfterDamping - BeforeDamping);
}

/// <summary>In-sample review of committed reconstruction versus refinement. Never reassigns scan stability or recommendations.</summary>
public sealed class SharedRefinementReview
{
    public const string Algorithm = "shared-refinement-fixed-union-window-review-v1";
    public const double MaximumRelativeError = .10;
    public SharedRefinementReview(AdvancedSharedModalInput input, IReadOnlyList<AdvancedModalResult> baseline, SharedModalRefinement refinement) : this(new ModalRefinementInput(input), baseline, refinement) { }
    public SharedRefinementReview(ModalRefinementInput input, IReadOnlyList<AdvancedModalResult> baseline, SharedModalRefinement refinement)
    {
        AlgorithmId = input.IsSingleResponse ? "single-refinement-fixed-union-window-review-v1" : Algorithm;
        RequiredResponses = input.IsSingleResponse ? 1 : 2;
        OverallErrorLimit = input.IsSingleResponse ? .05 : MaximumRelativeError;
        NoiseProfiles = SharedCandidateReview.CreateNoiseProfiles(input);
        var frequencies = input.Channels[0].Samples.Select(s => s.FrequencyHz).ToArray();
        var spacing = frequencies.Zip(frequencies.Skip(1), (a,b) => b-a).Max();
        var rows = new List<RefinementPoleReview>();
        for(var j=0;j<refinement.Data.Poles.Count;j++)
        {
            var before = baseline[0].SelectedPoles[j]; var after = refinement.Data.Poles[j];
            double Width(double f,double z) => Math.Max(SharedCandidateReview.HalfWidthMultiplier*f*z, SharedCandidateReview.MinimumFrequencyRows*spacing/2);
            var low = Math.Min(before.FrequencyHz-Width(before.FrequencyHz,before.DampingRatio),after.FrequencyHz-Width(after.FrequencyHz,after.DampingRatio));
            var high = Math.Max(before.FrequencyHz+Width(before.FrequencyHz,before.DampingRatio),after.FrequencyHz+Width(after.FrequencyHz,after.DampingRatio));
            var indices = Enumerable.Range(0,frequencies.Length).Where(k=>frequencies[k]>=low && frequencies[k]<=high).ToArray();
            var covered = low>=frequencies[0] && high<=frequencies[^1];
            var beforeResolved = 2*before.FrequencyHz*before.DampingRatio>=SharedCandidateReview.MinimumBandwidthBins*spacing;
            var afterResolved = 2*after.FrequencyHz*after.DampingRatio>=SharedCandidateReview.MinimumBandwidthBins*spacing;
            var channels = baseline.Select((b,c)=>
            {
                var scale = b.Band.Max(s=>s.Magnitude);
                double Error(bool refined) => Math.Sqrt(indices.Sum(k=>Square((b.Band[k].Value-(refined ? refinement.Samples[c][k].Value : b.Samples[k].Value))/scale)) /
                    Math.Max(indices.Sum(k=>Square(b.Band[k].Value/scale)),1e-300));
                var oldError = Error(false); var newError = Error(true);
                var increased = newError>oldError*(1+1e-6)+1e-12;
                var profile = NoiseProfiles[c]; var unavailable = profile.Reason;
                double? oldResidual=null,newResidual=null,oldMode=null,newMode=null;
                if(unavailable.Length==0)
                {
                    if(indices.Length==0 || indices.Any(k=>profile.Values![k] is null)) unavailable="局部存在不可估计方差的频点";
                    else
                    {
                        double Rms(Func<int,Complex> value) => Math.Sqrt(indices.Average(k=>Square(value(k)/profile.Values![k]!.Value)));
                        Complex Mode(int k,bool refined)
                        {
                            var pole=refined ? after.Pole : before.Pole; var residue=refined ? refinement.Data.Channels[c].Residues[j] : b.Selected[j];
                            var r=new Complex(residue.Real,residue.Imaginary);var s=new Complex(0,2*Math.PI*frequencies[k]);
                            return r/(s-pole)+Complex.Conjugate(r)/(s-Complex.Conjugate(pole));
                        }
                        oldResidual=Rms(k=>b.ResidualSamples[k].Value);newResidual=Rms(k=>b.Band[k].Value-refinement.Samples[c][k].Value);
                        oldMode=Rms(k=>Mode(k,false));newMode=Rms(k=>Mode(k,true));
                        if(new[]{oldResidual,newResidual,oldMode,newMode}.Any(v=>!double.IsFinite(v!.Value)))
                        {oldResidual=newResidual=oldMode=newMode=null;unavailable="局部噪声比超出数值范围";}
                    }
                }
                var reasons=new List<string>();
                if(increased) reasons.Add("局部残差有所增加");
                if(refinement.RelativeErrors[c]>OverallErrorLimit) reasons.Add($"精修后整段误差超过 {100*OverallErrorLimit:G}%");
                if(unavailable.Length>0) reasons.Add(unavailable);
                else
                {
                    if(newResidual>SharedCandidateReview.MaximumResidualToNoise) reasons.Add("精修后局部残差仍高于噪声容限");
                    if(newMode<SharedCandidateReview.MinimumModalToNoise) reasons.Add("精修后模态分量相对噪声不足");
                }
                return new RefinementChannelReview(input.Channels[c].Id,input.Channels[c].Name,oldError,newError,
                    oldResidual,newResidual,oldMode,newMode,increased,unavailable,reasons.Count==0 ? "本响应局部未触发质量提示" : string.Join("；",reasons));
            }).ToArray();
            var issues=new List<string>();
            if(!covered) issues.Add("前后共振窗口的两侧覆盖不足");
            if(indices.Length<SharedCandidateReview.MinimumFrequencyRows || !beforeResolved || !afterResolved) issues.Add("局部频点或共振带宽分辨率不足");
            if(refinement.Data.SearchSettings is not null && refinement.Boundaries[j].TouchesBoundary) issues.Add(refinement.Boundaries[j].Summary);
            if(refinement.Data.Stop!=SharedRefinementStop.Converged) issues.Add("精修未满足正常收敛条件，请查看停止原因");
            if(channels.Any(c=>c.ResidualIncreased)) issues.Add("部分响应局部残差增加");
            if(refinement.RelativeErrors.Any(e=>e>OverallErrorLimit)) issues.Add($"部分响应精修后整段误差超过 {100*OverallErrorLimit:G}%");
            if(channels.Any(c=>c.AfterResidualToNoise>SharedCandidateReview.MaximumResidualToNoise)) issues.Add("部分响应局部残差仍高于噪声容限");
            if(channels.Count(c=>c.AfterModalToNoise>=SharedCandidateReview.MinimumModalToNoise)<RequiredResponses && channels.Count(c=>c.NoiseUnavailable.Length==0)>=RequiredResponses) issues.Add($"模态分量获得噪声支持的响应少于 {RequiredResponses}");
            var status=issues.Count>0 ? RefinementReviewStatus.NeedsReview : channels.Any(c=>c.NoiseUnavailable.Length>0) ? RefinementReviewStatus.NoiseUnavailable :
                !refinement.Data.AssumptionsConfirmed ? RefinementReviewStatus.AssumptionsUnconfirmed : RefinementReviewStatus.ConditionalFit;
            if(channels.Any(c=>c.NoiseUnavailable.Length>0)) issues.Add("噪声依据不完整，仅可比较原始残差");
            if(!refinement.Data.AssumptionsConfirmed) issues.Add("未确认噪声适用条件，噪声比仅供观察");
            if(issues.Count==0) issues.Add("同批数据的局部拟合符合当前条件化门槛");
            rows.Add(new(before.Key,before.FrequencyHz,after.FrequencyHz,before.DampingRatio,after.DampingRatio,
                indices.Length==0 ? before.FrequencyHz : frequencies[indices[0]],indices.Length==0 ? before.FrequencyHz : frequencies[indices[^1]],indices.Length,
                covered,beforeResolved,afterResolved,status,Array.AsReadOnly(channels),string.Join("；",issues)));
        }
        Poles=rows.AsReadOnly();
    }
    private static double Square(Complex v)=>v.Real*v.Real+v.Imaginary*v.Imaginary;
    public double OverallErrorLimit {get;}
    public string AlgorithmId {get;}
    public int RequiredResponses {get;}
    public IReadOnlyList<SharedCandidateNoiseProfile> NoiseProfiles {get;}
    public IReadOnlyList<RefinementPoleReview> Poles {get;}
}
