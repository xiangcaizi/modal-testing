using System.Diagnostics;
using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidatePolyreference()
    {
        var directory = Path.GetFullPath("artifacts/validation/polyreference/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(directory); var results = new List<object>();
        foreach (var (name, second, noise, weak) in new[]
        {
            ("separated", 180d, 0d, 1d), ("close", 102d, 0d, 1d),
            ("repeated", 100d, 0d, 1d), ("noise", 180d, .001, 1d),
            ("weak", 180d, 0d, .01), ("weak-with-noise", 180d, .001, .1)
        })
        {
            var input = PolyreferenceFixture.Create(secondHz: second, noise: noise, weak: weak);
            var watch = Stopwatch.StartNew(); var scan = PolyreferenceModalIdentifier.Scan(input, new(2, 12));
            var order = scan.Orders.Single(o => o.Degree == 8); Require(order.Failure is null, order.Failure ?? "");
            var frequencies = new[] { 100d, second }; var chosen = new List<PolyreferencePole>();
            foreach (var frequency in frequencies)
            {
                var p = order.Poles.Where(p => chosen.All(c => c.Key != p.Key)).MinBy(p => Math.Abs(p.FrequencyHz - frequency))!;
                Require(p is not null && Math.Abs(p.FrequencyHz / frequency - 1) < .001, name + ": frequency error");
                Require(Math.Abs(p!.DampingRatio / .012 - 1) < .03, name + ": damping error"); chosen.Add(p);
            }
            var fit = PolyreferenceReconstructor.Reconstruct(scan, chosen.Select(p => p.Key)); watch.Stop();
            Require(fit.RelativeErrors.All(e => e is >= 0 and < .02), name + ": reconstruction error");
            results.Add(new
            {
                Name = name, ExpectedHz = frequencies, ExpectedDamping = .012, NoiseCoefficient = noise, WeakModeScale = weak,
                InputFingerprint = input.Fingerprint, Rows = input.Layout.Rows.Count, References = input.Layout.Columns.Count,
                FrequencyRows = input.Frequencies.Count, ElapsedMilliseconds = watch.Elapsed.TotalMilliseconds,
                scan.ReferenceSingularRatio, SelectedDegree = order.Degree,
                Selected = chosen.Select(p => new { p.Key, p.FrequencyHz, p.DampingRatio, p.RepeatedCluster, p.StableTransitions, p.ParticipationMac, p.EigenpairResidual,
                    Participation = p.Participation.Select(z => new { z.Real, z.Imaginary }) }),
                fit.RelativeErrors,
                MissedTruthAtSelectedDegree = frequencies.Count(f => !order.Poles.Any(p => Math.Abs(p.FrequencyHz / f - 1) < .001)),
                UnmatchedStableAtSelectedDegree = order.Poles.Count(p => p.StableTransitions >= 2 && frequencies.All(f => Math.Abs(p.FrequencyHz / f - 1) >= .001)),
                Orders = scan.Orders.Select(o => new { o.Degree, o.CompanionDimension, o.EffectiveRank, o.EquationRelativeError, o.Failure,
                    Poles = o.Poles.Select(p => new { p.FrequencyHz, p.DampingRatio, p.StableTransitions, p.RepeatedCluster, p.PreviousIndex, p.ParticipationMac }) })
            });
        }
        var rejected = false;
        try { PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.Create(collinear: true), new()); }
        catch (ArgumentException e) when (e.Message.Contains("参考信息不足")) { rejected = true; }
        Require(rejected, "Collinear references accepted");
        await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
        {
            Algorithm = PolyreferenceModalResult.Algorithm, CreatedUtc = DateTime.UtcNow, HardwareCalls = 0,
            CollinearReferencesRejected = rejected, Results = results,
            Scope = "Independent analytical oscillators, not measured accuracy. Repeated modes are assessed as a reconstructed matrix, not unique individual vectors."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("pLSCF independent benchmarks passed: " + directory);
    }
}
