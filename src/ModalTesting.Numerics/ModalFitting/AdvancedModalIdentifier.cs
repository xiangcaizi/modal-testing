using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Single-reference, real-coefficient z-domain LSCF followed by conjugate pole-residue LSFD.</summary>
public static partial class AdvancedModalIdentifier
{
    public static Task<AdvancedModalResult> ScanAsync(FrequencyResponse input, ModalScanOptions options,
        CancellationToken token = default, IProgress<int>? progress = null) => Task.Run(() => Scan(input, options, token, progress), token);

    public static AdvancedModalResult Scan(FrequencyResponse input, ModalScanOptions options,
        CancellationToken token = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Method == ModalIdentificationMethod.VectorFitting) return VectorFittingIdentifier.Scan(input, options, token, progress);
        var band = AdvancedModalResult.SelectBand(input, options);
        return new(input, options, ScanOrders([band], options, token, progress));
    }

    public static Task<AdvancedSharedModalResult> ScanSharedAsync(AdvancedSharedModalInput input,
        CancellationToken token = default, IProgress<int>? progress = null, SharedConsistencyOptions? consistencyOptions = null) => Task.Run(() => ScanShared(input, token, progress, consistencyOptions), token);

    public static AdvancedSharedModalResult ScanShared(AdvancedSharedModalInput input,
        CancellationToken token = default, IProgress<int>? progress = null, SharedConsistencyOptions? consistencyOptions = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        // Canonical ordering makes the floating point reduction independent of UI selection order.
        var bands = input.Channels.OrderBy(c => c.Definition.Id).Select(c => c.Samples).ToArray();
        var orders = ScanOrders(bands, input.Options, token, progress);
        var scan = new AdvancedSharedModalResult(input, input.Channels.Select(c => new AdvancedModalResult(c.Response, input.Options, orders)));
        return AssessSharedConsistency(scan, consistencyOptions ?? new(Review: new()), token, progress);
    }

    public static AdvancedSharedModalResult ReconstructShared(AdvancedSharedModalResult scan, IEnumerable<string> keys, CancellationToken token = default)
    {
        var selected = keys.ToArray(); var channels = new List<AdvancedModalResult>();
        foreach (var channel in scan.Channels) { token.ThrowIfCancellationRequested(); channels.Add(Reconstruct(channel, selected, token)); }
        token.ThrowIfCancellationRequested(); return new(scan.Input, channels, scan.Consistency);
    }

    private static IReadOnlyList<ModalOrderResult> ScanOrders(IReadOnlyList<IReadOnlyList<FrfSample>> bands, ModalScanOptions options,
        CancellationToken token, IProgress<int>? progress)
    {
        token.ThrowIfCancellationRequested(); var band = bands[0]; var dt = .45 / options.MaximumHz;
        var scans = new List<ModalOrderResult>(); ModalPole[] previous = [];
        for (var order = options.MinimumOrder; order <= options.MaximumOrder; order += 2)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var n = band.Count;
                var basis = Matrix<double>.Build.Dense(2 * n, order + 1);
                for (var k = 0; k < n; k++)
                {
                    var z = Complex.FromPolarCoordinates(1, 2 * Math.PI * band[k].FrequencyHz * dt); var power = Complex.One;
                    for (var r = 0; r <= order; r++)
                    { basis[k, r] = power.Real; basis[k+n, r] = power.Imaginary; power *= z; }
                }
                var qr = basis.QR(QRMethod.Thin);
                if (Enumerable.Range(0, order + 1).Any(i => Math.Abs(qr.R[i, i]) < 1e-10 * Math.Sqrt(n)))
                    throw new ArgumentException("频段过窄或模型阶次过高，基函数退化；降低阶次或扩大频段。");
                // Compress each projected response to its small R block; stacking these preserves
                // the least-squares objective without stacking all frequency rows in memory.
                var reduced = Matrix<double>.Build.Dense(bands.Count == 1 ? 2*n : bands.Count*(order+1), order+1);
                for (var channel = 0; channel < bands.Count; channel++)
                {
                    token.ThrowIfCancellationRequested(); var values = bands[channel]; var scale = values.Max(s => s.Magnitude);
                    var products = Matrix<double>.Build.Dense(2*n, order+1);
                    for (var k = 0; k < n; k++)
                    {
                        var h = values[k].Value / scale;
                        for (var r = 0; r <= order; r++)
                        {
                            var hz = h * new Complex(basis[k,r],basis[k+n,r]);
                            products[k,r] = hz.Real; products[k+n,r] = hz.Imaginary;
                        }
                    }
                    var projected = products - basis * qr.Solve(products);
                    projected -= basis * qr.Solve(projected);
                    if (bands.Count == 1) reduced = projected;
                    else reduced.SetSubMatrix(channel*(order+1), 0, projected.QR(QRMethod.Thin).R);
                }
                token.ThrowIfCancellationRequested();
                var a = reduced.SubMatrix(0, reduced.RowCount, 0, order); var rhs = -reduced.Column(order);
                var (coefficients, rank) = Solve(a, rhs, 1e-10);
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
                candidates.Sort((x,y) => x.F.CompareTo(y.F));
                previous = Match(order, candidates, previous, options);
                scans.Add(new(order, rank, order - 2 * candidates.Count, null, previous));
            }
            catch (Exception e) when (e is ArgumentException or MathNet.Numerics.NonConvergenceException or ArithmeticException)
            { scans.Add(new(order, 0, 0, e.Message.Length > 500 ? e.Message[..500] : e.Message, [])); previous = []; }
            progress?.Report(order);
        }
        token.ThrowIfCancellationRequested();
        if(scans.All(s=>s.Failure is not null)) throw new ArgumentException("全部模型阶次计算失败，请降低阶次或扩大频段。" + scans[0].Failure);
        return scans;
    }

    internal static ModalPole[] Match(int order, List<(double F, double Z)> values, ModalPole[] previous, ModalScanOptions options)
    {
        // One-to-one matching prevents two nearby poles borrowing stability from the same predecessor.
        var edges = values.SelectMany((v, i) => previous.Select(p => new
        { I = i, P = p, Df = Math.Abs(v.F - p.FrequencyHz) / p.FrequencyHz, Dz = Math.Abs(v.Z - p.DampingRatio) / p.DampingRatio }))
            .Where(e => e.Df <= options.FrequencyTolerance).OrderBy(e => e.Df).ThenBy(e => e.Dz).ThenBy(e => e.I).ToArray();
        var result = values.Select((v,i) => new ModalPole(order, i, v.F, v.Z, PoleStability.New, 0, null, null, null)).ToArray();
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

    public static IReadOnlyList<string> Suggest(AdvancedModalResult scan)
        => scan.CandidateReview is { } review
            ? Suggest(scan, p => review.Evidence.Any(e => e.PoleKey == p.Key && e.Status == SharedCandidateStatus.Recommended))
            : Suggest(scan, p => p.Consecutive >= scan.Options.StableTransitions);

    private static IReadOnlyList<string> Suggest(AdvancedModalResult scan, Func<ModalPole,bool> eligible)
    {
        var roots = SingleScanDiagnostics.ChainRoots(scan); var selected = new List<ModalPole>(); var selectedChains = new HashSet<string>();
        foreach (var p in scan.Poles.Where(eligible)
            .OrderByDescending(p => p.Consecutive).ThenByDescending(p => p.Order).ThenBy(p => p.FrequencyHz))
        {
            if (!selectedChains.Add(roots[p.Key])) continue;
            selected.Add(p);
        }
        return selected.OrderBy(p => p.FrequencyHz).Take(16).Select(p => p.Key).ToArray();
    }

    public static AdvancedModalResult Reconstruct(AdvancedModalResult scan, IEnumerable<string> keys, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); var selected = keys.Distinct().Select(key => scan.Poles.Single(p => p.Key == key)).OrderBy(p => p.FrequencyHz).ToArray();
        if (selected.Length is < 1 or > 16) throw new ArgumentException("请选择 1—16 个候选极点；同一模态只选一个阶次的代表。");
        var byKey=scan.Poles.ToDictionary(p=>p.Key); var selectedKeys=selected.Select(p=>p.Key).ToHashSet();
        foreach(var p in selected)
        {
            var cursor=p;
            while(cursor.PreviousIndex is { } prior && byKey.TryGetValue($"{cursor.Order-2}:{prior}",out cursor!))
                if(selectedKeys.Contains(cursor.Key)) throw new ArgumentException("同一稳定链选择了多个阶次，请只保留一个代表极点。");
        }
        for (var i = 1; i < selected.Length; i++)
            if (Complex.Abs(selected[i].Pole - selected[i-1].Pole) / selected[i].Pole.Magnitude < 1e-5)
                throw new ArgumentException("所选极点近乎重复，请保留一个阶次的代表。");
        var n = scan.Band.Count; var scale = scan.Band.Max(s => s.Magnitude); var columns = 2 * selected.Length + 2;
        var a = Matrix<double>.Build.Dense(2 * n, columns); var y = Vector<double>.Build.Dense(2 * n);
        for (var k = 0; k < n; k++)
        {
            var s = new Complex(0, 2 * Math.PI * scan.Band[k].FrequencyHz);
            for (var j = 0; j < selected.Length; j++)
            {
                var pole = selected[j].Pole; var first = 1 / (s - pole); var second = 1 / (s - Complex.Conjugate(pole));
                var real = first + second; var imaginary = Complex.ImaginaryOne * (first - second);
                a[k, 2*j] = real.Real; a[k+n, 2*j] = real.Imaginary;
                a[k, 2*j+1] = imaginary.Real; a[k+n, 2*j+1] = imaginary.Imaginary;
            }
            a[k, columns-2] = 1; a[k, columns-1] = -1 / (s.Imaginary * s.Imaginary);
            y[k] = scan.Band[k].Value.Real / scale; y[k+n] = scan.Band[k].Value.Imaginary / scale;
        }
        var norms = Enumerable.Range(0, columns).Select(i => a.Column(i).L2Norm()).ToArray();
        for (var j = 0; j < columns; j++) a.SetColumn(j, a.Column(j) / norms[j]);
        var (solution, rank) = Solve(a, y, 1e-10); token.ThrowIfCancellationRequested();
        if (rank < columns) throw new ArgumentException("所选极点不能独立辨识，请移除重复候选或扩大频段。");
        for (var j = 0; j < columns; j++) solution[j] = solution[j] / norms[j] * scale;
        return new(scan.Input, scan.Options, scan.Orders, selected.Select((p,i) => new ModalResidue(p.Key, solution[2*i], solution[2*i+1])), solution[^2], solution[^1],
            transfer: scan.CandidateReview?.Transfer, candidateReview: scan.CandidateReview?.Data);
    }
    private static (Vector<double> Solution, int Rank) Solve(Matrix<double> a, Vector<double> y, double cutoff)
    {
        var qr = a.QR(QRMethod.Thin); var reducedY = qr.Q.TransposeThisAndMultiply(y);
        var svd = qr.R.Svd(true); var rank = svd.S.Count(s => s > svd.S[0] * cutoff && s > 1e-14);
        if (rank == 0) throw new ArgumentException("频响缺少可辨识变化或矩阵退化。");
        var solution = Vector<double>.Build.Dense(a.ColumnCount);
        for (var j = 0; j < rank; j++) solution += svd.VT.Row(j) * (svd.U.Column(j).DotProduct(reducedY) / svd.S[j]);
        return (solution, rank);
    }
}
