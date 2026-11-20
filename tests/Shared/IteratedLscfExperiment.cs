using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

public sealed record IteratedStep(int Iteration, int EffectiveRank, int NumeratorRank, double? Objective,
    double MinimumWeight, int FlooredPoints, double? MinimumRelativeDenominator, bool BestSoFar, string? Failure);
public sealed record IteratedOrderTrace(int Order, int SelectedIteration, IReadOnlyList<IteratedStep> Steps, string StopReason);
public sealed record IteratedFit(double[]? Coefficients, int Rank, IteratedOrderTrace Trace);
public sealed record IteratedScan(AdvancedModalResult? Result, IReadOnlyList<IteratedOrderTrace> Trace, string? Failure);

/// <summary>Research-only, guarded SK-like iteration. Neither maximum likelihood nor stabilized Arnoldi SK.
/// Best iterate uses only the training rational FRF objective; it cannot guarantee correct physical poles.</summary>
public static class IteratedLscfExperiment
{
    public const string Algorithm = "research-siso-h1-sigma-sk-best-frf-v1";
    public const int Updates = 6;
    public const double DenominatorFloor = 1e-6;
    public const double SingularDenominator = 1e-12;

    public static IteratedScan Scan(FrequencyResponse input, ModalScanOptions options, IReadOnlyList<double> noiseWeights,
        CancellationToken token = default, IProgress<int>? progress = null, int updates = Updates)
    {
        var band = AdvancedModalResult.SelectBand(input, options);
        var weights = Normalize(noiseWeights, band.Length);
        if (updates is < 0 or > Updates) throw new ArgumentException("Research iteration count outside fixed limit.");
        var dt = .45 / options.MaximumHz;
        var scans = new List<ModalOrderResult>(); var trace = new List<IteratedOrderTrace>(); ModalPole[] previous = [];
        for (var order = options.MinimumOrder; order <= options.MaximumOrder; order += 2)
        {
            token.ThrowIfCancellationRequested();
            var fit = Fit(band, order, dt, weights, token, updates);
            trace.Add(fit.Trace);
            try
            {
                if (fit.Coefficients is not { } coefficients) throw new ArgumentException(fit.Trace.StopReason);
                var companion = Matrix<double>.Build.Dense(order, order);
                for (var j = 0; j < order; j++) companion[0, j] = -coefficients[order - 1 - j];
                for (var j = 1; j < order; j++) companion[j, j - 1] = 1;
                var candidates = new List<(double F, double Z)>();
                foreach (var root in companion.Evd().EigenValues)
                {
                    if (root.Imaginary <= 1e-9 || root.Magnitude == 0) continue;
                    var pole = Complex.Log(root) / dt; var f = pole.Magnitude / (2 * Math.PI); var damping = -pole.Real / pole.Magnitude;
                    if (double.IsFinite(f) && f > options.MinimumHz && f < options.MaximumHz && damping > 0 && damping < .2)
                        candidates.Add((f, damping));
                }
                candidates.Sort((a, b) => a.F.CompareTo(b.F));
                previous = Match(order, candidates, previous, options);
                scans.Add(new(order, fit.Rank, order - 2 * candidates.Count, null, previous));
            }
            catch (Exception e) when (IsNumerical(e))
            { scans.Add(new(order, 0, 0, Short(e), [])); previous = []; }
            progress?.Report(order);
        }
        token.ThrowIfCancellationRequested();
        return scans.All(s => s.Failure is not null) ? new(null, trace, "All research orders failed.") : new(new(input, options, scans), trace, null);
    }

