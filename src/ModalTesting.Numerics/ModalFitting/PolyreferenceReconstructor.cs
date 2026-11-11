using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Joint LSFD across all references, with conjugate pole pairs and one real upper/lower residual per FRF.</summary>
public static class PolyreferenceReconstructor
{
    public static PolyreferenceReconstruction Reconstruct(PolyreferenceModalResult scan, IEnumerable<string> keys, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scan); token.ThrowIfCancellationRequested();
        var map = scan.Poles.ToDictionary(p => p.Key); var selectedKeys = keys.ToArray();
        if (selectedKeys.Length is < 1 or > 32 || selectedKeys.Distinct().Count() != selectedKeys.Length || selectedKeys.Any(k => !map.ContainsKey(k)))
            throw new ArgumentException("请选择 1—32 个不同的有效极点。");
        var selected = selectedKeys.Select(k => map[k]).OrderBy(p => p.FrequencyHz).ThenBy(p => p.Key).ToArray();
        var selectedSet = selectedKeys.ToHashSet();
        foreach (var p in selected)
        {
            var cursor = p;
            while (cursor.PreviousIndex is { } i && map.TryGetValue($"{cursor.Degree - 2}:{i}", out cursor!))
                if (selectedSet.Contains(cursor.Key)) throw new ArgumentException("同一稳定链只能选一个次数的代表。");
        }
        var input = scan.Input; var references = input.Layout.Columns.Count; var n = input.Frequencies.Count;
        var count = selected.Length; var columns = 2 * count + 2 * references;
        if (2L * n * references * columns > 8_000_000)
            throw new ArgumentException("重构规模过大，请减少候选或缩小频段。");
        var a = Matrix<double>.Build.Dense(2 * n * references, columns);
        for (var reference = 0; reference < references; reference++) for (var k = 0; k < n; k++)
        {
            var row = reference * 2 * n + k; var s = new Complex(0, 2 * Math.PI * input.Frequencies[k]);
            for (var mode = 0; mode < count; mode++)
            {
                var pole = selected[mode]; var l = pole.Participation[reference];
                var first = l / (s - pole.Pole); var second = Complex.Conjugate(l) / (s - Complex.Conjugate(pole.Pole));
                var real = first + second; var imaginary = Complex.ImaginaryOne * (first - second);
                a[row, 2 * mode] = real.Real; a[row + n, 2 * mode] = real.Imaginary;
                a[row, 2 * mode + 1] = imaginary.Real; a[row + n, 2 * mode + 1] = imaginary.Imaginary;
            }
            a[row, 2 * count + 2 * reference] = 1;
            a[row, 2 * count + 2 * reference + 1] = -1 / (s.Imaginary * s.Imaginary);
        }
        var norms = Enumerable.Range(0, columns).Select(j => a.Column(j).L2Norm()).ToArray();
        if (norms.Any(v => !double.IsFinite(v) || v <= 0)) throw new ArgumentException("参与信息不足，无法重构。");
        for (var j = 0; j < columns; j++) a.SetColumn(j, a.Column(j) / norms[j]);
        var components = new List<Complex[]>(); var upper = new List<double>(); var lower = new List<double>();
        for (var output = 0; output < input.Layout.Rows.Count; output++)
        {
            token.ThrowIfCancellationRequested();
            var scale = Enumerable.Range(0, references).SelectMany(r => input.Values[output * references + r]).Max(z => z.Magnitude);
            var rhs = Matrix<double>.Build.Dense(2 * n * references, 1);
            if (scale > 0) for (var r = 0; r < references; r++) for (var k = 0; k < n; k++)
            {
                var value = input.Values[output * references + r][k] / scale;
                rhs[r * 2 * n + k, 0] = value.Real; rhs[r * 2 * n + k + n, 0] = value.Imaginary;
            }
            var (solution, rank) = PolyreferenceModalIdentifier.Solve(a, rhs, token);
            if (rank != columns) throw new ArgumentException("所选极点及参与向量不能独立重构；请移除重复候选或补充独立参考。");
            var x = Enumerable.Range(0, columns).Select(j => solution[j, 0] / norms[j] * scale).ToArray();
            components.Add(Enumerable.Range(0, count).Select(j => new Complex(x[2 * j], x[2 * j + 1])).ToArray());
            for (var r = 0; r < references; r++) { upper.Add(x[2 * count + 2 * r]); lower.Add(x[2 * count + 2 * r + 1]); }
        }
        token.ThrowIfCancellationRequested();
        return new(scan, selected, components, upper, lower);
    }
}
