using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>
/// Real-coefficient right matrix-fraction pLSCF: H(z) A(z) = B(z), A_p = I.
/// Numerators are eliminated by orthogonal projection, avoiding normal-equation squaring.
/// See Peeters et al., Shock and Vibration 11 (2004), doi:10.1155/2004/523692, §§2.1–2.4.
/// </summary>
public static class PolyreferenceModalIdentifier
{
    public static Task<PolyreferenceModalResult> ScanAsync(FrfMatrixInput input, PolyreferenceScanOptions options,
        CancellationToken token = default, IProgress<int>? progress = null) => Task.Run(() => Scan(input, options, token, progress), token);

    public static PolyreferenceModalResult Scan(FrfMatrixInput input, PolyreferenceScanOptions options,
        CancellationToken token = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(options); options.Validate(input); token.ThrowIfCancellationRequested();
        var n = input.Frequencies.Count; var outputs = input.Layout.Rows.Count; var references = input.Layout.Columns.Count;
        var scale = input.Values.SelectMany(v => v).Max(z => z.Magnitude);
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentException("全零或非有限频响无法识别。");
        // One common scale preserves reference geometry and the SI-weighted objective.
        var referenceMatrix = Matrix<Complex>.Build.Dense(n * outputs, references,
            (i, j) => input.Values[(i / n) * references + j][i % n] / scale);
        var singular = referenceMatrix.Svd(false).S;
        var ratio = singular[^1].Magnitude / singular[0].Magnitude;
        if (!double.IsFinite(ratio) || ratio <= 1e-10)
            throw new ArgumentException("参考信息不足：频响参考列线性相关或有零参考。请减少重复参考或补充独立激励数据。");
        token.ThrowIfCancellationRequested();
        var dt = .45 / input.MaximumHz; var orders = new List<PolyreferenceOrderResult>();
        IReadOnlyList<PolyreferencePole> previous = [];
        for (var degree = options.MinimumDegree; degree <= options.MaximumDegree; degree += 2)
        {
            token.ThrowIfCancellationRequested(); var dimension = degree * references;
            try
            {
                var basis = Matrix<double>.Build.Dense(2 * n, degree + 1);
                for (var k = 0; k < n; k++)
                {
                    var z = Complex.FromPolarCoordinates(1, 2 * Math.PI * input.Frequencies[k] * dt); var power = Complex.One;
                    for (var r = 0; r <= degree; r++) { basis[k, r] = power.Real; basis[k + n, r] = power.Imaginary; power *= z; }
                }
                var qr = basis.QR(QRMethod.Thin);
                var basisSingular = qr.R.Svd(false).S;
                if (basisSingular[^1] <= basisSingular[0] * 1e-12)
                    throw new ArgumentException("频段过窄或多项式次数过高，基函数退化；降低次数或扩大频段。");
                var columns = (degree + 1) * references;
                var reduced = Matrix<double>.Build.Dense(outputs * columns, columns);
                for (var output = 0; output < outputs; output++)
                {
                    token.ThrowIfCancellationRequested();
                    var products = Matrix<double>.Build.Dense(2 * n, columns);
                    for (var k = 0; k < n; k++) for (var r = 0; r <= degree; r++) for (var j = 0; j < references; j++)
                    {
                        var value = input.Values[output * references + j][k] / scale * new Complex(basis[k, r], basis[k + n, r]);
                        products[k, r * references + j] = value.Real; products[k + n, r * references + j] = value.Imaginary;
                    }
                    var projected = products - basis * qr.Solve(products);
                    projected -= basis * qr.Solve(projected);
                    token.ThrowIfCancellationRequested();
                    reduced.SetSubMatrix(output * columns, 0, projected.QR(QRMethod.Thin).R);
                }
                var a = reduced.SubMatrix(0, reduced.RowCount, 0, dimension);
                var rhs = -reduced.SubMatrix(0, reduced.RowCount, dimension, references);
                if (rhs.FrobeniusNorm() == 0) throw new ArgumentException("频响缺少可辨识变化，不能确定分母。");
                var (coefficients, rank) = Solve(a, rhs, token);
                var equationError = (a * coefficients - rhs).FrobeniusNorm() / rhs.FrobeniusNorm();
                // Left eigenvectors of this companion have their last reference block equal to l^T A(z)=0.
                var companion = Matrix<Complex>.Build.Dense(dimension, dimension);
                for (var j = 0; j < dimension - references; j++) companion[j, j + references] = Complex.One;
                for (var r = 0; r < degree; r++) for (var i = 0; i < references; i++) for (var j = 0; j < references; j++)
                    companion[dimension - references + i, r * references + j] = -coefficients[r * references + i, j];
                token.ThrowIfCancellationRequested();
                var leftCompanion = companion.Transpose(); var evd = leftCompanion.Evd();
                var candidates = new List<PolyreferencePole>();
                for (var j = 0; j < dimension; j++)
                {
                    var root = evd.EigenValues[j]; if (root.Imaginary <= 1e-9 || root.Magnitude == 0) continue;
                    var pole = Complex.Log(root) / dt; var frequency = pole.Magnitude / (2 * Math.PI); var damping = -pole.Real / pole.Magnitude;
                    if (!double.IsFinite(frequency) || frequency <= input.MinimumHz || frequency >= input.MaximumHz || !double.IsFinite(damping) || damping is <= 0 or >= .2) continue;
                    var eigenvector = evd.EigenVectors.Column(j);
                    var residual = (leftCompanion * eigenvector - root * eigenvector).L2Norm() /
                        ((leftCompanion.FrobeniusNorm() + root.Magnitude) * eigenvector.L2Norm());
                    var participation = eigenvector.SubVector(dimension - references, references); var norm = participation.L2Norm();
                    if (!double.IsFinite(norm) || norm <= 1e-14 || !double.IsFinite(residual) || residual > 1e-8) continue;
                    participation /= norm;
                    var anchor = Enumerable.Range(0, references).MaxBy(i => participation[i].Magnitude);
                    participation *= Complex.Conjugate(participation[anchor]) / participation[anchor].Magnitude;
                    candidates.Add(new(degree, 0, frequency, damping, Array.AsReadOnly(participation.ToArray()), residual, false));
                }
                var sorted = candidates.OrderBy(p => p.FrequencyHz).ThenBy(p => p.DampingRatio).Select((p, i) => p with { Index = i }).ToArray();
                for (var i = 0; i < sorted.Length; i++)
                    sorted[i] = sorted[i] with { RepeatedCluster = sorted.Any(p => p.Index != i && Complex.Abs(p.Pole - sorted[i].Pole) / sorted[i].Pole.Magnitude < 1e-5) };
                previous = Match(sorted, previous, options);
                orders.Add(new(degree, dimension, rank, equationError, null, previous));
            }
            catch (Exception e) when (e is ArgumentException or ArithmeticException or MathNet.Numerics.NonConvergenceException)
            { orders.Add(new(degree, dimension, 0, null, e.Message, [])); previous = []; }
            progress?.Report(degree);
        }
        token.ThrowIfCancellationRequested();
        if (orders.All(o => o.Failure is not null)) throw new ArgumentException("全部 pLSCF 次数计算失败。" + orders[0].Failure);
        return new(input, options, orders, ratio);
    }

