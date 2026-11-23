using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private sealed record RepeatInput(string NumericHash, string SampleFingerprint, long Averages, double EffectiveAverages, double SampleRate,
        int SegmentLength, long SampleCount, string NoiseAvailability);
    private sealed record RepeatEstimate(string Key, double FrequencyHz, double DampingRatio);
    private sealed record RepeatStage(int TruthIndex, bool Generated, bool Stable, bool Recommended, bool Selected);
    private sealed record RepeatReconstruction(IReadOnlyList<ModalResidue> Residues, double UpperResidual, double LowerResidual, double? TrainingError, double? IndependentError);
    private sealed record RepeatRefinement(SharedRefinementData Data, object Review, double BeforeObjective, double AfterObjective,
        double? IndependentError, RepeatabilityScore Score);
    private sealed record RepeatPolicy(string Policy, string? Failure, RepeatEstimate[] Selected, RepeatabilityScore? Score,
        RepeatStage[] Stages, IReadOnlyList<SingleCandidateEvidence> Evidence, RepeatReconstruction? Reconstruction, string? ReconstructionFailure,
        RepeatRefinement? Refinement, string? RefinementUnavailable, IReadOnlyList<string> EvaluationFailures);
    private sealed record RepeatRecord(int Group, string Name, string Domain, double Noise, int Repetition, int Seed, int IndependentSeed,
        EvaluationPole[] Truth, int[] WeakTruthIndices, IReadOnlyList<string> Failures, RepeatInput? Training, RepeatInput? Independent,
        IReadOnlyList<ModalOrderResult> Orders, IReadOnlyList<RepeatPolicy> Policies);

    private static async Task ValidateRepeatabilityStudy()
    {
        static string Git(params string[] args)
        {
            var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var arg in args) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!; var output = process.StandardOutput.ReadToEnd(); var error = process.StandardError.ReadToEnd(); process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException(error); return output.Trim();
        }
        Require(Git("status", "--porcelain").Length == 0, "Commit protocol and implementation before running the frozen batch.");
        var commit = Git("rev-parse", "HEAD");
        var output = Path.GetFullPath("artifacts/validation/repeatability-study/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(Path.Combine(output, "records"));
        var options = new JsonSerializerOptions { WriteIndented = true }; options.Converters.Add(new JsonStringEnumConverter());
        var paths = Git("ls-files", "src", "tests/Shared", "tests/ModalTesting.Numerics.Tests/RepeatabilityStudyTests.cs",
            "tests/ModalTesting.Numerics.Tests/ModalTesting.Numerics.Tests.csproj", "Directory.Build.props", "Directory.Build.targets",
            "docs/algorithms/repeatability-study-protocol.md", "tools/validation/OfflineValidation/RepeatabilityStudy.cs",
            "tools/validation/OfflineValidation/WeightedScanStudy.cs", "tools/validation/OfflineValidation/Program.cs",
            "tools/validation/OfflineValidation/OfflineValidation.csproj", "tools/validation/summarize_repeatability.py").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var hashes = paths.ToDictionary(p => p.Trim(), p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p.Trim()))));
        await File.WriteAllTextAsync(Path.Combine(output, "frozen-sources.json"), JsonSerializer.Serialize(hashes, options));
        var clock = Stopwatch.StartNew(); var records = new List<RepeatRecord>(); var allHashes = new HashSet<string>();
        var scanOptions = new ModalScanOptions(20, 400, 4, 24);
        foreach (var c in RepeatabilityCase.All)
            for (var r = 0; r < RepeatabilityCase.Repetitions; r++)
            {
                var failures = new List<string>(); SignalTransferInput? training = null, independent = null;
                try { training = await c.CreateAsync(c.Seed(r)); }
                catch (Exception e) when (StudyFailure(e)) { failures.Add("training-input: " + e.Message); }
                try { independent = await c.CreateAsync(c.Seed(r) + 1000000); }
                catch (Exception e) when (StudyFailure(e)) { failures.Add("independent-input: " + e.Message); }
                RepeatInput? Input(SignalTransferInput? value)
                {
                    if (value is null) return null;
                    var hash = NumericalHash(value); Require(allHashes.Add(hash), "Numerical input duplicated across independent records.");
                    var source = value.Spectrum.Source;
                    return new(hash, source.SampleFingerprint, source.AverageCount, value.Spectrum.Quality.EffectiveAverages,
                        source.Header.ActualRateHz, source.Options.SegmentLength, source.Options.SampleCount, value.Spectrum.Quality.UnavailableReason);
                }
                var trainEvidence = Input(training); var independentEvidence = Input(independent);
                AdvancedModalResult? raw = null; var policies = new List<RepeatPolicy>();
                if (training is not null)
                {
                    try { raw = AdvancedModalIdentifier.Scan(training.Response, scanOptions); }
                    catch (Exception e) when (StudyFailure(e)) { failures.Add("scan: " + e.Message); }
                    if (raw is not null)
                    {
                        AdvancedModalResult? assessed = null;
                        foreach (var noise in new[] { false, true })
                        {
                            var name = noise ? "h1-noise" : "whole-error";
                            try
                            {
                                assessed = AdvancedModalIdentifier.AssessSingleCandidates(assessed ?? raw, training, new(NoiseAssumptionsConfirmed: noise));
                                policies.Add(Evaluate(assessed, training, independent, c, name));
                            }
                            catch (Exception e) when (StudyFailure(e))
                            { policies.Add(new(name, e.GetType().Name + ": " + e.Message, [], null, [], [], null, null, null, "Policy evaluation failed", [])); }
                        }
                    }
                }
                var record = new RepeatRecord(c.Group, c.Name, c.Domain, c.Noise, r, c.Seed(r), c.Seed(r) + 1000000,
                    c.Truth, c.WeakTruthIndices, failures, trainEvidence, independentEvidence, raw?.Orders ?? [], policies);
                records.Add(record);
                await File.WriteAllTextAsync(Path.Combine(output, "records", $"{c.Group:D2}-{r:D2}.json"), JsonSerializer.Serialize(record, options));
                await File.WriteAllTextAsync(Path.Combine(output, "progress.json"), JsonSerializer.Serialize(new { Completed = records.Count, Expected = 240, ElapsedSeconds = clock.Elapsed.TotalSeconds }, options));
                Console.WriteLine($"{records.Count}/240 {c.Name} noise={c.Noise} repeat={r + 1} " + string.Join(" ", policies.Select(p => $"{p.Policy}:{p.Selected.Length}/{p.Refinement?.Data.Stop.ToString() ?? p.RefinementUnavailable}")));
            }
        Require(records.Count == 240, "Frozen case count changed.");
        foreach (var (path, hash) in hashes) Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) == hash, "Source changed during run: " + path);
        Require(Git("rev-parse", "HEAD") == commit && Git("status", "--porcelain").Length == 0, "Repository changed during run.");
        await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
        {
            Algorithm = "siso-independent-repeatability-diagnosis-v1", Commit = commit, SourceHashes = hashes, ExpectedCases = 240,
            RepetitionsPerCondition = 12, UniqueNumericalInputs = allHashes.Count, ScanOptions = scanOptions, ElapsedSeconds = clock.Elapsed.TotalSeconds,
            Scope = "Known structures; new independent random records. No hardware, confidence interval, threshold or algorithm change. Truth used only after frozen selection/refinement.",
            Cases = records
        }, options));
        Console.WriteLine("Repeatability study: " + output);
    }

    private static bool StudyFailure(Exception e) => e is ArgumentException or ArithmeticException or InvalidOperationException or MathNet.Numerics.NonConvergenceException;

    private static RepeatPolicy Evaluate(AdvancedModalResult scan, SignalTransferInput training, SignalTransferInput? independent, RepeatabilityCase c, string policy)
    {
        var keys = AdvancedModalIdentifier.Suggest(scan);
        var selected = keys.Select(k => scan.Poles.Single(p => p.Key == k)).OrderBy(p => p.FrequencyHz).Select(p => new RepeatEstimate(p.Key, p.FrequencyHz, p.DampingRatio)).ToArray();
        AdvancedModalResult? reconstructed = null; SharedModalRefinement? refinement = null;
        RepeatReconstruction? reconstruction = null; string? reconstructionFailure = null;
        var evaluationFailures = new List<string>();
        string? refinementUnavailable = keys.Count == 0 ? "No selected candidates" : keys.Count > 8 ? "More than eight selected candidates" : null;
        if (keys.Count > 0)
        {
            try
            {
                reconstructed = AdvancedModalIdentifier.Reconstruct(scan, keys);
            }
            catch (Exception e) when (StudyFailure(e)) { reconstructionFailure = e.GetType().Name + ": " + e.Message; refinementUnavailable = "Reconstruction failed"; }
        }
        if (reconstructed is not null && refinementUnavailable is null)
        {
            try { refinement = SharedModalRefiner.RefineSingle(reconstructed, training, SharedRefinementWeighting.H1OutputNoise, true).Refinement!; }
            catch (Exception e) when (StudyFailure(e)) { refinementUnavailable = e.GetType().Name + ": " + e.Message; }
        }
        // No truth or independent-record values are used for fitting or selection above.
        double? Error(string stage, Func<double, System.Numerics.Complex> model)
        {
            try { return RepeatError(independent, model); }
            catch (Exception e) when (StudyFailure(e)) { evaluationFailures.Add(stage + ": " + e.Message); return null; }
        }
        if (reconstructed is not null) reconstruction = new(reconstructed.Selected, reconstructed.UpperResidual, reconstructed.LowerResidual,
            reconstructed.RelativeError, Error("reconstruction-independent", reconstructed.ResponseAt));
        var truth = c.Truth;
        var score = RepeatabilityScoring.Evaluate(truth, selected.Select(p => new EvaluationPole(p.FrequencyHz, p.DampingRatio)).ToArray());
        var stages = truth.Select((t, i) =>
        {
            var near = scan.Poles.Where(p => Math.Abs(p.FrequencyHz / t.FrequencyHz - 1) <= .01).ToArray();
            return new RepeatStage(i, near.Length > 0, near.Any(p => p.Consecutive >= scan.Options.StableTransitions),
                near.Any(p => scan.CandidateReview!.Evidence.Single(e => e.PoleKey == p.Key).Status == SharedCandidateStatus.Recommended),
                score.Selection.Matches.Any(m => m.TruthIndex == i));
        }).ToArray();
        var refined = refinement is null ? null : new RepeatRefinement(refinement.Data, refinement.Review.Poles,
            refinement.BeforeWeightedError, refinement.AfterWeightedError, Error("refinement-independent", f => refinement.ResponseAt(0, f)),
            RepeatabilityScoring.Evaluate(truth, refinement.Data.Poles.Select(p => new EvaluationPole(p.FrequencyHz, p.DampingRatio)).ToArray()));
        return new(policy, null, selected, score, stages, scan.CandidateReview!.Evidence, reconstruction, reconstructionFailure, refined, refinementUnavailable, evaluationFailures);
    }

    private static double? RepeatError(SignalTransferInput? input, Func<double, System.Numerics.Complex> model)
    {
        if (input is null) return null;
        var band = input.Response.Samples; var scale = band.Max(s => s.Magnitude);
        var error = Math.Sqrt(band.Sum(s => Math.Pow((s.Value - model(s.FrequencyHz)).Magnitude / scale, 2)) / band.Sum(s => Math.Pow(s.Magnitude / scale, 2)));
        if (!double.IsFinite(error)) throw new ArithmeticException("Non-finite independent relative error."); return error;
    }
}
