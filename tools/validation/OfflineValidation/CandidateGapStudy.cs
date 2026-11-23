using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private sealed record GapFit(RepeatEstimate[] Selected, RepeatabilityScore Score, ModalResidue[] Residues,
        double? UpperResidual, double? LowerResidual, double? TrainingError, double? IndependentError, string[] Failures);
    private sealed record GapComparison(string Policy, GapFit Before, GapFit After, GapSelection? Decision, string[] Failures);
    private sealed record GapMethod(string Method, ModalOrderResult[] Orders, GapComparison[] Selections, string[] Failures);
    private sealed record GapRecord(string Cohort, string? PriorCohort, int? PriorRecord, string Name, string Domain, int Seed, int IndependentSeed,
        double Noise, EvaluationPole[] Truth, int[] Weak, string? TrainingHash, string? IndependentHash,
        VfComplex[] TrainingBand, VfComplex[] IndependentBand, GapMethod[] Methods, string[] Failures);

    private static async Task ValidateCandidateGapStudy(string priorPath)
    {
        static string Git(params string[] args)
        {
            var start=new ProcessStartInfo("git"){RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,CreateNoWindow=true};
            foreach(var a in args)start.ArgumentList.Add(a);using var p=Process.Start(start)!;var value=p.StandardOutput.ReadToEnd();var error=p.StandardError.ReadToEnd();p.WaitForExit();
            if(p.ExitCode!=0)throw new InvalidOperationException(error);return value.Trim();
        }
        Require(Git("status","--porcelain").Length==0,"Commit gap protocol and implementation before batch execution.");
        var commit=Git("rev-parse","HEAD");var json=new JsonSerializerOptions{WriteIndented=true};json.Converters.Add(new JsonStringEnumConverter());
        var paths=Git("ls-files","src","tests/Shared","tests/ModalTesting.Numerics.Tests","Directory.Build.props","Directory.Build.targets",
            "tools/validation/OfflineValidation","tools/validation/summarize_candidate_gap.py","tools/validation/summarize_vector_fit.py","tools/validation/summarize_repeatability.py",
            "docs/algorithms/candidate-gap-study-protocol.md").Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(p=>p.Trim()).ToArray();
        var hashes=paths.ToDictionary(p=>p,p=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
        string priorHash;using(var stream=File.OpenRead(priorPath))priorHash=Convert.ToHexString(SHA256.HashData(stream));
        Require(priorHash=="CCD8D68C373D5D0DF65CC684741A67EBC9BFD737EE30838A3BD8A5E53AE70723","Unexpected VF report.");
        using var priorStream=File.OpenRead(priorPath);using var prior=await JsonDocument.ParseAsync(priorStream);
        foreach(var p in prior.RootElement.GetProperty("SourceHashes").EnumerateObject().Where(p=>p.Name.StartsWith("src/")||p.Name.StartsWith("tests/Shared/")))
            Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p.Name)))==p.Value.GetString(),"Existing production/research source changed: "+p.Name);
        var output=Path.GetFullPath("artifacts/validation/candidate-gap-study/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(Path.Combine(output,"records"));
        var records=new List<GapRecord>();var unique=new HashSet<string>();var timer=Stopwatch.StartNew();
        async Task Save(GapRecord record)
        {
            foreach(var h in new[]{record.TrainingHash,record.IndependentHash}.OfType<string>())Require(unique.Add(h),"Duplicate numerical input.");
            records.Add(record);await File.WriteAllTextAsync(Path.Combine(output,"records",$"{records.Count:D3}.json"),JsonSerializer.Serialize(record,json));
            await File.WriteAllTextAsync(Path.Combine(output,"progress.json"),JsonSerializer.Serialize(new{Completed=records.Count,Expected=435,ElapsedSeconds=timer.Elapsed.TotalSeconds},json));
            Console.WriteLine($"{records.Count}/435 {record.Cohort} {record.Name} {record.Domain} {record.Seed} removed "+record.Methods.Sum(m=>m.Selections.Sum(s=>s.Before.Selected.Length-s.After.Selected.Length)));
        }
        FrequencyResponse Response(VfComplex[] samples)=>new(samples.Select(s=>new FrfSample(s.Hz,new Complex(s.Real,s.Imaginary))),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"frozen gap replay");
        var priorIndex=0;
        foreach(var c in prior.RootElement.GetProperty("Cases").EnumerateArray())
        {
            priorIndex++;var band=c.GetProperty("TrainingBand").Deserialize<VfComplex[]>(json)!;var independent=c.GetProperty("IndependentBand").Deserialize<VfComplex[]>(json)!;
            var input=Response(band);var independentSamples=Response(independent).Samples;var truth=c.GetProperty("Truth").Deserialize<EvaluationPole[]>(json)!;var methods=new List<GapMethod>();
            foreach(var m in c.GetProperty("Methods").EnumerateArray())
            {
                var orders=m.GetProperty("Orders").Deserialize<ModalOrderResult[]>(json)!;var scan=new AdvancedModalResult(input,new(20,400),orders);var selections=new List<GapComparison>();
                foreach(var p in m.GetProperty("Selections").EnumerateArray())
                {
                    var expected=p.GetProperty("Selected").Deserialize<RepeatEstimate[]>(json)!;
                    var comparison=CompareGap(scan,independentSamples,truth,p.GetProperty("Policy").GetString()!,expected.Select(p=>p.Key).ToArray());
                    Require(comparison.Before.Selected.SequenceEqual(expected),"Prior selection replay changed.");
                    Require(JsonSerializer.Serialize(comparison.Before.Score,json)==JsonSerializer.Serialize(p.GetProperty("Score").Deserialize<RepeatabilityScore>(json),json),"Prior scoring changed.");
                    foreach(var (name,actual) in new[]{("TrainingError",comparison.Before.TrainingError),("IndependentError",comparison.Before.IndependentError)})
                    {
                        var old=p.GetProperty(name);Require(old.ValueKind==JsonValueKind.Null?actual is null:actual is {} a&&Math.Abs(a-old.GetDouble())<=1e-12*Math.Max(1,Math.Abs(old.GetDouble())),"Prior error replay changed.");
                    }
                    Require(comparison.Before.Failures.Length==0,"Prior reconstruction failed.");selections.Add(comparison);
                }
                methods.Add(new(m.GetProperty("Method").GetString()!,orders,selections.ToArray(),[]));
            }
            await Save(new("known-replay",c.GetProperty("Cohort").GetString(),priorIndex,c.GetProperty("Name").GetString()!,c.GetProperty("Domain").GetString()!,
                c.GetProperty("Seed").GetInt32(),c.GetProperty("IndependentSeed").GetInt32(),c.GetProperty("Noise").GetDouble(),truth,c.GetProperty("Weak").Deserialize<int[]>(json)!,
                c.GetProperty("TrainingHash").GetString(),c.GetProperty("IndependentHash").GetString(),band,independent,methods.ToArray(),[]));
        }
        Require(priorIndex==371,"Known cohort incomplete.");
        foreach(var (c,ci) in GapStudyCase.Validation.Select((c,i)=>(c,i)))foreach(var (noise,ni) in new[]{.0005,.003}.Select((n,i)=>(n,i)))
            foreach(var baseSeed in GapStudyCase.Seeds)foreach(var (domain,di) in new[]{"covariance","time-h1"}.Select((d,i)=>(d,i)))
        {
            var seed=baseSeed+10000*ci+1000*ni+500*di;var failures=new List<string>();SignalTransferInput? train=null,independent=null;
            try{train=await c.Input.CreateAsync(domain,noise,seed);}catch(Exception e)when(StudyFailure(e)){failures.Add("training: "+e.Message);}
            try{independent=await c.Input.CreateAsync(domain,noise,seed+1000000);}catch(Exception e)when(StudyFailure(e)){failures.Add("independent: "+e.Message);}
            var methods=new List<GapMethod>();ScanWeightEvidence? weight=null;
            foreach(var method in new[]{"production","iterated-sk","vector-fit"})
            {
                AdvancedModalResult? scan=null;var errors=new List<string>();
                try
                {
                    if(train is null)throw new ArgumentException("Missing input.");
                    if(method=="production"){scan=AdvancedModalIdentifier.Scan(train.Response,new(20,400));weight=WeightedLscfExperiment.Weights(scan,train);}
                    else if(method=="vector-fit")scan=VectorFitExperiment.Scan(train.Response,new(20,400),weight?.RowWeights??throw new ArgumentException("Missing weights.")).Result;
                    else
                    {
                        var r=IteratedLscfExperiment.Scan(train.Response,new(20,400),weight?.RowWeights??throw new ArgumentException("Missing weights."));scan=r.Result;
                        if(r.Failure is not null)errors.Add(r.Failure);
                        foreach(var o in r.Trace)foreach(var s in o.Steps)if(s.Failure is not null)errors.Add($"order {o.Order} iteration: {s.Failure}");
                    }
                    if(scan is null)throw new ArgumentException("Scan unavailable.");
                    foreach(var o in scan.Orders)if(o.Failure is not null)errors.Add($"order {o.Order}: {o.Failure}");
                }
                catch(Exception e)when(StudyFailure(e)){errors.Add("scan: "+e.Message);}
                var selections=new List<GapComparison>();
                foreach(var useNoise in new[]{false,true})
                {
                    var policy=useNoise?"h1-noise":"whole-error";
                    try
                    {
                        if(scan is null||train is null)throw new ArgumentException("Scan unavailable.");
                        var assessed=AdvancedModalIdentifier.AssessSingleCandidates(scan,train,new(NoiseAssumptionsConfirmed:useNoise));
                        selections.Add(CompareGap(assessed,independent?.Response.Samples,c.Input.Structure.TruthModes,policy,AdvancedModalIdentifier.Suggest(assessed)));
                    }
                    catch(Exception e)when(StudyFailure(e)){var empty=new GapFit([],RepeatabilityScoring.Evaluate(c.Input.Structure.TruthModes,[]),[],null,null,null,null,[]);selections.Add(new(policy,empty,empty,null,[e.Message]));}
                }
                methods.Add(new(method,scan?.Orders.ToArray()??[],selections.ToArray(),errors.ToArray()));
            }
            VfComplex[] Band(SignalTransferInput? input)=>input?.Response.Samples.Select(s=>new VfComplex(s.FrequencyHz,s.Value.Real,s.Value.Imaginary)).ToArray()??[];
            await Save(new("new-validation",null,null,c.Name,domain,seed,seed+1000000,noise,c.Input.Structure.TruthModes,c.Input.WeakIndices,
                train is null?null:NumericalHash(train),independent is null?null:NumericalHash(independent),Band(train),Band(independent),methods.ToArray(),failures.ToArray()));
        }
        foreach(var (p,h) in hashes)Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))==h,"Frozen source changed: "+p);
        Require(Git("status","--porcelain").Length==0&&Git("rev-parse","HEAD")==commit,"Repository changed during run.");
        Require(records.Count==435,"Gap cohort changed.");
        await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{Algorithm=GapCandidateExperiment.Algorithm,Commit=commit,SourceHashes=hashes,
            PriorReportSha256=priorHash,ExpectedCases=435,UniqueNumericalInputs=unique.Count,PriorCasesReproduced=priorIndex,ElapsedSeconds=timer.Elapsed.TotalSeconds,Cases=records},json));
        Console.WriteLine("Candidate gap study: "+output);
    }

    private static GapComparison CompareGap(AdvancedModalResult scan,IReadOnlyList<FrfSample>? independent,EvaluationPole[] truth,string policy,IReadOnlyList<string> keys)
    {
        GapFit Fit(IReadOnlyList<string> selectedKeys)
        {
            var selected=selectedKeys.Select(k=>scan.Poles.Single(p=>p.Key==k)).OrderBy(p=>p.FrequencyHz).Select(p=>new RepeatEstimate(p.Key,p.FrequencyHz,p.DampingRatio)).ToArray();
            var failures=new List<string>();AdvancedModalResult? result=null;double? error=null;
            if(selected.Length>0)
            {
                try{result=AdvancedModalIdentifier.Reconstruct(scan,selectedKeys);}catch(Exception e)when(StudyFailure(e)){failures.Add("reconstruction: "+e.Message);}
                if(result is not null)try{error=GapCandidateExperiment.Error(independent??throw new ArgumentException("Independent input unavailable."),result);}catch(Exception e)when(StudyFailure(e)){failures.Add("independent: "+e.Message);}
            }
            return new(selected,RepeatabilityScoring.Evaluate(truth,selected.Select(s=>new EvaluationPole(s.FrequencyHz,s.DampingRatio)).ToArray()),result?.Selected.ToArray()??[],result?.UpperResidual,result?.LowerResidual,result?.RelativeError,error,failures.ToArray());
        }
        var before=Fit(keys);GapSelection? decision=null;var failures=new List<string>();
        try{decision=GapCandidateExperiment.Evaluate(scan,keys);}catch(Exception e)when(StudyFailure(e)){failures.Add("gap: "+e.Message);}
        if(decision is not null)foreach(var d in decision.Decisions)if(d.Failure is not null)failures.Add("gap pair: "+d.Failure);
        var after=decision is null||decision.After.SequenceEqual(keys)?before:Fit(decision.After);
        return new(policy,before,after,decision,failures.ToArray());
    }
}
