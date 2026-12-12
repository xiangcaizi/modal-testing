using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Shared-pole variable projection; a single QR basis is used for all channels at each nonlinear step.</summary>
public sealed class SharedModeFitter
{
    public Task<SharedModalResult> FitAsync(SharedModalInput input, CancellationToken token = default) => Task.Run(() => Fit(input, token), token);
    public SharedModalResult Fit(SharedModalInput input, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input); token.ThrowIfCancellationRequested();
        var count = input.InitialFrequencies.Count; var channels = input.Channels.Count; var points = input.Channels[0].Samples; var n = points.Count;
        var scale = input.Channels.Max(c => c.Samples.Max(p => p.Magnitude));
        if (scale == 0) throw new ArgumentException("全部输入为零，无法识别共同模态。");
        var values = input.Channels.Select(c => c.Samples.Select(p => p.Value / scale).ToArray()).ToArray();
        var averages = values.Select(v => v.Aggregate(Complex.Zero, (a, b) => a + b) / n).ToArray();
        var centered = values.Select((v, i) => v.Select(p => p - averages[i]).ToArray()).ToArray();
        var variation = centered.Sum(v => v.Sum(Squared));
        if (variation < values.Sum(v => v.Sum(Squared)) * 1e-12) throw new ArgumentException("响应变化不足以识别共同模态。");
        var seeds = input.InitialFrequencies;
        var search = input.SearchSettings ?? LocalModalSearchSettings.Default(points[0].FrequencyHz, points[^1].FrequencyHz, seeds);
        search.Validate(points[0].FrequencyHz, points[^1].FrequencyHz, seeds);
        var bounds = search.Bounds.Select(b => (Low: b.MinimumFrequencyHz, High: b.MaximumFrequencyHz)).ToArray();
        var basis = Enumerable.Range(0, count).Select(_ => new Complex[n]).ToArray();
        var q = Enumerable.Range(0, count).Select(_ => new Complex[n]).ToArray();
        var means = new Complex[count]; var norms = new double[count]; var r = new double[count, count];
        var logMin = search.Bounds.Select(b => Math.Log(b.MinimumDampingRatio)).ToArray();
        var logSpan = search.Bounds.Select((b, i) => Math.Log(b.MaximumDampingRatio) - logMin[i]).ToArray();
        Candidate Evaluate(double[] x)
        {
            token.ThrowIfCancellationRequested();
            Candidate Invalid() => new(x, double.PositiveInfinity, [], []);
            if (x.Any(v => v <= 0 || v >= 1)) return Invalid();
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
                if (!double.IsFinite(norms[j]) || norms[j] < 1e-12) return Invalid();
                for (var k = 0; k < n; k++) q[j][k] /= norms[j];
                // Real coefficients: QR operates on stacked real and imaginary parts, twice reorthogonalized.
                for (var pass = 0; pass < 2; pass++)
                    for (var i = 0; i < j; i++)
                    {
                        double dot = 0; for (var k = 0; k < n; k++) dot += Dot(q[i][k], q[j][k]);
                        r[i, j] += dot; for (var k = 0; k < n; k++) q[j][k] -= dot * q[i][k];
                    }
                r[j, j] = Math.Sqrt(q[j].Sum(Squared));
                if (r[j, j] < 1e-7) return Invalid();
                for (var k = 0; k < n; k++) q[j][k] /= r[j, j];
            }
            double error = 0; var coefficients = new double[channels][]; var backgrounds = new Complex[channels];
            for (var c = 0; c < channels; c++)
            {
                token.ThrowIfCancellationRequested(); var rhs = new double[count]; var beta = new double[count];
                for (var j = 0; j < count; j++) for (var k = 0; k < n; k++) rhs[j] += Dot(q[j][k], centered[c][k]);
                for (var j = count - 1; j >= 0; j--)
                {
                    var v = rhs[j]; for (var i = j + 1; i < count; i++) v -= r[j, i] * beta[i];
                    beta[j] = v / r[j, j];
                }
                var background = averages[c];
                for (var j = 0; j < count; j++) { beta[j] /= norms[j]; background -= beta[j] * means[j]; }
                for (var k = 0; k < n; k++)
                {
                    var predicted = background; for (var j = 0; j < count; j++) predicted += beta[j] * basis[j][k];
                    error += Squared(values[c][k] - predicted);
                }
                coefficients[c] = beta; backgrounds[c] = background;
            }
            return new(x, error / variation, coefficients, backgrounds);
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
        if (best is null || !double.IsFinite(best.Error)) throw new ArgumentException("共同拟合未收敛，请调整频段、初值或测点。");
        if (search.BoundaryMessage(best.X) is { Length: > 0 } boundary) throw new ArgumentException(boundary);
        var modes = Enumerable.Range(0, count).Select(j => new SharedMode(bounds[j].Low + best.X[2 * j] * (bounds[j].High - bounds[j].Low),
            Math.Exp(logMin[j] + best.X[2 * j + 1] * logSpan[j])));
        token.ThrowIfCancellationRequested();
        return new(input, modes, best.Coefficients.Select(c => c.Select(v => v * scale)), best.Backgrounds.Select(v => v * scale));
    }
    private static double Dot(Complex a, Complex b) => a.Real * b.Real + a.Imaginary * b.Imaginary;
    private static double Squared(Complex v) => Dot(v, v);
    private sealed record Candidate(double[] X, double Error, double[][] Coefficients, Complex[] Backgrounds);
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
