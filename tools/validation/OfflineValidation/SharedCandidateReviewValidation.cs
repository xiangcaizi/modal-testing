using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSharedCandidateReview()
    {
        var output=Path.GetFullPath("artifacts/validation/shared-candidate-review/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var cases=new List<object>();
        foreach(var noise in new[]{.001,.003,.01,.03})
        foreach(var seed in new[]{7,51,913}) Evaluate("four-modes",noise,seed,NoisySharedFixture.Create(noise,seed),true,false);
        foreach(var kind in new[]{"independent-noise","correlated-errors","unresolved-coherent-line","resolved-coherent-interference"})
        foreach(var seed in new[]{7,51,913}) Evaluate(kind,.003,seed,NoisySharedFixture.Create(.003,seed,onlyNoise:true,
            sharedNoise:kind=="correlated-errors",narrowInterference:kind=="resolved-coherent-interference" ? 1e-7 : kind.Contains("coherent") ? 1e-8 : 0,interferenceDamping:kind=="resolved-coherent-interference" ? .01 : .0001),false,kind=="resolved-coherent-interference");
        await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new
        {
            Algorithm=SharedCandidateReview.Algorithm,
            Method="One blind LSCF scan, identical saved per-order residues under legacy/strict/local-noise policies; SuggestShared selection frozen before truth matching. Reconstruct every suggested set.",
            Scope="Synthetic two-response H1 covariance fixtures, not hardware accuracy. Correlated error and reference-coherent interference fixtures deliberately challenge the assumptions. A resolved coherent resonance can be indistinguishable from a physical mode using FRF alone.",
            Matching="After selection: one-to-one within 1% frequency. Pure/interference fixtures contain zero structural modes; every recommendation counts as extra.",
            Criteria=new {SharedCandidateReview.MinimumModalToNoise,SharedCandidateReview.MaximumResidualToNoise,SharedCandidateReview.MinimumFrequencyRows,SharedCandidateReview.MinimumBandwidthBins,SharedCandidateReview.HalfWidthMultiplier},
            Cases=cases
        },new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("Candidate review blind validation passed: "+output);
        void Evaluate(string kind,double noise,int seed,Measurement[] items,bool hasModes,bool expectedLimitation)
        {
            var input=new AdvancedSharedModalInput(items,new(20,400,4,20),true);
            var legacy=AdvancedModalIdentifier.ScanShared(input,consistencyOptions:new());
            var policies=new List<object>();
            foreach(var policy in new[]{"legacy","strict","local-noise"})
            {
                var result=policy=="legacy" ? legacy : new AdvancedSharedModalResult(input,legacy.Channels,
                    new SharedModalConsistency(input,legacy.Scan,new(Review:new(NoiseAssumptionsConfirmed:policy=="local-noise")),legacy.Consistency!.Estimates));
                var keys=AdvancedModalIdentifier.SuggestShared(result); // No truth is consulted by selection.
                var selected=result.Scan.Poles.Where(p=>keys.Contains(p.Key)).OrderBy(p=>p.FrequencyHz).ToArray();
                var metrics=hasModes ? Metrics(selected.Select(p=>(p.FrequencyHz,p.DampingRatio)).ToArray()) : new BlindMetrics(0,selected.Length,null,null);
                double? reconstructionError=null;
                if(keys.Count>0) reconstructionError=AdvancedModalIdentifier.ReconstructShared(result,keys).EqualChannelError;
                if(kind=="four-modes" && noise<=.003 && policy=="strict") Require(metrics.Missed==0 && metrics.Extra==0,"Strict low-noise regression");
                if(kind=="four-modes" && noise==.01 && policy=="local-noise") Require(keys.Count>0 && metrics.Extra==0,"Moderate-noise review failed");
                if(!hasModes && !expectedLimitation && policy!="legacy") Require(keys.Count==0,"False recommendation on controlled noise/unresolved-line fixture");
                policies.Add(new {Policy=policy,SelectedKeys=keys,SelectedHz=selected.Select(p=>p.FrequencyHz),Metrics=metrics,ReconstructionError=reconstructionError,
                    Evidence=result.Consistency!.Review?.Evidence});
            }
            cases.Add(new {Kind=kind,NoiseCoefficient=noise,Seed=seed,StructuralModes=hasModes ? NoisySharedFixture.Frequencies : [],ExpectedAssumptionLimitation=expectedLimitation,Policies=policies});
        }
    }
}