    public static IteratedFit Fit(IReadOnlyList<FrfSample> band, int order, double dt, IReadOnlyList<double> noiseWeights,
        CancellationToken token = default, int updates = Updates)
    {
        var fixedWeights = Normalize(noiseWeights, band.Count);
        if (updates is < 0 or > Updates) throw new ArgumentException("Research iteration count outside fixed limit.");
        var weights = fixedWeights; var steps = new List<IteratedStep>();
        double[]? best = null; var bestError = double.PositiveInfinity; var bestRank = 0; var bestIteration = -1; var floored = 0;
        var stop = "Fixed update budget completed.";
        for (var iteration = 0; iteration <= updates; iteration++)
        {
            token.ThrowIfCancellationRequested();
            var rank = 0;
            try
            {
                var fit = WeightedLscfExperiment.FitDenominator(band, order, dt, weights, token); rank = fit.Rank;
                var score = Objective(band, fit.Coefficients, dt, fixedWeights, token);
                var better = score.Error < bestError;
                if (better) { best = fit.Coefficients; bestRank = rank; bestError = score.Error; bestIteration = iteration; }
                steps.Add(new(iteration, rank, score.Rank, score.Error, weights.Min(), floored, score.MinimumDenominator, better, null));
                // Advance from the latest iterate, even if worse; select the best training objective only after the fixed run.
                // Do not use truth, pole count, quality recommendations or the independent record to choose an iterate.
                if (iteration < updates)
                    (weights, floored) = Reweight(fixedWeights, Denominator(band, fit.Coefficients, dt).Select(z => z.Magnitude).ToArray());
            }
            catch (Exception e) when (IsNumerical(e))
            {
                stop = Short(e);
                steps.Add(new(iteration, rank, 0, null, weights.Min(), floored, null, false, stop));
                break; // Preserve the last best model, but report the numerical stop, never call it convergence.
            }
        }
        token.ThrowIfCancellationRequested();
        return new(best, bestRank, new(order, bestIteration, steps, stop));
    }

    public static (double[] Weights, int Floored) Reweight(IReadOnlyList<double> noiseWeights, IReadOnlyList<double> denominatorMagnitude)
    {
        var weights = Normalize(noiseWeights, denominatorMagnitude.Count);
        if (denominatorMagnitude.Any(v => !double.IsFinite(v) || v < 0) || denominatorMagnitude.Max() <= 0)
            throw new ArgumentException("Invalid denominator magnitude.");
        var maximum = denominatorMagnitude.Max(); var relative = denominatorMagnitude.Select(d => d / maximum).ToArray();
        return (Normalize(weights.Select((w, k) => w / Math.Max(relative[k], DenominatorFloor)).ToArray(), weights.Length),
            relative.Count(d => d < DenominatorFloor));
    }

    /// <summary>Conditional real-numerator least squares in the ORIGINAL noise-weighted FRF objective.
    /// The denominator is fixed. No denominator floor is inserted into the scored transfer function.</summary>
    public static (double Error, int Rank, double MinimumDenominator) Objective(IReadOnlyList<FrfSample> band,
        IReadOnlyList<double> coefficients, double dt, IReadOnlyList<double> noiseWeights, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var weights = Normalize(noiseWeights, band.Count); var denominator = Denominator(band, coefficients, dt);
        var minimum = denominator.Min(d => d.Magnitude);
        if (minimum <= SingularDenominator) throw new ArgumentException("Near-zero denominator in original FRF objective.");
        var n = band.Count; var p = coefficients.Count;
        var scale = band.Max(s => s.Magnitude);
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentException("Invalid frequency response scale.");
        var basisScale = denominator.Select((d, k) => weights[k] / d.Magnitude).Max();
        var design = Matrix<double>.Build.Dense(2 * n, p + 1); var rhs = Vector<double>.Build.Dense(2 * n);
        for (var k = 0; k < n; k++)
        {
            var z = Complex.FromPolarCoordinates(1, 2 * Math.PI * band[k].FrequencyHz * dt);
            var value = weights[k] / denominator[k] / basisScale;
            for (var j = 0; j <= p; j++) { design[k, j] = value.Real; design[k + n, j] = value.Imaginary; value *= z; }
            var h = band[k].Value / scale * weights[k]; rhs[k] = h.Real; rhs[k + n] = h.Imaginary;
        }
        var qr = design.QR(QRMethod.Thin); var svd = qr.R.Svd(true); var y = qr.Q.TransposeThisAndMultiply(rhs);
        var rank = svd.S.Count(s => s > svd.S[0] * 1e-10 && s > 1e-14);
        if (rank == 0) throw new ArgumentException("Degenerate conditional numerator.");
        var solution = Vector<double>.Build.Dense(p + 1);
        for (var j = 0; j < rank; j++) solution += svd.VT.Row(j) * (svd.U.Column(j).DotProduct(y) / svd.S[j]);
        var error = (design * solution - rhs).L2Norm() / rhs.L2Norm();
        if (!double.IsFinite(error)) throw new ArithmeticException("Nonfinite rational objective.");
        token.ThrowIfCancellationRequested(); return (error, rank, minimum);
    }

