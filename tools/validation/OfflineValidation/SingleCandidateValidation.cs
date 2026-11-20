using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSingleCandidates(bool holdout = false)
    {
        var output=Path.GetFullPath("artifacts/validation/single-candidates/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+(holdout?"-holdout":""));Directory.CreateDirectory(output);
        var cases=new List<object>();
        foreach(var seed in holdout ? new[]{101,2027,4099} : new[]{7,51,913})
        {
            foreach(var noise in holdout ? new[]{.002,.006,.02,.05} : new[]{.001,.003,.01,.03})
            {
                var cov=NoisySharedFixture.Create(noise,seed)[1];var separate=NoisySharedFixture.Create(noise,seed+1000000)[1];
                Evaluate("covariance-four-modes",seed,noise,cov.Data.SignalTransfer!,separate.Data.SignalTransfer!,true);
                var analyzer=new SignalTransferAnalyzer();var train=new IndependentTimeTransferFixture(noise,seed);var test=new IndependentTimeTransferFixture(noise,seed+1000000);
                Evaluate("periodic-four-modes",seed,noise,new((await analyzer.AnalyzeAsync(train,train.Options,[1]))[0],20,400),new((await analyzer.AnalyzeAsync(test,test.Options,[1]))[0],20,400),true);
            }
            foreach(var kind in new[]{"independent-noise","correlated-errors","unresolved-coherent-line","resolved-coherent-interference"})
            {
                Measurement M(int s)=>NoisySharedFixture.Create(.003,s,onlyNoise:true,sharedNoise:kind=="correlated-errors",
                    narrowInterference:kind=="resolved-coherent-interference"?1e-7:kind.Contains("coherent")?1e-8:0,interferenceDamping:kind=="resolved-coherent-interference"?.01:.0001)[1];
                Evaluate("covariance-"+kind,seed,.003,M(seed).Data.SignalTransfer!,M(seed+1000000).Data.SignalTransfer!,false);
            }
            foreach(var coherent in new[]{false,true})
            {
                var train=new IndependentTimeTransferFixture(.003,seed,onlyNoise:true,coherentInterference:coherent);var test=new IndependentTimeTransferFixture(.003,seed+1000000,onlyNoise:true,coherentInterference:coherent);
                var analyzer=new SignalTransferAnalyzer();Evaluate(coherent?"periodic-coherent-interference":"periodic-pure-noise",seed,.003,
                    new((await analyzer.AnalyzeAsync(train,train.Options,[1]))[0],20,400),new((await analyzer.AnalyzeAsync(test,test.Options,[1]))[0],20,400),false);
            }
            async Task<SignalTransferInput> Impacts(int s)
            {
                var reader=new FiniteModalImpactFixture(s);var analyzer=new SignalImpactAnalyzer();var detected=await analyzer.DetectAsync(reader,reader.Options,[1],new(10,128));
                Require(detected.Candidates.Count==8 && detected.Candidates.All(c=>c.CanAccept),"Finite impulses not accepted");
                var review=new SignalImpactReview(detected.Settings,detected.Responses,detected.Candidates.Select(c=>c with {Decision=ModalTesting.Core.Acquisition.ImpactDecision.Accepted}).ToArray());
                return new((await analyzer.AnalyzeAsync(reader,reader.Options,review))[0],20,400);
            }
            Evaluate("finite-eight-impacts",seed,.00001,await Impacts(seed),await Impacts(seed+1000000),true);
        }
        await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new {
            Algorithm=SingleCandidateReview.Algorithm,Method="Single response; frozen order-20 LSCF scan and per-order LSFD estimates for legacy/strict/conditional-noise recommendation; fourth policy conditionally appends order 22 through the production continuation API, preserves the prefix, then applies Suggest and reconstructs. Truth used only after selection. Independent record never refits model.",
            Scope="45 controlled covariance and public continuous/impact H1 cases; no hardware or general interference rejection claim. Strict threshold .05; local thresholds unchanged from shared review.",Holdout=holdout,Cases=cases},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("Single candidate validation: "+output);
        void Evaluate(string kind,int seed,double noise,SignalTransferInput input,SignalTransferInput validation,bool hasModes)
        {
            Require(input.Spectrum.Fingerprint!=validation.Spectrum.Fingerprint,"Validation must use separate data");
            var legacy=AdvancedModalIdentifier.Scan(input.Response,new(20,400,4,20));
            var strict=AdvancedModalIdentifier.AssessSingleCandidates(legacy,input,new());
            var conditional=AdvancedModalIdentifier.AssessSingleCandidates(strict,input,new(NoiseAssumptionsConfirmed:true));
            var continued=new SingleScanDiagnostics(conditional).CanContinue ? AdvancedModalIdentifier.ContinueSingleScan(conditional,input) : conditional;
            var policies=new List<object>();
            SelectionEvaluation? conditionalEvaluation=null;
            foreach(var (name,scan) in new[]{("legacy",legacy),("strict",strict),("conditional-noise",conditional),("conditional-noise-continue",continued)})
            {
                Require(scan.Poles.Take(legacy.Poles.Count).SequenceEqual(legacy.Poles),"Policy changed existing poles");var keys=AdvancedModalIdentifier.Suggest(scan);
                var selected=scan.Poles.Where(p=>keys.Contains(p.Key)).ToArray();var metrics=hasModes?Metrics(selected.Select(p=>(p.FrequencyHz,p.DampingRatio)).ToArray()):new BlindMetrics(0,keys.Count,null,null);
                var evaluation=ModalSelectionEvaluation.Evaluate(hasModes ? NoisySharedFixture.Frequencies.Select((f,i)=>new EvaluationPole(f,NoisySharedFixture.Damping[i])).ToArray() : [], selected.Select(p=>new EvaluationPole(p.FrequencyHz,p.DampingRatio)).ToArray());
                if(name=="conditional-noise")conditionalEvaluation=evaluation;
                var change=name=="conditional-noise-continue" ? ModalSelectionEvaluation.Compare(conditionalEvaluation!,evaluation) : null;
                double? trainError=null,testError=null;string? failure=null;
                if(keys.Count>0)try
                {
                    var fit=AdvancedModalIdentifier.Reconstruct(scan,keys);trainError=fit.RelativeError;
                    var scale=validation.Response.Samples.Max(s=>s.Magnitude);var energy=validation.Response.Samples.Sum(s=>Math.Pow(s.Magnitude/scale,2));
                    testError=Math.Sqrt(validation.Response.Samples.Sum(s=>Math.Pow((s.Value-fit.ResponseAt(s.FrequencyHz)).Magnitude/scale,2))/energy);
                }
                catch(ArgumentException e){failure=e.Message;}
                policies.Add(new {Policy=name,MaximumOrder=scan.Options.MaximumOrder,SelectedKeys=keys,SelectedHz=selected.Select(p=>p.FrequencyHz),Metrics=metrics,Evaluation=evaluation,ChangeFromConditional=change,TrainingError=trainError,IndependentError=testError,Failure=failure,
                    Evidence=scan.CandidateReview?.Evidence.Where(e=>keys.Contains(e.PoleKey)),
                    Stages=DiagnoseSingleSelection(scan,keys,hasModes)});
                Console.WriteLine($"{kind} {seed} {noise} {name}: {keys.Count} selected, {metrics.Missed} missed, {metrics.Extra} extra");
            }
            cases.Add(new {Kind=kind,Seed=seed,NoiseCoefficient=noise,TrainingFingerprint=input.Spectrum.Fingerprint,ValidationFingerprint=validation.Spectrum.Fingerprint,Policies=policies});
        }
    }
    // Truth is used only in this offline report after the production scan and recommendation.
    private static object[] DiagnoseSingleSelection(AdvancedModalResult scan,IReadOnlyList<string> selected,bool hasModes)
    {
        if(!hasModes)return [];
        return NoisySharedFixture.Frequencies.Select(hz=>
        {
                var near=scan.Poles.Where(p=>Math.Abs(p.FrequencyHz/hz-1)<=.01).ToArray();
            var stable=near.Where(p=>p.Consecutive>=scan.Options.StableTransitions).ToArray();
            var recommended=near.Where(p=>scan.CandidateReview?.Evidence.Any(e=>e.PoleKey==p.Key && e.Status==SharedCandidateStatus.Recommended) ?? p.Consecutive>=scan.Options.StableTransitions).ToArray();
            var chosen=near.Where(p=>selected.Contains(p.Key)).ToArray();
            return (object)new {TruthHz=hz,Generated=near.Length,Stable=stable.Length,Recommended=recommended.Length,Selected=chosen.Length,
                Stage=chosen.Length>0?"selected":near.Length==0?"generation":stable.Length==0?"stability":recommended.Length==0?"quality":"representative-selection",
                Candidates=near.Select(p=>new {p.Key,p.FrequencyHz,p.DampingRatio,p.Consecutive,Review=scan.CandidateReview?.Evidence.Single(e=>e.PoleKey==p.Key)})};
        }).ToArray();
    }
}
