using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Separable complex least squares, 2–4 real signed modal residues and a complex constant.</summary>
public sealed class JointModeFitter
{
    public Task<MultiModeFitResult> FitAsync(FrequencyResponse input, double minimumHz, double maximumHz,
        IReadOnlyList<double> initialFrequencies, CancellationToken token = default, LocalModalSearchSettings? searchSettings = null)
    {
        ArgumentNullException.ThrowIfNull(initialFrequencies);
        var seeds = initialFrequencies.ToArray();
        return Task.Run(() => Fit(input, minimumHz, maximumHz, seeds, token, searchSettings), token);
    }

    public MultiModeFitResult Fit(FrequencyResponse input, double minimumHz, double maximumHz,
        IReadOnlyList<double> initialFrequencies, CancellationToken token = default, LocalModalSearchSettings? searchSettings = null)
    {
        token.ThrowIfCancellationRequested();
        var points = MultiModeFitResult.SelectBand(input, minimumHz, maximumHz, initialFrequencies);
        var seeds = initialFrequencies.ToArray(); var count = seeds.Length; var n = points.Length;
        var scale = points.Max(p => p.Magnitude);
        if (scale == 0) throw new ArgumentException("输入响应为零。");
        var values = points.Select(p => p.Value / scale).ToArray();
        var mean = values.Aggregate(Complex.Zero, (sum, v) => sum + v) / n;
        var centered = values.Select(v => v - mean).ToArray(); var variation = centered.Sum(Squared);
        if (variation < values.Sum(Squared) * 1e-12) throw new ArgumentException("输入响应变化不足。");
        var search = searchSettings ?? LocalModalSearchSettings.Default(points[0].FrequencyHz, points[^1].FrequencyHz, seeds);
        search.Validate(points[0].FrequencyHz, points[^1].FrequencyHz, seeds);
        var bounds = search.Bounds.Select(b => (Low: b.MinimumFrequencyHz, High: b.MaximumFrequencyHz)).ToArray();
        var basis = Enumerable.Range(0, count).Select(_ => new Complex[n]).ToArray();
        var q = Enumerable.Range(0, count).Select(_ => new Complex[n]).ToArray();
        var means = new Complex[count]; var norms = new double[count]; var r = new double[count, count]; var rhs = new double[count];
        var logMin = search.Bounds.Select(b => Math.Log(b.MinimumDampingRatio)).ToArray();
        var logSpan = search.Bounds.Select((b, i) => Math.Log(b.MaximumDampingRatio) - logMin[i]).ToArray();
        Candidate Evaluate(double[] x)
        {
            token.ThrowIfCancellationRequested();
            if (x.Any(v => v <= 0 || v >= 1)) return new(x, double.PositiveInfinity, [], Complex.Zero);
            Array.Clear(r);
            for (var j = 0; j < count; j++)
            {
                var fn = bounds[j].Low + x[2 * j] * (bounds[j].High - bounds[j].Low);
                var damping = Math.Exp(logMin[j] + x[2 * j + 1] * logSpan[j]); var sum = Complex.Zero;
                for (var k = 0; k < n; k++)
                {
                    var ratio = points[k].FrequencyHz / fn;
                    basis[j][k] = Complex.One / new Complex(1 - ratio * ratio, 2 * damping * ratio); sum += basis[j][k];
                }
                means[j] = sum / n; double norm = 0;
                for (var k = 0; k < n; k++) { q[j][k] = basis[j][k] - means[j]; norm += Squared(q[j][k]); }
                norms[j] = Math.Sqrt(norm);
                if (!double.IsFinite(norms[j]) || norms[j] < 1e-12) return new(x, double.PositiveInfinity, [], Complex.Zero);
                for (var k = 0; k < n; k++) q[j][k] /= norms[j];
                // Reorthogonalized, column-scaled QR of stacked real/imaginary rows; no normal equations.
                for (var pass = 0; pass < 2; pass++)
                    for (var i = 0; i < j; i++)
                    {
                        double dot = 0; for (var k = 0; k < n; k++) dot += Dot(q[i][k], q[j][k]);
                        r[i, j] += dot; for (var k = 0; k < n; k++) q[j][k] -= dot * q[i][k];
                    }
                r[j, j] = Math.Sqrt(q[j].Sum(Squared));
                if (r[j, j] < 1e-7) return new(x, double.PositiveInfinity, [], Complex.Zero);
                rhs[j] = 0;
                for (var k = 0; k < n; k++) { q[j][k] /= r[j, j]; rhs[j] += Dot(q[j][k], centered[k]); }
            }
            var coefficients = new double[count];
            for (var j = count - 1; j >= 0; j--)
            {
                var value = rhs[j]; for (var i = j + 1; i < count; i++) value -= r[j, i] * coefficients[i];
                coefficients[j] = value / r[j, j];
            }
            var background = mean;
            for (var j = 0; j < count; j++) { coefficients[j] /= norms[j]; background -= coefficients[j] * means[j]; }
            double error = 0;
            for (var k = 0; k < n; k++)
            {
                var predicted = background; for (var j = 0; j < count; j++) predicted += coefficients[j] * basis[j][k];
                error += Squared(values[k] - predicted);
            }
            return new(x, error / variation, coefficients, background);
        }
        Candidate? best = null;
        foreach (var (damping, shift) in new[] { (.005, 0d), (.02, 0d), (.06, 0d), (.02, -.08), (.02, .08) })
        {
            var start = new double[2 * count];
            for (var j = 0; j < count; j++)
            {
                start[2 * j] = Math.Clamp((seeds[j] - bounds[j].Low) / (bounds[j].High - bounds[j].Low) + shift, .03, .97);
                start[2 * j + 1] = Math.Clamp((Math.Log(damping) - logMin[j]) / logSpan[j], .03, .97);
            }
            var candidate = Minimize(start, Evaluate);
            if (candidate is not null && (best is null || candidate.Error < best.Error)) best = candidate;
        }
        if (best is null || !double.IsFinite(best.Error)) throw new ArgumentException("联合拟合未收敛，请调整模态数、初始频率和频段。");
        if (search.BoundaryMessage(best.X) is { Length: > 0 } boundary) throw new ArgumentException(boundary);
        var modes = Enumerable.Range(0, count).Select(j => new FittedMode(
            bounds[j].Low + best.X[2 * j] * (bounds[j].High - bounds[j].Low),
            Math.Exp(logMin[j] + best.X[2 * j + 1] * logSpan[j]), best.Coefficients[j] * scale));
        token.ThrowIfCancellationRequested();
        return new(input, minimumHz, maximumHz, seeds, modes, best.Background * scale, searchSettings);
    }
    private static double Dot(Complex a, Complex b) => a.Real * b.Real + a.Imaginary * b.Imaginary;
    private static double Squared(Complex value) => Dot(value, value);
    private sealed record Candidate(double[] X, double Error, double[] Coefficients, Complex Background);
    private static Candidate? Minimize(double[] start, Func<double[], Candidate> evaluate)
    {
        var dimension = start.Length;
        var simplex = new Candidate[dimension + 1]; simplex[0] = evaluate(start);
        for (var i = 0; i < dimension; i++) { var x = (double[])start.Clone(); x[i] += x[i] > .85 ? -.04 : .04; simplex[i + 1] = evaluate(x); }
        for (var iteration = 0; iteration < 2500; iteration++)
        {
            Array.Sort(simplex, (a, b) => a.Error.CompareTo(b.Error));
            if (double.IsFinite(simplex[0].Error) && simplex.Skip(1).Max(c => c.X.Zip(simplex[0].X, (a, b) => Math.Abs(a - b)).Max()) < 1e-8) return simplex[0];
            var center = new double[dimension];
            for (var i = 0; i < dimension; i++) for (var j = 0; j < dimension; j++) center[j] += simplex[i].X[j] / dimension;
            double[] Move(double factor) => center.Zip(simplex[^1].X, (c, w) => c + factor * (c - w)).ToArray();
            var reflected = evaluate(Move(1));
            if (reflected.Error < simplex[0].Error)
            {
                var expanded = evaluate(Move(2)); simplex[^1] = expanded.Error < reflected.Error ? expanded : reflected;
            }
            else if (reflected.Error < simplex[^2].Error) simplex[^1] = reflected;
            else
            {
                var outside = reflected.Error < simplex[^1].Error; var contracted = evaluate(Move(outside ? .5 : -.5));
                if (contracted.Error < (outside ? reflected.Error : simplex[^1].Error)) simplex[^1] = contracted;
                else for (var i = 1; i <= dimension; i++) simplex[i] = evaluate(simplex[i].X.Zip(simplex[0].X, (a, b) => (a + b) / 2).ToArray());
            }
        }
        return null;
    }
}
