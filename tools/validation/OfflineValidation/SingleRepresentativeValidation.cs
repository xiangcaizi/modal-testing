using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSingleRepresentatives()
    {
        var output = Path.GetFullPath("artifacts/validation/single-representatives/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var reports = new List<object>();
        foreach (var profile in DiverseModalCase.Cases)
            foreach (var seed in profile.Holdout ? new[] { 4099, 8191 } : new[] { 7, 51 })
                foreach (var noise in profile.Holdout ? new[] { .0015, .008 } : new[] { .001, .006 })
                    foreach (var domain in new[] { "covariance", "time-h1" })
                    {
                        async Task<SignalTransferInput> Input(int s)
                        {
                            if (domain == "covariance") return profile.Create(noise, s);
                            var reader = new IndependentTimeTransferFixture(noise, s, response: profile.Response);
                            return new((await new SignalTransferAnalyzer().AnalyzeAsync(reader, reader.Options, [1]))[0], 20, 400);
                        }
                        var train = await Input(seed); var independent = await Input(seed + 1000000);
                        Require(train.Spectrum.Fingerprint != independent.Spectrum.Fingerprint, "Independent input reused training data");
                        var raw = AdvancedModalIdentifier.Scan(train.Response, new(20, 400, 4, 24));
                        var strict = AdvancedModalIdentifier.AssessSingleCandidates(raw, train, new());
                        var noiseReview = AdvancedModalIdentifier.AssessSingleCandidates(strict, train, new(NoiseAssumptionsConfirmed: true));
                        var policies = new List<object>(); var comparisons = new List<object>();
                        foreach (var (name, scan) in new[] { ("strict", strict), ("conditional-noise", noiseReview) })
                        {
                            var assessment = new SingleRepresentativeAssessment(scan);
                            var baseline = AdvancedModalIdentifier.Suggest(scan); var central = assessment.CentralKeys;
                            Require(baseline.Count == central.Count, "Representative policy changed eligible chain count");
                            var a = Evaluate(baseline, "baseline"); var b = Evaluate(central, "central");
                            comparisons.Add(new { Policy = name, Change = ModalSelectionEvaluation.Compare(a, b) });
                            SelectionEvaluation Evaluate(IReadOnlyList<string> keys, string selection)
                            {
                                var selected = keys.Select(k => scan.Poles.Single(p => p.Key == k)).ToArray();
                                var evaluated = ModalSelectionEvaluation.Evaluate(profile.TruthModes, selected.Select(p => new EvaluationPole(p.FrequencyHz, p.DampingRatio)).ToArray());
                                double? testError = null; string? failure = null;
                                if (keys.Count > 0) try
                                {
                                    var fit = AdvancedModalIdentifier.Reconstruct(scan, keys); var scale = independent.Response.Samples.Max(s => s.Magnitude);
                                    testError = Math.Sqrt(independent.Response.Samples.Sum(s => Math.Pow((s.Value - fit.ResponseAt(s.FrequencyHz)).Magnitude / scale, 2)) /
                                        independent.Response.Samples.Sum(s => Math.Pow(s.Magnitude / scale, 2)));
                                }
                                catch (ArgumentException e) { failure = e.Message; }
                                policies.Add(new { Policy = name + "-" + selection, SelectedKeys = keys, Selected = selected, Evaluation = evaluated, IndependentError = testError, Failure = failure });
                                return evaluated;
                            }
                            // Truth used only here, after production recommendation; reasons may overlap.
                            var stages = profile.TruthModes.Select(t =>
                            {
                                var near = scan.Poles.Where(p => Math.Abs(p.FrequencyHz / t.FrequencyHz - 1) <= .01).ToArray();
                                var evidence = scan.CandidateReview!.Evidence.Where(e => near.Any(p => p.Key == e.PoleKey)).ToArray();
                                return new { t.FrequencyHz, Generated = near.Length, Stable = near.Count(p => p.Consecutive >= scan.Options.StableTransitions),
                                    Recommended = evidence.Count(e => e.Status == SharedCandidateStatus.Recommended),
                                    Candidates = near.Select(p => new { p.Key, p.FrequencyHz, p.DampingRatio, p.Consecutive, Evidence = evidence.Single(e => e.PoleKey == p.Key) }) };
                            });
                            comparisons.Add(new { Policy = name, Choices = assessment.Choices, Stages = stages });
                        }
                        reports.Add(new { Profile = profile, Domain = domain, Seed = seed, Noise = noise, Train = train.Spectrum.Fingerprint,
                            Independent = independent.Spectrum.Fingerprint, Policies = policies, Comparisons = comparisons });
                        Console.WriteLine($"{profile.Name} {domain} {seed} {noise:G4}");
                    }
        await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Algorithm = SingleRepresentativeAssessment.Algorithm,
            Method = "120 varied structural/noise cases; frozen scans and thresholds; one-to-one truth matching only after selection; common/gained/lost separate; independent data never fits model.", Cases = reports }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Single representative validation: " + output);
    }
}
