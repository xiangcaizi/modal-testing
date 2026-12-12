using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Classical real-conjugate VF with equal frequency weights. Candidate generation, not automatic physical validation.</summary>
public static class VectorFittingIdentifier
{
    private const int Updates = 8;
    public static AdvancedModalResult Scan(FrequencyResponse input, ModalScanOptions options,
        CancellationToken token = default, IProgress<int>? progress = null)
    {
        if (options.Method != ModalIdentificationMethod.VectorFitting) throw new ArgumentException("请选择 VF 识别方法。");
        token.ThrowIfCancellationRequested();
        var band = AdvancedModalResult.SelectBand(input, options);
        var weights = Enumerable.Repeat(1d, band.Length).ToArray();
        var scans = new List<ModalOrderResult>(); ModalPole[] previous = [];
        for (var order = options.MinimumOrder; order <= options.MaximumOrder; order += 2)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var poles = Enumerable.Range(0, order / 2).Select(i =>
                {
                    var f = (options.MinimumHz + (i + .5) * (options.MaximumHz - options.MinimumHz) / (order / 2)) / options.MaximumHz;
                    return new Complex(-.01 * f, f);
                }).ToArray();
                var bestError = double.PositiveInfinity; Complex[]? best = null;
                var bestIteration = 0; var bestRank = 0; var residueRank = 0; var flippedCount = 0;
                for (var iteration = 0; iteration <= Updates; iteration++)
                {
                    token.ThrowIfCancellationRequested(); var rank = 0;
                    if (iteration > 0)
                    {
                        var sigma = FitRelocation(band, poles, options.MaximumHz, weights, token);
                        rank = sigma.Rank;
                        var relocated = Relocate(poles, sigma.Denominator);
                        poles = relocated.Poles; flippedCount += relocated.Flipped;
                    }
                    var fit = FitResidues(band, poles, options.MaximumHz, weights, token);
                    // Compare rational FRF residuals. Always relocate the latest iterate, not the retained minimum.
                    if (fit.Error < bestError)
                    {
                        bestError = fit.Error; best = poles.ToArray(); bestIteration = iteration;
                        bestRank = rank; residueRank = fit.Rank;
                    }
                }
                var candidates = best!.Where(p => p.Imaginary > 0)
                    .Select(p => (F: p.Magnitude * options.MaximumHz, Z: -p.Real / p.Magnitude))
                    .Where(p => double.IsFinite(p.F) && p.F > options.MinimumHz && p.F < options.MaximumHz && options.EffectiveDampingRange.Contains(p.Z))
                    .OrderBy(p => p.F).ToList();
                previous = AdvancedModalIdentifier.Match(order, candidates, previous, options);
                // EffectiveRank belongs to the LSCF denominator system; VF has its own explicit ranks.
                scans.Add(new(order, 0, order - 2 * candidates.Count, null, previous)
                { VectorFitting = new(Updates, bestIteration, bestRank, residueRank, bestError, flippedCount) });
            }
            catch (Exception e) when (e is ArgumentException or ArithmeticException or MathNet.Numerics.NonConvergenceException)
            {
                var failure = e.Message.Length > 500 ? e.Message[..500] : e.Message;
                scans.Add(new(order, 0, 0, failure, [])); previous = [];
            }
            progress?.Report(order);
        }
        token.ThrowIfCancellationRequested();
        if (scans.All(s => s.Failure is not null)) throw new ArgumentException("全部 VF 阶次计算失败：" + scans[0].Failure);
        return new(input, options, scans);
    }
    private static (double[] Denominator, int Rank) FitRelocation(IReadOnlyList<FrfSample> band, Complex[] poles, double frequencyScale,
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
    private static (Complex[] Poles, int Flipped) Relocate(Complex[] poles, double[] denominator)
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
    private static (double[] Coefficients, int Rank, double Error) FitResidues(IReadOnlyList<FrfSample> band, Complex[] poles,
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
    private static Matrix<Complex> Basis(IReadOnlyList<FrfSample> band, Complex[] poles, double frequencyScale)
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
}
