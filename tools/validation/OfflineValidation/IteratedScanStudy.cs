using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private sealed record IteratedStudyCase(string Group, string Name, string Domain, int Seed, double Noise, EvaluationPole[] Truth,
        string? InputFailure, string? TrainingNumericHash, string? IndependentNumericHash, string? TrainingFingerprint, string? IndependentFingerprint,
        ScanWeightEvidence? Weights, IReadOnlyList<WeightedMethod> Methods, IReadOnlyList<IteratedOrderTrace> Iterations, int[] WeakTruthIndices);

    private static async Task ValidateIteratedScanStudy()
    {
        var output = Path.GetFullPath("artifacts/validation/iterated-scan-study/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
        var sources = new[] { "docs/algorithms/weighted-lscf-study-protocol.md", "tests/Shared/WeightedLscfExperiment.cs", "tests/Shared/WeightedScanCases.cs",
            "tests/Shared/DiverseModalFixture.cs", "tests/Shared/IndependentTimeTransferFixture.cs", "tests/Shared/FiniteModalImpactFixture.cs",
            "tests/Shared/ModalSelectionEvaluation.cs", "tools/validation/OfflineValidation/WeightedScanStudy.cs", "docs/algorithms/iterated-lscf-study-protocol.md",
            "tests/Shared/IteratedLscfExperiment.cs", "tests/Shared/IteratedScanCases.cs", "tools/validation/OfflineValidation/IteratedScanStudy.cs",
            "tools/validation/summarize_weighted_scan.py", "tools/validation/summarize_iterated_scan.py" };
        var hashes = sources.ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
        await File.WriteAllTextAsync(Path.Combine(output, "frozen-sources.json"), JsonSerializer.Serialize(hashes, jsonOptions));
        var cases = new List<IteratedStudyCase>(); var options = new ModalScanOptions(20, 400, 4, 24);
        var timer = Stopwatch.StartNew();

        foreach (var profile in DiverseModalCase.Cases)
            foreach (var seed in profile.Holdout ? new[] { 4099, 8191 } : new[] { 7, 51 })
                foreach (var noise in profile.Holdout ? new[] { .0015, .008 } : new[] { .001, .006 })
                    foreach (var domain in new[] { "covariance", "time-h1" })
                        await Run("regression", profile.Name, domain, seed, noise, profile.TruthModes, async s =>
                        {
                            if (domain == "covariance") return profile.Create(noise, s);
                            var reader = new IndependentTimeTransferFixture(noise, s, response: profile.Response);
                            return new((await new SignalTransferAnalyzer().AnalyzeAsync(reader, reader.Options, [1]))[0], 20, 400);
                        });
        foreach (var (group, profiles) in new[] { ("prior-development", WeightedScanCase.Development), ("prior-validation", WeightedScanCase.Validation) })
            foreach (var profile in profiles)
                foreach (var seed in group == "prior-development" ? new[] { 271, 811 } : new[] { 12011, 24019 })
                    foreach (var noise in group == "prior-development" ? new[] { .001, .006 } : new[] { .002, .009 })
                        foreach (var domain in new[] { "covariance", "time-h1" })
                            await Run(group, profile.Structure.Name + "/" + profile.NoiseShape, domain, seed, noise, profile.Structure.TruthModes, async s =>
                            {
                                if (domain == "covariance") return profile.Covariance(noise, s);
                                var reader = new IndependentTimeTransferFixture(noise, s, response: profile.Structure.Response, noiseShape: profile.NoiseMultiplier);
                                return new((await new SignalTransferAnalyzer().AnalyzeAsync(reader, reader.Options, [1]))[0], 20, 400);
                            });
        foreach (var profile in IteratedScanCase.Validation)
            foreach (var seed in new[] { 33013, 55021 })
                foreach (var noise in new[] { .003, .007 })
                    foreach (var domain in new[] { "covariance", "time-h1" })
                        await Run("validation", profile.Structure.Name + "/" + profile.NoiseShape, domain, seed, noise, profile.Structure.TruthModes, async s =>
                        {
                            if (domain == "covariance") return profile.Covariance(noise, s);
                            var reader = new IndependentTimeTransferFixture(noise, s, response: profile.Structure.Response, noiseShape: profile.NoiseMultiplier);
                            return new((await new SignalTransferAnalyzer().AnalyzeAsync(reader, reader.Options, [1]))[0], 20, 400);
                        }, profile.WeakTruthIndices);
        foreach (var seed in new[] { 271, 811, 12011 })
            foreach (var noise in new[] { .00001, .0001 })
                await Run("finite-impacts", "four-mode-eight-hits", "impact-h1", seed, noise,
                    NoisySharedFixture.Frequencies.Select((f, i) => new EvaluationPole(f, NoisySharedFixture.Damping[i])).ToArray(), async s =>
                    {
                        var reader = new FiniteModalImpactFixture(s, noise); var analyzer = new SignalImpactAnalyzer();
                        var detected = await analyzer.DetectAsync(reader, reader.Options, [1], new(10, 128));
                        var review = new SignalImpactReview(detected.Settings, detected.Responses, detected.Candidates.Select(c =>
                            c.CanAccept ? c with { Decision = ImpactDecision.Accepted } : c).ToArray());
                        if (review.AcceptedCount == 0) throw new ArgumentException("No clean impact candidate; not forcing acceptance.");
                        return new((await analyzer.AnalyzeAsync(reader, reader.Options, review))[0], 20, 400);
                    });
        Require(cases.Count == 302, "Frozen study case count changed");
        foreach (var (file, hash) in hashes) Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))) == hash, "Frozen source changed during study: " + file);
        await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Algorithm = IteratedLscfExperiment.Algorithm,
            Baseline = "e01bbfb / unmodified production LSCF", Protocol = hashes, ExpectedCases = 302, ElapsedSeconds = timer.Elapsed.TotalSeconds,
            Scope = "Research only. Same inputs, orders, matching and review. Strict primary; conditional-noise secondary. New validation structures never tuned. Truth after selection; independent data never fits.", Cases = cases }, jsonOptions));
        Console.WriteLine("Iterated scan study: " + output);

        async Task Run(string group, string name, string domain, int seed, double noise, EvaluationPole[] truth, Func<int, Task<SignalTransferInput>> create, int[]? weakTruthIndices = null)
        {
            SignalTransferInput train, independent;
            try { train = await create(seed); independent = await create(seed + 1000000); }
            catch (Exception e) when (e is ArgumentException or ArithmeticException)
            { cases.Add(new(group, name, domain, seed, noise, truth, e.Message, null, null, null, null, null, [], [], weakTruthIndices ?? [])); await SaveProgress(); return; }
            var trainHash = NumericalHash(train); var independentHash = NumericalHash(independent);
            Require(trainHash != independentHash, "Training and independent numerical data identical");
            var methods = new List<WeightedMethod>(); ScanWeightEvidence? weights = null; IReadOnlyList<IteratedOrderTrace> iterations = [];
            var scanClock = Stopwatch.StartNew(); AdvancedModalResult? baseline = null;
            try { baseline = AdvancedModalIdentifier.Scan(train.Response, options); }
            catch (Exception e) when (e is ArgumentException or ArithmeticException)
            { methods.Add(new("baseline", e.Message, scanClock.Elapsed.TotalMilliseconds, null, [])); }
            if (baseline is not null)
            {
                var elapsed = scanClock.Elapsed.TotalMilliseconds;
                // Derivation of weights has no access to truth or the independent record.
                weights = WeightedLscfExperiment.Weights(baseline, train);
                methods.Add(Evaluate("baseline", baseline, elapsed));
                if (weights.RowWeights is { } rows)
                {
                    scanClock.Restart();
                    try
                    {
                        var scan = WeightedLscfExperiment.Scan(train.Response, options, rows); var scanMs = scanClock.Elapsed.TotalMilliseconds;
                        methods.Add(Evaluate("weighted", scan, scanMs));
                    }
                    catch (Exception e) when (e is ArgumentException or ArithmeticException)
                    { methods.Add(new("weighted", e.Message, scanClock.Elapsed.TotalMilliseconds, null, [])); }
                    scanClock.Restart();
                    try
                    {
                        var scan = IteratedLscfExperiment.Scan(train.Response, options, rows); iterations = scan.Trace;
                        var scanMs = scanClock.Elapsed.TotalMilliseconds;
                        methods.Add(scan.Result is { } result ? Evaluate("iterated", result, scanMs) : new("iterated", scan.Failure, scanMs, null, []));
                    }
                    catch (Exception e) when (e is ArgumentException or ArithmeticException)
                    { methods.Add(new("iterated", e.Message, scanClock.Elapsed.TotalMilliseconds, null, [])); }
                }
                else
                {
                    methods.Add(new("weighted", "Unavailable: " + weights.Unavailable, 0, null, []));
                    methods.Add(new("iterated", "Unavailable: " + weights.Unavailable, 0, null, []));
                }
            }
            cases.Add(new(group, name, domain, seed, noise, truth, null, trainHash, independentHash, train.Spectrum.Fingerprint, independent.Spectrum.Fingerprint, weights, methods, iterations, weakTruthIndices ?? []));
            await SaveProgress();

            WeightedMethod Evaluate(string method, AdvancedModalResult raw, double scanMs)
            {
                var policies = new List<WeightedSelection>();
                var strict = AdvancedModalIdentifier.AssessSingleCandidates(raw, train, new());
                var conditional = AdvancedModalIdentifier.AssessSingleCandidates(strict, train, new(NoiseAssumptionsConfirmed: true));
                foreach (var (policy, scan) in new[] { ("strict", strict), ("conditional-noise", conditional) })
                {
                    var keys = AdvancedModalIdentifier.Suggest(scan);
                    var selected = keys.Select(key => scan.Poles.Single(p => p.Key == key)).Select(p => new EvaluationPole(p.FrequencyHz, p.DampingRatio)).ToArray();
                    // All ground-truth access for scoring happens after the frozen production selection.
                    var evaluation = ModalSelectionEvaluation.Evaluate(truth, selected);
                    double? trainError = null, testError = null; string? failure = null;
                    if (keys.Count > 0) try
                    {
                        var fit = AdvancedModalIdentifier.Reconstruct(scan, keys); trainError = fit.RelativeError;
                        var scale = independent.Response.Samples.Max(s => s.Magnitude);
                        testError = Math.Sqrt(independent.Response.Samples.Sum(s => Math.Pow((s.Value - fit.ResponseAt(s.FrequencyHz)).Magnitude / scale, 2)) /
                            independent.Response.Samples.Sum(s => Math.Pow(s.Magnitude / scale, 2)));
                    }
                    catch (Exception e) when (e is ArgumentException or ArithmeticException) { failure = e.Message; }
                    var stages = truth.Select((t, i) =>
                    {
                        var near = scan.Poles.Where(p => Math.Abs(p.FrequencyHz / t.FrequencyHz - 1) <= .01).ToArray();
                        return new WeightedStage(t.FrequencyHz, near.Length, near.Count(p => p.Consecutive >= scan.Options.StableTransitions),
                            near.Count(p => scan.CandidateReview!.Evidence.Single(e => e.PoleKey == p.Key).Status == SharedCandidateStatus.Recommended),
                            evaluation.Matches.Any(m => m.TruthIndex == i));
                    }).ToArray();
                    policies.Add(new(policy, evaluation, selected, keys, trainError, testError, failure, stages,
                        scan.CandidateReview!.Evidence.Where(e => keys.Contains(e.PoleKey)).ToArray()));
                }
                return new(method, null, scanMs, raw.Orders, policies);
            }
            async Task SaveProgress()
            {
                var line = JsonSerializer.Serialize(cases[^1]);
                await File.AppendAllTextAsync(Path.Combine(output, "cases.jsonl"), line + "\n");
                Console.WriteLine($"{cases.Count}/302 {group} {name} {domain} seed={seed} noise={noise:G4}");
            }
        }
    }
}
