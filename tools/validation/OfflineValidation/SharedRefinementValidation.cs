using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSharedRefinement()
    {
        var output = Path.GetFullPath("artifacts/validation/shared-refinement/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var cases = new List<object>();
        foreach (var noise in new[] { .001, .003, .01, .03 })
        foreach (var seed in new[] { 7, 51, 913 })
        {
            var input = NoisySharedFixture.Input(noise, seed);
            var snr = input.Channels.Select((c, i) => 10 * Math.Log10(c.Samples.Sum(s => Math.Pow(NoisySharedFixture.Truth(i, s.FrequencyHz).Magnitude, 2)) /
                c.Samples.Sum(s => Math.Pow((s.Value - NoisySharedFixture.Truth(i, s.FrequencyHz)).Magnitude, 2)))).ToArray();
            var scan = AdvancedModalIdentifier.ScanShared(input);
            var keys = AdvancedModalIdentifier.SuggestShared(scan); // Freeze decisions before reading any truth.
            object? weighted = null, equal = null; string? failure = null;
            var selected = scan.Scan.Poles.Where(p => keys.Contains(p.Key)).OrderBy(p => p.FrequencyHz).ToArray();
            var selection = Metrics(selected.Select(p => (p.FrequencyHz, p.DampingRatio)).ToArray());
            if (keys.Count > 0)
            {
                try
                {
                    var baseline = AdvancedModalIdentifier.ReconstructShared(scan, keys);
                    object Refine(SharedRefinementWeighting weighting)
                    {
                        var r = SharedModalRefiner.Refine(baseline, weighting, true).Refinement!;
                        Require(r.AfterWeightedError <= r.BeforeWeightedError + 1e-12, "Refinement objective increased");
                        return new { r.BeforeWeightedError, r.AfterWeightedError, r.Data.Stop, r.Data.Iterations, r.RelativeErrors,
                            Accuracy = Metrics(r.Data.Poles.Select(p => (p.FrequencyHz, p.DampingRatio)).ToArray()) };
                    }
                    equal = Refine(SharedRefinementWeighting.EqualChannel); weighted = Refine(SharedRefinementWeighting.H1OutputNoise);
                }
                catch (ArgumentException e) { failure = e.Message; }
            }
            if (noise <= .003) Require(selection.Missed == 0 && selection.Extra == 0 && failure is null, "Low-noise blind selection regressed");
            cases.Add(new { NoiseCoefficient = noise, Seed = seed, SignalToNoiseDb = snr, SelectedKeys = keys, Selection = selection, Equal = equal, Weighted = weighted, Failure = failure });
        }
        await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
        {
            Method = "Public scan → SuggestShared → reconstruct all suggestions → optional refinement; no truth-based pole/order selection",
            Scope = "Two responses, one reference, analytical four-mode covariance fixture; local output-noise diagonal approximation; not hardware accuracy or confidence bounds",
            Matching = "After selection only: one-to-one within 1% frequency, unmatched true modes count as missed, unmatched selected poles as extra",
            Cases = cases
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Blind selection and refinement validation passed: " + output);
    }
    private sealed record BlindMetrics(int Missed, int Extra, double? MaximumFrequencyRelativeError, double? MaximumDampingRelativeError);
    private static BlindMetrics Metrics((double FrequencyHz, double DampingRatio)[] poles)
    {
        var used = new HashSet<int>(); var frequency = new List<double>(); var damping = new List<double>();
        for (var j = 0; j < NoisySharedFixture.Frequencies.Length; j++)
        {
            var f = NoisySharedFixture.Frequencies[j];
            var match = Enumerable.Range(0, poles.Length).Where(i => !used.Contains(i) && Math.Abs(poles[i].FrequencyHz / f - 1) <= .01).OrderBy(i => Math.Abs(poles[i].FrequencyHz - f)).Select(i => (int?)i).FirstOrDefault();
            if (match is not { } index) continue;
            used.Add(index); frequency.Add(Math.Abs(poles[index].FrequencyHz / f - 1)); damping.Add(Math.Abs(poles[index].DampingRatio / NoisySharedFixture.Damping[j] - 1));
        }
        return new(NoisySharedFixture.Frequencies.Length - used.Count, poles.Length - used.Count, frequency.Count == 0 ? null : frequency.Max(), damping.Count == 0 ? null : damping.Max());
    }
}