    private static Complex[] Denominator(IReadOnlyList<FrfSample> band, IReadOnlyList<double> coefficients, double dt)
    {
        if (coefficients.Count is < 2 or > 32 || coefficients.Any(c => !double.IsFinite(c)) || !double.IsFinite(dt) || dt <= 0)
            throw new ArgumentException("Invalid rational denominator.");
        var scale = Math.Max(1, coefficients.Max(Math.Abs));
        var values = band.Select(s =>
        {
            var z = Complex.FromPolarCoordinates(1, 2 * Math.PI * s.FrequencyHz * dt); var value = new Complex(1 / scale, 0);
            for (var j = coefficients.Count - 1; j >= 0; j--) value = value * z + coefficients[j] / scale;
            return value;
        }).ToArray();
        var maximum = values.Max(v => v.Magnitude);
        if (!double.IsFinite(maximum) || maximum <= 0) throw new ArgumentException("Degenerate denominator on selected band.");
        return values.Select(v => v / maximum).ToArray();
    }
    private static double[] Normalize(IReadOnlyList<double> values, int count)
    {
        if (values is null || values.Count != count || count == 0 || values.Any(w => !double.IsFinite(w) || w <= 0))
            throw new ArgumentException("Research weights must be positive, finite and cover every selected frequency.");
        var maximum = values.Max(); var result = values.Select(v => v / maximum).ToArray();
        if (result.Any(v => v == 0)) throw new ArgumentException("Research weight ratio underflow.");
        return result;
    }
    private static bool IsNumerical(Exception e) => e is ArgumentException or MathNet.Numerics.NonConvergenceException or ArithmeticException;
    private static string Short(Exception e) => e.Message.Length <= 500 ? e.Message : e.Message[..500];

    // Identical filtering/matching conventions to the frozen weighted experiment and production baseline.
    private static ModalPole[] Match(int order, List<(double F, double Z)> values, ModalPole[] previous, ModalScanOptions options)
    {
        var edges = values.SelectMany((v, i) => previous.Select(p => new
        { I = i, P = p, Df = Math.Abs(v.F - p.FrequencyHz) / p.FrequencyHz, Dz = Math.Abs(v.Z - p.DampingRatio) / p.DampingRatio }))
            .Where(e => e.Df <= options.FrequencyTolerance).OrderBy(e => e.Df).ThenBy(e => e.Dz).ThenBy(e => e.I).ToArray();
        var result = values.Select((v, i) => new ModalPole(order, i, v.F, v.Z, PoleStability.New, 0, null, null, null)).ToArray();
        var used = new HashSet<int>(); var assigned = new HashSet<int>();
        foreach (var e in edges)
        {
            if (used.Contains(e.P.Index) || assigned.Contains(e.I)) continue;
            used.Add(e.P.Index); assigned.Add(e.I); var stable = e.Dz <= options.DampingTolerance;
            result[e.I] = result[e.I] with { PreviousIndex = e.P.Index, FrequencyChange = e.Df, DampingChange = e.Dz,
                Stability = stable ? PoleStability.FrequencyAndDamping : PoleStability.Frequency, Consecutive = stable ? e.P.Consecutive + 1 : 0 };
        }
        return result;
    }
}
