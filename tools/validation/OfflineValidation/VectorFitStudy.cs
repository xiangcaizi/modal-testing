using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private sealed record VfDefinition(string Cohort,string Name,string Domain,int Seed,double Noise,EvaluationPole[] Truth,int[] Weak,
        Func<int,Task<SignalTransferInput>> Create,int? PriorGroup=null,int? PriorRepeat=null);
    private sealed record VfStage(int TruthIndex,bool Generated,bool Stable,bool Recommended,bool Selected);
    private sealed record VfEvidence(string Key,SharedCandidateStatus Status,string Reason);
    private sealed record VfComplex(double Hz,double Real,double Imaginary);
    private sealed record VfSelection(string Policy,RepeatEstimate[] Selected,RepeatabilityScore Score,VfStage[] Stages,
        VfEvidence[] Evidence,ModalResidue[] Residues,double? UpperResidual,double? LowerResidual,double? TrainingError,double? IndependentError,string[] Failures);
    private sealed record VfMethod(string Method,double ScanMilliseconds,ModalOrderResult[] Orders,VectorFitOrder[]? VectorTrace,
        IReadOnlyList<IteratedOrderTrace>? IteratedTrace,VfSelection[] Selections,string[] Failures);
    private sealed record VfRecord(string Cohort,string Name,string Domain,int Seed,int IndependentSeed,double Noise,EvaluationPole[] Truth,int[] Weak,
        string? TrainingHash,string? IndependentHash,VfComplex[] TrainingBand,VfComplex[] IndependentBand,bool? PriorBaselineVerified,ScanWeightEvidence? Weights,VfMethod[] Methods,string[] Failures);

    private static async Task ValidateVectorFitStudy(string priorPath)
    {
        static string Git(params string[] args)
        {
            var start=new ProcessStartInfo("git"){RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,CreateNoWindow=true};
            foreach(var arg in args)start.ArgumentList.Add(arg);using var p=Process.Start(start)!;var s=p.StandardOutput.ReadToEnd();var e=p.StandardError.ReadToEnd();p.WaitForExit();
            if(p.ExitCode!=0)throw new InvalidOperationException(e);return s.Trim();
        }
        Require(Git("status","--porcelain").Length==0,"Commit frozen VF protocol before batch execution.");
        var commit=Git("rev-parse","HEAD");var json=new JsonSerializerOptions{WriteIndented=true};json.Converters.Add(new JsonStringEnumConverter());
        var files=Git("ls-files","src","tests/Shared","tests/ModalTesting.Numerics.Tests/VectorFitExperimentTests.cs","tests/ModalTesting.Numerics.Tests/ModalTesting.Numerics.Tests.csproj",
            "Directory.Build.props","Directory.Build.targets","docs/algorithms/vector-fit-study-protocol.md","tools/validation/OfflineValidation/VectorFitStudy.cs",
            "tools/validation/OfflineValidation/WeightedScanStudy.cs","tools/validation/OfflineValidation/RepeatabilityStudy.cs","tools/validation/OfflineValidation/Program.cs",
            "tools/validation/OfflineValidation/OfflineValidation.csproj","tools/validation/summarize_vector_fit.py","tools/validation/summarize_repeatability.py").Split('\n',StringSplitOptions.RemoveEmptyEntries);
        var hashes=files.ToDictionary(p=>p.Trim(),p=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p.Trim()))));
        var priorBytes=await File.ReadAllBytesAsync(priorPath);var priorHash=Convert.ToHexString(SHA256.HashData(priorBytes));
        Require(priorHash=="6406C74C3838BB3BE81F2E17C47230C28ED8AE6F8D97152E6EA2C3226320BBE9","Unexpected prior repeatability report.");
        using var prior=JsonDocument.Parse(priorBytes);var old=prior.RootElement.GetProperty("Cases").EnumerateArray().ToDictionary(c=>(c.GetProperty("Group").GetInt32(),c.GetProperty("Repetition").GetInt32()));
        var output=Path.GetFullPath("artifacts/validation/vector-fit-study/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(Path.Combine(output,"records"));
        await File.WriteAllTextAsync(Path.Combine(output,"frozen-sources.json"),JsonSerializer.Serialize(hashes,json));
        var definitions=new List<VfDefinition>();
        foreach(var c in RepeatabilityCase.All)for(var r=0;r<12;r++)definitions.Add(new("repeat-regression",c.Name,c.Domain,c.Seed(r),c.Noise,c.Truth,c.WeakTruthIndices,c.CreateAsync,c.Group,r));
        foreach(var (c,i) in VectorFitCase.Validation.Select((c,i)=>(c,i)))foreach(var (noise,ni) in new[]{.001,.004}.Select((n,i)=>(n,i)))
            foreach(var seed in VectorFitCase.Seeds)foreach(var (domain,di) in new[]{"covariance","time-h1"}.Select((d,i)=>(d,i)))
                definitions.Add(new("new-validation",c.Structure.Name,domain,seed+10000*i+1000*ni+500*di,noise,c.Structure.TruthModes,c.WeakIndices,s=>c.CreateAsync(domain,noise,s)));
        foreach(var (name,domain,seed,noise) in new[]{("validation-weak-four","covariance",12011,.009),("validation-weak-four","time-h1",24019,.002),("validation-edge-broad","covariance",12011,.009)})
        {
            var c=WeightedScanCase.Validation.Single(c=>c.Structure.Name==name);
            definitions.Add(new("prior-adverse",name,domain,seed,noise,c.Structure.TruthModes,name.Contains("weak")?[1]:[],async s=>
            {
                if(domain=="covariance")return c.Covariance(noise,s);
                var reader=new IndependentTimeTransferFixture(noise,s,response:c.Structure.Response,noiseShape:c.NoiseMultiplier);
                return new((await new SignalTransferAnalyzer().AnalyzeAsync(reader,reader.Options,[1]))[0],20,400);
            }));
        }
        Require(definitions.Count==371,"Fixed VF cohort changed.");
        var records=new List<VfRecord>();var unique=new HashSet<string>();var timer=Stopwatch.StartNew();var scanOptions=new ModalScanOptions(20,400);
        foreach(var d in definitions)
        {
            var failures=new List<string>();SignalTransferInput? train=null,independent=null;
            try{train=await d.Create(d.Seed);}catch(Exception e)when(StudyFailure(e)){failures.Add("training: "+e.Message);}
            try{independent=await d.Create(d.Seed+1000000);}catch(Exception e)when(StudyFailure(e)){failures.Add("independent: "+e.Message);}
            var th=train is null?null:NumericalHash(train);var ih=independent is null?null:NumericalHash(independent);
            foreach(var h in new[]{th,ih}.OfType<string>())Require(unique.Add(h),"Duplicate numerical record in VF cohort.");
            var methods=new List<VfMethod>();AdvancedModalResult? baseline=null;ScanWeightEvidence? weight=null;
            foreach(var method in new[]{"production","iterated-sk","vector-fit"})
            {
                var watch=Stopwatch.StartNew();var errors=new List<string>();AdvancedModalResult? scan=null;VectorFitOrder[]? vt=null;IReadOnlyList<IteratedOrderTrace>? it=null;
                try
                {
                    if(train is null)throw new ArgumentException("Training input unavailable.");
                    if(method=="production") {scan=baseline=AdvancedModalIdentifier.Scan(train.Response,scanOptions);weight=WeightedLscfExperiment.Weights(scan,train);}
                    else
                    {
                        if(weight?.RowWeights is not {} w)throw new ArgumentException(weight?.Unavailable??"Weights unavailable.");
                        if(method=="vector-fit"){var r=VectorFitExperiment.Scan(train.Response,scanOptions,w);scan=r.Result;vt=r.Trace;}
                        else{var r=IteratedLscfExperiment.Scan(train.Response,scanOptions,w);scan=r.Result;it=r.Trace;if(r.Failure is not null)errors.Add(r.Failure);}
                    }
                }
                catch(Exception e)when(StudyFailure(e)){errors.Add("scan: "+e.Message);}
                watch.Stop();var selections=new List<VfSelection>();AdvancedModalResult? assessed=scan;
                foreach(var noise in new[]{false,true})
                {
                    var policy=noise?"h1-noise":"whole-error";
                    try
                    {
                        if(assessed is null||train is null)throw new ArgumentException("Scan unavailable.");
                        assessed=AdvancedModalIdentifier.AssessSingleCandidates(assessed,train,new(NoiseAssumptionsConfirmed:noise));
                        selections.Add(EvaluateVf(assessed,independent,d.Truth,policy));
                    }
                    catch(Exception e)when(StudyFailure(e))
                    {selections.Add(new(policy,[],RepeatabilityScoring.Evaluate(d.Truth,[]),[],[],[],null,null,null,null,[e.Message]));}
                }
                methods.Add(new(method,watch.Elapsed.TotalMilliseconds,scan?.Orders.ToArray()??[],vt,it,selections.ToArray(),errors.ToArray()));
            }
            bool? reproduced=null;
            if(d.PriorGroup is {} group&&d.PriorRepeat is {} repeat)
            {
                var expected=old[(group,repeat)];var actual=methods[0];
                Require(th==expected.GetProperty("Training").GetProperty("NumericHash").GetString()&&ih==expected.GetProperty("Independent").GetProperty("NumericHash").GetString(),"Previous inputs changed.");
                Require(JsonSerializer.Serialize(expected.GetProperty("Orders").Deserialize<ModalOrderResult[]>(json),json)==JsonSerializer.Serialize(actual.Orders,json),"Production orders changed.");
                foreach(var p in actual.Selections)
                {
                    var e=expected.GetProperty("Policies").EnumerateArray().Single(e=>e.GetProperty("Policy").GetString()==p.Policy);
                    Require(e.GetProperty("Selected").Deserialize<RepeatEstimate[]>(json)!.SequenceEqual(p.Selected),"Production selection changed.");
                    if(e.GetProperty("Reconstruction").ValueKind!=JsonValueKind.Null)
                    {
                        var r=e.GetProperty("Reconstruction");Require(r.GetProperty("TrainingError").GetDouble()==p.TrainingError,"Production error changed.");
                        Require(r.GetProperty("IndependentError").GetDouble()==p.IndependentError,"Independent reconstruction score changed.");
                    }
                }
                reproduced=true;
            }
            VfComplex[] Band(SignalTransferInput? x)=>x?.Response.Samples.Select(s=>new VfComplex(s.FrequencyHz,s.Value.Real,s.Value.Imaginary)).ToArray()??[];
            var record=new VfRecord(d.Cohort,d.Name,d.Domain,d.Seed,d.Seed+1000000,d.Noise,d.Truth,d.Weak,th,ih,Band(train),Band(independent),reproduced,weight,methods.ToArray(),failures.ToArray());records.Add(record);
            await File.WriteAllTextAsync(Path.Combine(output,"records",$"{records.Count:D3}.json"),JsonSerializer.Serialize(record,json));
            await File.WriteAllTextAsync(Path.Combine(output,"progress.json"),JsonSerializer.Serialize(new{Completed=records.Count,Expected=371,ElapsedSeconds=timer.Elapsed.TotalSeconds},json));
            Console.WriteLine($"{records.Count}/371 {d.Cohort} {d.Name} {d.Domain} {d.Seed} "+string.Join(" ",methods.Select(m=>$"{m.Method}:{string.Join('/',m.Selections.Select(p=>p.Selected.Length))}")));
        }
        foreach(var(p,h)in hashes)Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))==h,"Frozen source changed: "+p);
        Require(Git("status","--porcelain").Length==0&&Git("rev-parse","HEAD")==commit,"Repository changed during VF run.");
        await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{Algorithm=VectorFitExperiment.Algorithm,Commit=commit,SourceHashes=hashes,PriorReportSha256=priorHash,
            ExpectedCases=371,UniqueNumericalInputs=unique.Count,ElapsedSeconds=timer.Elapsed.TotalSeconds,ScanOptions=scanOptions,Cases=records},json));
        Console.WriteLine("Vector fit study: "+output);
    }
    private static VfSelection EvaluateVf(AdvancedModalResult scan,SignalTransferInput? independent,EvaluationPole[] truth,string policy)
    {
        var keys=AdvancedModalIdentifier.Suggest(scan);var selected=keys.Select(k=>scan.Poles.Single(p=>p.Key==k)).OrderBy(p=>p.FrequencyHz).Select(p=>new RepeatEstimate(p.Key,p.FrequencyHz,p.DampingRatio)).ToArray();
        var score=RepeatabilityScoring.Evaluate(truth,selected.Select(p=>new EvaluationPole(p.FrequencyHz,p.DampingRatio)).ToArray());
        var evidence=scan.CandidateReview!.Evidence;var stages=truth.Select((t,i)=>
        {
            var near=scan.Poles.Where(p=>Math.Abs(p.FrequencyHz/t.FrequencyHz-1)<=.01).ToArray();
            return new VfStage(i,near.Length>0,near.Any(p=>p.Consecutive>=scan.Options.StableTransitions),near.Any(p=>evidence.Single(e=>e.PoleKey==p.Key).Status==SharedCandidateStatus.Recommended),score.Selection.Matches.Any(m=>m.TruthIndex==i));
        }).ToArray();
        AdvancedModalResult? r=null;double? error=null;var failures=new List<string>();
        if(keys.Count>0)
        {
            try{r=AdvancedModalIdentifier.Reconstruct(scan,keys);}catch(Exception e)when(StudyFailure(e)){failures.Add("reconstruction: "+e.Message);}
            if(r is not null)try{error=RepeatError(independent,r.ResponseAt);}catch(Exception e)when(StudyFailure(e)){failures.Add("independent evaluation: "+e.Message);}
        }
        return new(policy,selected,score,stages,evidence.Select(e=>new VfEvidence(e.PoleKey,e.Status,e.Reason)).ToArray(),r?.Selected.ToArray()??[],r?.UpperResidual,r?.LowerResidual,r?.RelativeError,error,failures.ToArray());
    }
}
