using System.Diagnostics;
using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidatePolyreferenceGroups()
    {
        var output = Path.GetFullPath("artifacts/validation/polyreference-groups/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(output); var results = new List<object>();
        foreach (var (name, spacing, noise, weak, seed) in new[]
        {
            ("repeated", 0d, 0d, 1d, 7), ("near-repeated", .0001, 0d, 1d, 7),
            ("close-noisy", .1, .0001, 1d, 7), ("weak-noisy-7", 3d, .001, .1, 7),
            ("weak-noisy-51", 3d, .001, .1, 51), ("weak-noisy-913", 3d, .001, .1, 913)
        })
        {
            var input = PolyreferenceFixture.ThreeReferences(spacing, noise, weak, seed); var watch = Stopwatch.StartNew();
            var scan = PolyreferenceModalIdentifier.Scan(input, new(2, 12)); var order = scan.Orders.Single(o => o.Degree == 8);
            double[] frequencies = [65, 110, 110 + spacing, 240]; double[] dampings = [.008, .02, spacing < .01 ? .02 : .025, .015];
            var selected = new List<PolyreferencePole>();
            foreach (var hz in frequencies) selected.Add(order.Poles.Where(p => selected.All(s => s.Key != p.Key)).MinBy(p => Math.Abs(p.FrequencyHz - hz))!);
            var frequencyErrors = selected.Select((p, i) => Math.Abs(p.FrequencyHz / frequencies[i] - 1)).ToArray();
            var dampingErrors = selected.Select((p, i) => Math.Abs(p.DampingRatio / dampings[i] - 1)).ToArray();
            Require(frequencyErrors.All(e => e < .002) && dampingErrors.All(e => e < .10), name + ": pole error");
            var fit = PolyreferenceReconstructor.Reconstruct(scan, selected.Select(p => p.Key));
            Require(fit.RelativeErrors.All(e => e < .02), name + ": reconstruction error");
            if (spacing == 0) Require(scan.Groups.Any(g => g.Recommended && g.Members.Count == 2), "Repeated group not stable");
            watch.Stop();
            results.Add(new { Name = name, ExpectedHz = frequencies, ExpectedDamping = dampings, NoiseCoefficient = noise,
                WeakModeGain = weak, Seed = seed, input.Fingerprint, SelectedDegree = 8, FrequencyRelativeErrors = frequencyErrors,
                DampingRelativeErrors = dampingErrors, fit.RelativeErrors, GroupEvidence = scan.Groups,
                ExtraStableAtDegree8 = order.Poles.Count(p => p.StableTransitions >= 2 && frequencies.All(f => Math.Abs(p.FrequencyHz / f - 1) >= .002)),
                ElapsedMilliseconds = watch.Elapsed.TotalMilliseconds });
        }
        var full = PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(secondHz: 100), new(2, 12));
        Require(full.Groups.Count > 0 && full.Groups.All(g => !g.Recommended && g.SubspaceOverlap is null), "Full span misrepresented as evidence");
        await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
        { Status = "passed", HardwareCalls = 0, GroupAlgorithm = PolyreferenceGroupAssessment.Algorithm,
            FullSpanNotRecommended = true, Results = results,
            Scope = "Independent analytical truth; truth-assisted one-to-one matching at degree 8 for error measurement, not automatic mode-count validation. Noise coefficient is not SNR. No measured-accuracy claim." },
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Repeated group benchmarks passed: " + output);
    }
}