    public static double ParticipationMac(IReadOnlyList<Complex> a, IReadOnlyList<Complex> b)
    {
        if (a.Count != b.Count || a.Count == 0) throw new ArgumentException("参与向量维度不一致。");
        if (a.Concat(b).Any(z => !double.IsFinite(z.Magnitude))) throw new ArgumentException("参与向量含非有限值。");
        var sa = a.Max(z => z.Magnitude); var sb = b.Max(z => z.Magnitude);
        if (sa == 0 || sb == 0) return 0;
        var dot = Complex.Zero; double aa = 0, bb = 0;
        for (var i = 0; i < a.Count; i++)
        { var x = a[i] / sa; var y = b[i] / sb; dot += Complex.Conjugate(x) * y; aa += x.Magnitude * x.Magnitude; bb += y.Magnitude * y.Magnitude; }
        return Math.Clamp(dot.Magnitude * dot.Magnitude / (aa * bb), 0, 1);
    }

    private static IReadOnlyList<PolyreferencePole> Match(PolyreferencePole[] values, IReadOnlyList<PolyreferencePole> previous, PolyreferenceScanOptions options)
    {
        var result = values.ToArray();
        var edges = values.SelectMany(v => previous.Select(p => new { V = v, P = p,
            Df = Math.Abs(v.FrequencyHz - p.FrequencyHz) / p.FrequencyHz,
            Dz = Math.Abs(v.DampingRatio - p.DampingRatio) / p.DampingRatio,
            Mac = ParticipationMac(v.Participation, p.Participation) }))
            .Where(e => e.Df <= options.FrequencyTolerance)
            .OrderByDescending(e => e.Dz <= options.DampingTolerance && e.Mac >= options.ParticipationMacMinimum)
            .ThenBy(e => e.Df / options.FrequencyTolerance + e.Dz / options.DampingTolerance + (1 - e.Mac))
            .ThenBy(e => e.V.Index).ThenBy(e => e.P.Index);
        var used = new HashSet<int>(); var assigned = new HashSet<int>();
        foreach (var e in edges)
        {
            if (used.Contains(e.P.Index) || assigned.Contains(e.V.Index)) continue;
            used.Add(e.P.Index); assigned.Add(e.V.Index);
            var stable = e.Dz <= options.DampingTolerance && e.Mac >= options.ParticipationMacMinimum && !e.V.RepeatedCluster && !e.P.RepeatedCluster;
            result[e.V.Index] = e.V with { PreviousIndex = e.P.Index, FrequencyChange = e.Df, DampingChange = e.Dz,
                ParticipationMac = e.Mac, StableTransitions = stable ? e.P.StableTransitions + 1 : 0 };
        }
        return Array.AsReadOnly(result);
    }

    internal static (Matrix<double> Solution, int Rank) Solve(Matrix<double> a, Matrix<double> rhs, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var qr = a.QR(QRMethod.Thin); var projected = qr.Q.TransposeThisAndMultiply(rhs);
        var svd = qr.R.Svd(true); var rank = svd.S.Count(s => s > svd.S[0] * 1e-10 && s > 1e-14);
        if (rank == 0) throw new ArgumentException("拟合矩阵退化，缺少可辨识的频响变化。");
        var solution = Matrix<double>.Build.Dense(a.ColumnCount, rhs.ColumnCount);
        for (var i = 0; i < rank; i++)
            solution += svd.VT.Row(i).OuterProduct(svd.U.Column(i) * projected) / svd.S[i];
        token.ThrowIfCancellationRequested();
        return (solution, rank);
    }
}
