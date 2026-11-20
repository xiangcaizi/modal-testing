using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public sealed record ScanWeightEvidence(string Algorithm, string? Unavailable, double[]? RowWeights,
    double? StandardDeviationFloor, int ClampedPoints, double? EffectiveAverages);

/// <summary>
/// Development-only weighted equation-error LSCF. Numerator elimination, root filtering and matching
/// follow AdvancedModalIdentifier at e01bbfb. No production assembly or project archive uses this class.
/// A fixed inverse-standard-deviation row weight is NOT a maximum-likelihood/GTLS estimator.
/// </summary>
public static class WeightedLscfExperiment
{
    public const string Algorithm = "research-siso-h1-sigma-equation-error-v1";

    public static ScanWeightEvidence Weights(AdvancedModalResult baseline, SignalTransferInput? input)
    {
        var profile = SharedCandidateReview.CreateNoiseProfiles(new ModalRefinementInput(baseline, input))[0];
        if (profile.Reason.Length > 0) return new(Algorithm, profile.Reason, null, profile.Floor, profile.ClampedPoints, profile.EffectiveAverages);
        if (profile.Values is null || profile.Values.Any(v => v is null || !double.IsFinite(v.Value) || v <= 0))
            return new(Algorithm, "扫描范围存在不可用噪声方差；不删除频点或补造权重。", null, profile.Floor, profile.ClampedPoints, profile.EffectiveAverages);
        var minimum = profile.Values.Min(v => v!.Value);
        return new(Algorithm, null, profile.Values.Select(v => minimum / v!.Value).ToArray(), profile.Floor, profile.ClampedPoints, profile.EffectiveAverages);
    }

    public static AdvancedModalResult Scan(FrequencyResponse input, ModalScanOptions options, IReadOnlyList<double> rowWeights,
        CancellationToken token = default, IProgress<int>? progress = null)
    {
        var band = AdvancedModalResult.SelectBand(input, options);
        var weights = Normalize(rowWeights, band.Length); var dt = .45 / options.MaximumHz;
        var scans = new List<ModalOrderResult>(); ModalPole[] previous = [];
        for (var order = options.MinimumOrder; order <= options.MaximumOrder; order += 2)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var (coefficients, rank) = FitDenominator(band, order, dt, weights, token);
                var companion = Matrix<double>.Build.Dense(order, order);
                for (var j = 0; j < order; j++) companion[0, j] = -coefficients[order - 1 - j];
                for (var j = 1; j < order; j++) companion[j, j - 1] = 1;
                var roots = companion.Evd().EigenValues; var candidates = new List<(double F, double Z)>();
                foreach (var root in roots)
                {
                    if (root.Imaginary <= 1e-9 || root.Magnitude == 0) continue;
                    var pole = Complex.Log(root) / dt; var f = pole.Magnitude / (2 * Math.PI); var damping = -pole.Real / pole.Magnitude;
                    if (double.IsFinite(f) && f > options.MinimumHz && f < options.MaximumHz && damping > 0 && damping < .2)
                        candidates.Add((f, damping));
                }
                candidates.Sort((x, y) => x.F.CompareTo(y.F));
                previous = Match(order, candidates, previous, options);
                scans.Add(new(order, rank, order - 2 * candidates.Count, null, previous));
            }
            catch (Exception e) when (e is ArgumentException or MathNet.Numerics.NonConvergenceException or ArithmeticException)
            { scans.Add(new(order, 0, 0, e.Message.Length > 500 ? e.Message[..500] : e.Message, [])); previous = []; }
            progress?.Report(order);
        }
        token.ThrowIfCancellationRequested();
        if (scans.All(s => s.Failure is not null)) throw new ArgumentException("全部研究扫描阶次失败：" + scans[0].Failure);
        return new(input, options, scans);
    }

    public static (double[] Coefficients, int Rank) FitDenominator(IReadOnlyList<FrfSample> band, int order, double dt,
        IReadOnlyList<double> rowWeights, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (order < 2 || order > 32 || band.Count < 2 * (order + 1) || !double.IsFinite(dt) || dt <= 0)
            throw new ArgumentException("Invalid research model size or mapping.");
        var weights = Normalize(rowWeights, band.Count); var n = band.Count;
        var basis = Matrix<double>.Build.Dense(2 * n, order + 1);
        for (var k = 0; k < n; k++)
        {
            var z = Complex.FromPolarCoordinates(1, 2 * Math.PI * band[k].FrequencyHz * dt); var power = Complex.One;
            for (var r = 0; r <= order; r++)
            { basis[k, r] = power.Real * weights[k]; basis[k + n, r] = power.Imaginary * weights[k]; power *= z; }
        }
        // Weight BOTH numerator and H*denominator BEFORE elimination. Weighting an already projected
        // unweighted residual would solve a different problem.
        var qr = basis.QR(QRMethod.Thin);
        if (Enumerable.Range(0, order + 1).Any(i => Math.Abs(qr.R[i, i]) < 1e-10 * Math.Sqrt(weights.Sum(w => w * w))))
            throw new ArgumentException("研究加权基函数退化。");
        var scale = band.Max(s => s.Magnitude); var products = Matrix<double>.Build.Dense(2 * n, order + 1);
        for (var k = 0; k < n; k++)
        {
            var h = band[k].Value / scale;
            for (var r = 0; r <= order; r++)
            {
                var hz = h * new Complex(basis[k, r], basis[k + n, r]);
                products[k, r] = hz.Real; products[k + n, r] = hz.Imaginary;
            }
        }
        var projected = products - basis * qr.Solve(products);
        projected -= basis * qr.Solve(projected);
        token.ThrowIfCancellationRequested();
        var a = projected.SubMatrix(0, projected.RowCount, 0, order); var rhs = -projected.Column(order);
        var solveQr = a.QR(QRMethod.Thin); var reducedY = solveQr.Q.TransposeThisAndMultiply(rhs);
        var svd = solveQr.R.Svd(true); var rank = svd.S.Count(s => s > svd.S[0] * 1e-10 && s > 1e-14);
        if (rank == 0) throw new ArgumentException("研究加权矩阵退化。");
        var solution = Vector<double>.Build.Dense(order);
        for (var j = 0; j < rank; j++) solution += svd.VT.Row(j) * (svd.U.Column(j).DotProduct(reducedY) / svd.S[j]);
        token.ThrowIfCancellationRequested(); return (solution.ToArray(), rank);
    }

    private static double[] Normalize(IReadOnlyList<double> values, int count)
    {
        if (values is null || values.Count != count || values.Count == 0 || values.Any(w => !double.IsFinite(w) || w <= 0))
            throw new ArgumentException("Research weights must be positive, finite and cover every selected frequency.");
        var maximum = values.Max(); var result = values.Select(w => w / maximum).ToArray();
        if (result.Any(w => w == 0)) throw new ArgumentException("Research weight ratio underflow.");
        return result;
    }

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
