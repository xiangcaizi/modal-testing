using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

public sealed record VectorFitStep(int Iteration, int RelocationRank, int ResidueRank, double Error, int FlippedPoles,
    int RealPoles, double[] Real, double[] Imaginary, double[] ResidueCoefficients);
public sealed record VectorFitOrder(int Order, int BestIteration, VectorFitStep[] Steps, string? Failure);
public sealed record VectorFitScan(AdvancedModalResult Result, VectorFitOrder[] Trace);

/// <summary>Research-only classical VF, constant asymptote, fixed H1 weights. Not relaxed VF, ML or PolyMAX.</summary>
public static class VectorFitExperiment
{
    public const string Algorithm = "research-classical-vf-h1-fixed-eight-v1";
    public const int Updates = 8;
    public static VectorFitScan Scan(FrequencyResponse input, ModalScanOptions options, IReadOnlyList<double> rowWeights,
        CancellationToken token = default)
    {
        var band = AdvancedModalResult.SelectBand(input, options); var weights = Normalize(rowWeights, band.Length);
        var scans = new List<ModalOrderResult>(); var traces = new List<VectorFitOrder>(); ModalPole[] previous = [];
        for (var order = options.MinimumOrder; order <= options.MaximumOrder; order += 2)
        {
            token.ThrowIfCancellationRequested(); var steps = new List<VectorFitStep>(); var bestIteration = -1;
            try
            {
                var poles = Enumerable.Range(0, order / 2).Select(i =>
                {
                    var f = (options.MinimumHz + (i + .5) * (options.MaximumHz - options.MinimumHz) / (order / 2)) / options.MaximumHz;
                    return new Complex(-.01 * f, f);
                }).ToArray();
                var bestError = double.PositiveInfinity; Complex[]? best = null;
                for (var iteration = 0; iteration <= Updates; iteration++)
                {
                    token.ThrowIfCancellationRequested(); var rank = 0; var flipped = 0;
                    if (iteration > 0)
                    {
                        var sigma = FitRelocation(band, poles, options.MaximumHz, weights, token);
                        rank = sigma.Rank; (poles, flipped) = Relocate(poles, sigma.Denominator);
                    }
                    var fit = FitResidues(band, poles, options.MaximumHz, weights, token);
                    steps.Add(new(iteration, rank, fit.Rank, fit.Error, flipped, poles.Count(p => p.Imaginary == 0),
                        poles.Select(p => p.Real).ToArray(), poles.Select(p => p.Imaginary).ToArray(), fit.Coefficients));
                    // The next iteration always uses the latest poles, not the retained minimum.
                    // Neither truth, independent records nor downstream recommendation enters this decision.
                    if (fit.Error < bestError) { bestError = fit.Error; best = poles.ToArray(); bestIteration = iteration; }
                }
                var candidates = best!.Where(p => p.Imaginary > 0).Select(p => (F: p.Magnitude * options.MaximumHz, Z: -p.Real / p.Magnitude))
                    .Where(p => double.IsFinite(p.F) && p.F > options.MinimumHz && p.F < options.MaximumHz && p.Z > 0 && p.Z < .2).OrderBy(p => p.F).ToList();
                previous = Match(order, candidates, previous, options);
                // This common container has no VF rank definition. Zero is an unused placeholder;
                // the actual relocation/residue system sizes and ranks are recorded in Trace.
                scans.Add(new(order, 0, order - 2 * candidates.Count, null, previous));
                traces.Add(new(order, bestIteration, steps.ToArray(), null));
            }
            catch (Exception e) when (e is ArgumentException or ArithmeticException or MathNet.Numerics.NonConvergenceException)
            {
                var failure = e.Message.Length > 500 ? e.Message[..500] : e.Message;
                // Do not silently call the last successful iterate a successful order.
                scans.Add(new(order, 0, 0, failure, [])); traces.Add(new(order, bestIteration, steps.ToArray(), failure)); previous = [];
            }
        }
        token.ThrowIfCancellationRequested(); return new(new(input, options, scans), traces.ToArray());
    }
    public static (double[] Denominator, int Rank) FitRelocation(IReadOnlyList<FrfSample> band, Complex[] poles, double frequencyScale,
        IReadOnlyList<double> rowWeights, CancellationToken token = default)
    {
        var weights = Normalize(rowWeights, band.Count); var basis = Basis(band, poles, frequencyScale); var n = band.Count; var count = basis.ColumnCount;
        var scale = band.Max(s => s.Magnitude); if (!(scale > 0)) throw new ArgumentException("Zero response.");
        var a = Matrix<double>.Build.Dense(2 * n, 2 * count + 1); var y = Vector<double>.Build.Dense(2 * n);
        for (var k = 0; k < n; k++)
        {
            var h = band[k].Value / scale; y[k] = h.Real * weights[k]; y[k + n] = h.Imaginary * weights[k]; a[k, count] = weights[k];
            for (var j = 0; j < count; j++)
            {
                var b = basis[k, j]; var product = -h * b;
                a[k, j] = b.Real * weights[k]; a[k + n, j] = b.Imaginary * weights[k];
                a[k, count + 1 + j] = product.Real * weights[k]; a[k + n, count + 1 + j] = product.Imaginary * weights[k];
            }
        }
        var solved = Solve(a, y, token); return (solved.Coefficients.Skip(count + 1).ToArray(), solved.Rank);
    }
    public static (Complex[] Poles, int Flipped) Relocate(Complex[] poles, double[] denominator)
    {
        var count = poles.Sum(p => p.Imaginary == 0 ? 1 : 2);
        if (denominator.Length != count || denominator.Any(v => !double.IsFinite(v))) throw new ArgumentException("Invalid sigma residues.");
        var a = Matrix<double>.Build.Dense(count, count); var b = Vector<double>.Build.Dense(count); var index = 0;
        foreach (var p in poles)
        {
            a[index, index] = p.Real;
            if (p.Imaginary == 0) { b[index++] = 1; continue; }
            a[index, index + 1] = p.Imaginary; a[index + 1, index] = -p.Imaginary; a[index + 1, index + 1] = p.Real;
            b[index] = 2; index += 2;
        }
        // sigma = 1 + c^T(sI-A)^(-1)b; zeros are eigenvalues of A-b*c^T.
        var roots = (a - b.OuterProduct(Vector<double>.Build.DenseOfArray(denominator))).Evd().EigenValues.ToArray();
        if (roots.Any(p => !double.IsFinite(p.Real) || !double.IsFinite(p.Imaginary))) throw new ArithmeticException("Nonfinite relocated pole.");
        var selected = roots.Where(p => p.Imaginary >= 0).Select(p => new Complex(-Math.Abs(p.Real), p.Imaginary)).OrderBy(p => p.Imaginary).ThenBy(p => p.Real).ToArray();
        if (selected.Sum(p => p.Imaginary == 0 ? 1 : 2) != count) throw new ArithmeticException("Conjugate pole count changed.");
        return (selected, roots.Count(p => p.Real > 0));
    }
    public static (double[] Coefficients, int Rank, double Error) FitResidues(IReadOnlyList<FrfSample> band, Complex[] poles,
        double frequencyScale, IReadOnlyList<double> rowWeights, CancellationToken token = default)
    {
        var weights = Normalize(rowWeights, band.Count); var basis = Basis(band, poles, frequencyScale); var n = band.Count;
        var scale = band.Max(s => s.Magnitude); if (!(scale > 0)) throw new ArgumentException("Zero response.");
        var a = Matrix<double>.Build.Dense(2 * n, basis.ColumnCount + 1); var y = Vector<double>.Build.Dense(2 * n);
        for (var k = 0; k < n; k++)
        {
            y[k] = band[k].Value.Real / scale * weights[k]; y[k + n] = band[k].Value.Imaginary / scale * weights[k];
            for (var j = 0; j < basis.ColumnCount; j++) { a[k, j] = basis[k, j].Real * weights[k]; a[k + n, j] = basis[k, j].Imaginary * weights[k]; }
            a[k, basis.ColumnCount] = weights[k];
        }
        var solved = Solve(a, y, token); var error = (a * Vector<double>.Build.DenseOfArray(solved.Coefficients) - y).L2Norm() / y.L2Norm();
        if (!double.IsFinite(error)) throw new ArithmeticException("Nonfinite rational fit score.");
        return (solved.Coefficients, solved.Rank, error);
    }
    public static Matrix<Complex> Basis(IReadOnlyList<FrfSample> band, Complex[] poles, double frequencyScale)
    {
        if (!double.IsFinite(frequencyScale) || frequencyScale <= 0 || poles.Length == 0 || poles.Any(p => !double.IsFinite(p.Real) || !double.IsFinite(p.Imaginary) || p.Imaginary < 0))
            throw new ArgumentException("Invalid VF normalization or poles.");
        var basis = Matrix<Complex>.Build.Dense(band.Count, poles.Sum(p => p.Imaginary == 0 ? 1 : 2));
        for (var k = 0; k < band.Count; k++)
        {
            var s = new Complex(0, band[k].FrequencyHz / frequencyScale); var j = 0;
            foreach (var p in poles)
            {
                if (p.Imaginary == 0) basis[k, j++] = 1 / (s - p);
                else { var first = 1 / (s - p); var second = 1 / (s - Complex.Conjugate(p)); basis[k, j++] = first + second; basis[k, j++] = Complex.ImaginaryOne * (first - second); }
            }
        }
        return basis;
    }
    private static (double[] Coefficients, int Rank) Solve(Matrix<double> a, Vector<double> y, CancellationToken token)
    {
        a = a.Clone();
        token.ThrowIfCancellationRequested(); var norms = Enumerable.Range(0, a.ColumnCount).Select(j => a.Column(j).L2Norm()).ToArray();
        if (norms.Any(n => !double.IsFinite(n) || n <= 0)) throw new ArgumentException("Degenerate VF column.");
        for (var j = 0; j < a.ColumnCount; j++) a.SetColumn(j, a.Column(j) / norms[j]);
        var qr = a.QR(QRMethod.Thin); var yq = qr.Q.TransposeThisAndMultiply(y); var svd = qr.R.Svd(true);
        var rank = svd.S.Count(s => s > svd.S[0] * 1e-10 && s > 1e-14);
        if (rank == 0) throw new ArgumentException("Zero-rank VF system.");
        var solution = Vector<double>.Build.Dense(a.ColumnCount);
        for (var j = 0; j < rank; j++) solution += svd.VT.Row(j) * (svd.U.Column(j).DotProduct(yq) / svd.S[j]);
        token.ThrowIfCancellationRequested(); return (solution.Select((v, j) => v / norms[j]).ToArray(), rank);
    }
    private static double[] Normalize(IReadOnlyList<double> values, int count)
    {
        if (values.Count != count || count == 0 || values.Any(v => !double.IsFinite(v) || v <= 0)) throw new ArgumentException("Weights must cover every frequency and be finite positive.");
        var max = values.Max(); var result = values.Select(w => w / max).ToArray();
        if (result.Any(w => w == 0)) throw new ArgumentException("Weight normalization underflow."); return result;
    }
    private static ModalPole[] Match(int order, List<(double F, double Z)> values, ModalPole[] previous, ModalScanOptions options)
    {
        var edges = values.SelectMany((v, i) => previous.Select(p => new { I = i, P = p, Df = Math.Abs(v.F - p.FrequencyHz) / p.FrequencyHz, Dz = Math.Abs(v.Z - p.DampingRatio) / p.DampingRatio }))
            .Where(e => e.Df <= options.FrequencyTolerance).OrderBy(e => e.Df).ThenBy(e => e.Dz).ThenBy(e => e.I).ToArray();
        var result = values.Select((v, i) => new ModalPole(order, i, v.F, v.Z, PoleStability.New, 0, null, null, null)).ToArray();
        var used = new HashSet<int>(); var assigned = new HashSet<int>();
        foreach (var e in edges)
        {
            if (used.Contains(e.P.Index) || assigned.Contains(e.I)) continue;
            used.Add(e.P.Index); assigned.Add(e.I);
            var stable = e.Dz <= options.DampingTolerance;
            result[e.I] = result[e.I] with { PreviousIndex = e.P.Index, FrequencyChange = e.Df, DampingChange = e.Dz,
                Stability = stable ? PoleStability.FrequencyAndDamping : PoleStability.Frequency, Consecutive = stable ? e.P.Consecutive + 1 : 0 };
        }
        return result;
    }
}
