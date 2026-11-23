using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Numerics.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSinglePolicyAudit(string path)
    {
        var output = Path.GetFullPath("artifacts/validation/single-policy-audit/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var cases = document.RootElement.GetProperty("Cases").Deserialize<WeakStudyCase[]>()!;
        Require(cases.Length == 160, "Expected the complete controlled weak-mode report");
        var conflicts = new List<object>(); var checkedMethods = 0; var numericalChecks = 0; double maxRatioDifference = 0;
        AdvancedModalResult? example = null; string? exampleKey = null;
        foreach (var c in cases)
        {
            var profile = IteratedScanCase.Validation.Single(p => p.Structure.Name + "/" + p.NoiseShape == c.Name);
            SignalTransferInput train;
            if (c.Domain == "covariance") train = c.Condition.Covariance(profile, c.Noise, c.Seed);
            else
            {
                var reader = new ControlledTimeTransferFixture(c.Noise * c.Condition.NoiseScale, c.Seed, averages: c.Condition.Averages,
                    response: profile.Structure.Response, noiseShape: profile.NoiseMultiplier, blockSize: c.Condition.SegmentLength);
                train = new((await new SignalTransferAnalyzer().AnalyzeAsync(reader, reader.Options, [1]))[0], 20, 400);
            }
            Require(NumericalHash(train) == c.TrainingNumericHash, "Controlled input changed");
            foreach (var m in c.Methods)
            {
                Require(m.Failure is null && m.Orders is not null, "Unexpected incomplete method");
                var raw = new AdvancedModalResult(train.Response, new(20, 400, 4, 24), m.Orders!);
                var strict = AdvancedModalIdentifier.AssessSingleCandidates(raw, train, new());
                var noise = AdvancedModalIdentifier.AssessSingleCandidates(strict, train, new(NoiseAssumptionsConfirmed: true));
                var a = m.Selections.Single(s => s.Policy == "strict"); var b = m.Selections.Single(s => s.Policy == "conditional-noise");
                Require(AdvancedModalIdentifier.Suggest(strict).SequenceEqual(a.SelectedKeys) && AdvancedModalIdentifier.Suggest(noise).SequenceEqual(b.SelectedKeys), "Saved policy selection changed");
                var audit = SingleCandidatePolicyAudit.Create(strict); checkedMethods++;
                Require(audit.Rows.Select(r => r.Noise).SequenceEqual(noise.CandidateReview!.Evidence), "Comparison changed noise evidence");
                foreach (var match in a.Evaluation.Matches.Where(match => c.WeakTruthIndices.Contains(match.TruthIndex) && b.Evaluation.Matches.All(other => other.TruthIndex != match.TruthIndex)))
                {
                    var key = a.SelectedKeys[match.EstimateIndex]; var row = audit.Rows.Single(r => r.Pole.Key == key);
                    var currentCheck = CheckRatio(row.Noise); var previousCheck = row.PreviousNoise is { } previous ? CheckRatio(previous) : null;
                    conflicts.Add(new { Condition = c.Group, c.Name, c.Domain, c.Seed, c.Noise, m.Method, Truth = c.Truth[match.TruthIndex], Match = match,
                        Comparison = row, CurrentIndependentRatio = currentCheck, PreviousIndependentRatio = previousCheck });
                    example ??= strict; exampleKey ??= key;
                }
                double[] CheckRatio(SingleCandidateEvidence evidence)
                {
                    var pole = strict.Poles.Single(p => p.Key == evidence.PoleKey);
                    var estimate = strict.CandidateReview!.Data.Estimates.Single(e => e.Order == pole.Order);
                    var bins = train.Spectrum.Bins.ToDictionary(b => b.FrequencyHz);
                    // Independent arithmetic from raw auto/cross spectra and the known non-overlapping block count.
                    var stds = strict.Band.Select(sample =>
                    {
                        var d = bins[sample.FrequencyHz].Density; var h = d.Cross / d.Force;
                        return Math.Sqrt(Math.Max(0, d.Response / d.Force - h.Magnitude * h.Magnitude) / c.Condition.Averages) / Math.Pow(2 * Math.PI * sample.FrequencyHz, 2);
                    }).ToArray();
                    var floor = Math.Max(stds.Max() * .001, strict.Band.Max(s => s.Magnitude) * 1e-6);
                    var componentSum = 0d; var residualSum = 0d; var count = 0;
                    for (var i = 0; i < strict.Band.Count; i++)
                    {
                        var sample = strict.Band[i];
                        if (sample.FrequencyHz < evidence.MinimumHz || sample.FrequencyHz > evidence.MaximumHz) continue;
                        var s = new Complex(0, 2 * Math.PI * sample.FrequencyHz);
                        var model = new Complex(estimate.UpperResidual - estimate.LowerResidual / Math.Pow(s.Imaginary, 2), 0); var component = Complex.Zero;
                        foreach (var residue in estimate.Residues)
                        {
                            var p = strict.Poles.Single(p => p.Key == residue.PoleKey); var r = new Complex(residue.Real, residue.Imaginary);
                            var v = r / (s - p.Pole) + Complex.Conjugate(r) / (s - Complex.Conjugate(p.Pole)); model += v;
                            if (p.Key == pole.Key) component = v;
                        }
                        var sigma = Math.Max(stds[i], floor); componentSum += Math.Pow(component.Magnitude / sigma, 2);
                        residualSum += Math.Pow((sample.Value - model).Magnitude / sigma, 2); count++;
                    }
                    var values = new[] { Math.Sqrt(componentSum / count), Math.Sqrt(residualSum / count) };
                    var delta = Math.Max(Math.Abs(values[0] - evidence.Response!.ModalToNoiseRatio!.Value), Math.Abs(values[1] - evidence.Response.ResidualToNoiseRatio!.Value));
                    Require(delta < 1e-8, "Independent ratio calculation disagrees"); maxRatioDifference = Math.Max(maxRatioDifference, delta); numericalChecks++;
                    return values;
                }
            }
        }
        Require(example is not null && exampleKey is not null, "No disagreement example found");
        var images = await ValidatePolicyAuditWindow(example!, exampleKey!, output);
        await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
        {
            SourceReport = Path.GetFullPath(path), SourceSha256 = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path))),
            Cases = cases.Length, CheckedMethods = checkedMethods, ConflictCount = conflicts.Count, NumericalChecks = numericalChecks,
            MaximumRatioDifference = maxRatioDifference, Conflicts = conflicts, Screenshots = images,
            Scope = "Known-case explanation audit; saved poles restored without rescanning. No threshold changes or new algorithm admission."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Policy audit: {checkedMethods} method results, {conflicts.Count} conflicts, {numericalChecks} independent ratios; {output}");
    }

    private static async Task<List<string>> ValidatePolicyAuditWindow(AdvancedModalResult scan, string key, string output)
    {
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error; PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var images = new List<string>(); SinglePolicyAuditWindow? window = null;
        try
        {
            var model = new SinglePolicyAuditModel(scan, key); window = new(model); PrepareOffscreen(window); window.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await window.Loading;
            Require(model.Rows.Count > 1 && model.Detail.Contains("上一阶"), "Comparison did not load");
            var originalReview = scan.CandidateReview; var selected = scan.Selected;
            foreach (var (width, height, name) in new[] { (1100, 800, "wide"), (900, 680, "compact"), (760, 600, "small") })
            {
                var file = Path.Combine(output, name + ".png"); await RenderVersionWindow(window, file, width, height); images.Add(file);
                var grid = (DataGrid)window.FindName("EvidenceGrid"); Require(grid.ActualHeight > 100, "Evidence rows clipped");
                Require(grid.Columns.Sum(c => c.ActualWidth) <= grid.ActualWidth + 2, "Comparison columns overflow");
            }
            ((DataGrid)window.FindName("EvidenceGrid")).SelectedItem = model.Rows[1];
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Require(ReferenceEquals(model.Selected, model.Rows[1]), "Row selection not linked");
            Require(ReferenceEquals(originalReview, scan.CandidateReview) && ReferenceEquals(selected, scan.Selected), "Inspection modified result");
            var cancelModel = new SinglePolicyAuditModel(scan, key); await cancelModel.LoadAsync(new CancellationToken(true)); Require(cancelModel.Rows.Count == 0, "Cancellation published rows");
            var legacy = new SinglePolicyAuditModel(new(scan.Input, scan.Options, scan.Orders), key); await legacy.LoadAsync(); Require(legacy.Status.Contains("重新评估"), "Legacy evidence invented");
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "ui-checks.json"), JsonSerializer.Serialize(new { BindingErrors = errors.Messages, ReadOnly = true, LinkedSelection = true, Cancellation = true, Legacy = true }));
        }
        finally { window?.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        return images;
    }
}
