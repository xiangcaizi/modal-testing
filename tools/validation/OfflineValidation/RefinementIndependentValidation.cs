using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateRefinementIndependent()
    {
        var output=Path.GetFullPath("artifacts/validation/refinement-independent/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        var cases=new List<object>();
        var zero=new IndependentTimeTransferFixture(0,7,averages:2);
        var zeroSpectra=await new SignalTransferAnalyzer().AnalyzeAsync(zero,zero.Options,[0,1]);
        var zeroNoiseMaximumRelativeError=zeroSpectra.Select((s,c)=>new ModalTesting.Core.Signals.SignalTransferInput(s,20,400).Response.Samples
            .Max(p=>(p.Value-NoisySharedFixture.Truth(c,p.FrequencyHz)).Magnitude/NoisySharedFixture.Truth(c,p.FrequencyHz).Magnitude)).Max();
        Require(zeroNoiseMaximumRelativeError<1e-10,"Time waveform, calibration or H1 convention mismatch");
        foreach(var kind in new[]{"four-modes-low","four-modes-medium","four-modes-high","pure-noise","correlated-output-noise","coherent-interference"})
        foreach(var seed in new[]{7,51,913})
        {
            var noise=kind=="four-modes-high" ? .03 : kind=="four-modes-medium" ? .01 : .003;
            IndependentTimeTransferFixture Reader(int s)=>new(noise,s,onlyNoise:!kind.StartsWith("four-modes"),coherentInterference:kind=="coherent-interference",sharedNoise:kind=="correlated-output-noise");
            var train=Reader(seed);var validation=Reader(seed+1000000);var analyzer=new SignalTransferAnalyzer();
            var trainSpectra=await analyzer.AnalyzeAsync(train,train.Options,[0,1]);
            var testSpectra=await analyzer.AnalyzeAsync(validation,validation.Options,[0,1]);
            var inputs=trainSpectra.Select((s,c)=>
            {var transfer=new ModalTesting.Core.Signals.SignalTransferInput(s,20,400);return new Measurement(new(Guid.Parse($"30000000-0000-0000-0000-{c+1:D12}"),$"P{c+1}",new($"P{c+1}",MeasurementDirection.PositiveZ),new("F1",MeasurementDirection.PositiveZ)),new(transfer.Response,view:new(20,400,CurveKind.Magnitude),signalTransfer:transfer));}).ToArray();
            var input=new AdvancedSharedModalInput(inputs,new(20,400,4,20),true);
            var scan=AdvancedModalIdentifier.ScanShared(input);
            var validationInput=testSpectra.Select(s=>new ModalTesting.Core.Signals.SignalTransferInput(s,20,400)).ToArray();
            Require(!trainSpectra[0].Source.SampleFingerprint.Equals(testSpectra[0].Source.SampleFingerprint),"Independent data fingerprints must differ");
            var policies=new List<object>();
            foreach(var policy in new[]{"strict","local-noise"})
            {
                var evaluated=policy=="strict" ? scan : new AdvancedSharedModalResult(input,scan.Channels,new SharedModalConsistency(input,scan.Scan,new(Review:new(NoiseAssumptionsConfirmed:true)),scan.Consistency!.Estimates));
                var keys=AdvancedModalIdentifier.SuggestShared(evaluated); // Freeze selection before any truth or validation feedback.
                var chosen=scan.Scan.Poles.Where(p=>keys.Contains(p.Key)).OrderBy(p=>p.FrequencyHz).ToArray();
                var metrics=kind.StartsWith("four-modes") ? Metrics(chosen.Select(p=>(p.FrequencyHz,p.DampingRatio)).ToArray()) : new BlindMetrics(0,keys.Count,null,null);
                object? refinedReport=null;string? failure=null;
                if(keys.Count>0)
                {
                    try
                    {
                        var baseline=AdvancedModalIdentifier.ReconstructShared(evaluated,keys);
                        var result=SharedModalRefiner.Refine(baseline,SharedRefinementWeighting.H1OutputNoise,true);
                        var refined=result.Refinement!;
                        var checks=validationInput.Select((v,c)=>
                        {
                            var band=v.Response.Samples.Where(s=>s.FrequencyHz>=20 && s.FrequencyHz<=400).ToArray();
                            Require(band.Select(s=>s.FrequencyHz).SequenceEqual(baseline.Channels[c].Band.Select(s=>s.FrequencyHz)),"Validation grid differs");
                            var scale=band.Max(s=>s.Magnitude);var denominator=band.Sum(s=>Math.Pow(s.Magnitude/scale,2));
                            var before=Math.Sqrt(band.Select((s,k)=>Math.Pow((s.Value-baseline.Channels[c].Samples[k].Value).Magnitude/scale,2)).Sum()/denominator);
                            var after=Math.Sqrt(band.Select(s=>Math.Pow((s.Value-refined.ResponseAt(c,s.FrequencyHz)).Magnitude/scale,2)).Sum()/denominator);
                            return new {Channel=c,BeforeRelativeError=before,AfterRelativeError=after,Improved=after<before};
                        }).ToArray();
                        if(kind=="four-modes-low" && policy=="strict")Require(checks.All(c=>c.Improved),"Low-noise refinement did not improve the independent records");
                        refinedReport=new {refined.BeforeWeightedError,refined.AfterWeightedError,refined.Data.Stop,IndependentChecks=checks,
                            RefinedMetrics=kind.StartsWith("four-modes") ? Metrics(refined.Data.Poles.Select(p=>(p.FrequencyHz,p.DampingRatio)).ToArray()) : new BlindMetrics(0,keys.Count,null,null),SameDataReview=refined.Review.Poles};
                    }
                    catch(ArgumentException e){failure=e.Message;}
                }
                if(kind is "pure-noise" or "correlated-output-noise")Require(keys.Count==0,"Noise-only false recommendation");
                if(kind=="four-modes-low" && policy=="strict")Require(metrics.Missed==0 && metrics.Extra==0 && failure is null,"Low-noise end-to-end selection/refinement regressed");
                policies.Add(new {Policy=policy,SelectedKeys=keys,Selection=metrics,Refinement=refinedReport,Failure=failure});
            }
            cases.Add(new {Kind=kind,NoiseCoefficient=noise,TrainingSeed=seed,ValidationSeed=seed+1000000,TrainRecord=train.Header.Id,ValidationRecord=validation.Header.Id,
                TrainingFingerprint=trainSpectra[0].Source.SampleFingerprint,ValidationFingerprint=testSpectra[0].Source.SampleFingerprint,Policies=policies});
            Console.WriteLine($"Completed {kind}, seed {seed}");
        }
        await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new
        {ZeroNoiseMaximumRelativeError=zeroNoiseMaximumRelativeError,Method="Independent periodic random time blocks → public SignalTransferAnalyzer → blind scan/selection → refinement. Validation FRF evaluates frozen training models; no refit/reselection using validation or truth.",
            Scope="Two responses, 64 rectangular non-overlapping blocks per independent record, 1024 Hz sampling, 2048-point FFT. Controlled periodic-block fixture, not arbitrary transients/hardware or proof against persistent coherent interference.",Cases=cases},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("Independent time-to-H1 refinement validation: "+output);
    }
}
