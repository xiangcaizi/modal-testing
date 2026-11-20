using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSingleRefinement()
    {
        var output=Path.GetFullPath("artifacts/validation/single-refinement/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var cases=new List<object>();
        foreach(var seed in new[]{7,51,913})
        {
            foreach(var noise in new[]{.001,.003,.01,.03})
            {
                var train=new IndependentTimeTransferFixture(noise,seed);var test=new IndependentTimeTransferFixture(noise,seed+1000000);
                var analyzer=new SignalTransferAnalyzer();
                await Evaluate("periodic-four-modes",seed,noise,(await analyzer.AnalyzeAsync(train,train.Options,[1]))[0],(await analyzer.AnalyzeAsync(test,test.Options,[1]))[0],true);
            }
            foreach(var coherent in new[]{false,true})
            {
                var train=new IndependentTimeTransferFixture(.003,seed,onlyNoise:true,coherentInterference:coherent);
                var test=new IndependentTimeTransferFixture(.003,seed+1000000,onlyNoise:true,coherentInterference:coherent);var analyzer=new SignalTransferAnalyzer();
                await Evaluate(coherent?"coherent-interference":"pure-noise",seed,.003,(await analyzer.AnalyzeAsync(train,train.Options,[1]))[0],(await analyzer.AnalyzeAsync(test,test.Options,[1]))[0],false);
            }
            async Task<SignalTransferSpectrum> Impacts(int s)
            {
                var reader=new FiniteModalImpactFixture(s);var analyzer=new SignalImpactAnalyzer();
                var detected=await analyzer.DetectAsync(reader,reader.Options,[1],new(10,128));
                Require(detected.Candidates.Count==8 && detected.Candidates.All(c=>c.CanAccept),"Finite impulse detection: "+string.Join(";",detected.Candidates.Select(c=>c.Quality)));
                var review=new SignalImpactReview(detected.Settings,detected.Responses,detected.Candidates.Select(c=>c with {Decision=ModalTesting.Core.Acquisition.ImpactDecision.Accepted}).ToArray());
                var spectrum=(await analyzer.AnalyzeAsync(reader,reader.Options,review))[0];Require(spectrum.Source.AverageCount==8,"Impact ensemble count differs");return spectrum;
            }
            await Evaluate("finite-eight-impacts",seed,.00001,await Impacts(seed),await Impacts(seed+1000000),true);
        }
        await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new
        {Method="Single response only; public continuous/impact H1 → frozen blind Suggest selection → local refinement → evaluate on separate record. No truth selection or validation refit.",
            Scope="Periodic random blocks and finite separated inverse-DFT analytical impulses. Controlled offline fixtures, not arbitrary transient/leakage or hardware accuracy validation.",Cases=cases},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("Single refinement validation: "+output);
        Task Evaluate(string kind,int seed,double noise,SignalTransferSpectrum train,SignalTransferSpectrum test,bool hasModes)
        {
            Require(train.Source.SampleFingerprint!=test.Source.SampleFingerprint,"Records must be independent");
            var input=new SignalTransferInput(train,20,400);var validation=new SignalTransferInput(test,20,400);
            var scan=AdvancedModalIdentifier.Scan(input.Response,new(20,400,4,20));var keys=AdvancedModalIdentifier.Suggest(scan);
            var selected=scan.Poles.Where(p=>keys.Contains(p.Key)).OrderBy(p=>p.FrequencyHz).ToArray();
            var metrics=hasModes?Metrics(selected.Select(p=>(p.FrequencyHz,p.DampingRatio)).ToArray()):new BlindMetrics(0,keys.Count,null,null);
            object? refinement=null;string? unavailable=keys.Count==0?"No selected candidates":keys.Count>8?"Selection exceeds refinement limit":null;
            if(unavailable is null)
                try
                {
                    var baseline=AdvancedModalIdentifier.Reconstruct(scan,keys);var result=SharedModalRefiner.RefineSingle(baseline,input,SharedRefinementWeighting.H1OutputNoise,true);var r=result.Refinement!;
                    var band=validation.Response.Samples;var scale=band.Max(s=>s.Magnitude);var energy=band.Sum(s=>Math.Pow(s.Magnitude/scale,2));
                    double Error(Func<double,System.Numerics.Complex> model)=>Math.Sqrt(band.Sum(s=>Math.Pow((s.Value-model(s.FrequencyHz)).Magnitude/scale,2))/energy);
                    var before=Error(baseline.ResponseAt);var after=Error(f=>r.ResponseAt(0,f));
                    Require(r.Data.Algorithm==SharedModalRefinement.SingleAlgorithm && r.Review.RequiredResponses==1,"SISO scope mismatch");
                    Require(r.AfterWeightedError<=r.BeforeWeightedError*(1+1e-8)+1e-12,"Refinement increased objective");
                    refinement=new {r.BeforeWeightedError,r.AfterWeightedError,r.Data.Stop,IndependentBefore=before,IndependentAfter=after,IndependentImproved=after<before,Review=r.Review.Poles,
                        Metrics=hasModes?Metrics(r.Data.Poles.Select(p=>(p.FrequencyHz,p.DampingRatio)).ToArray()):new BlindMetrics(0,keys.Count,null,null)};
                }
                catch(ArgumentException e){unavailable=e.Message;}
            cases.Add(new{Kind=kind,Seed=seed,NoiseCoefficient=noise,SelectedKeys=keys,Selection=metrics,TrainingFingerprint=train.Source.SampleFingerprint,ValidationFingerprint=test.Source.SampleFingerprint,Refinement=refinement,Unavailable=unavailable});
            Console.WriteLine($"Completed {kind}, seed {seed}, noise {noise}, selected {keys.Count}, missed {metrics.Missed}, extra {metrics.Extra}, {unavailable}");return Task.CompletedTask;
        }
    }
}
