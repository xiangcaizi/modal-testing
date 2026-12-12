using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Equal-weight complex least squares: B/(1-r²+2iζr)+C, with real B and complex C.</summary>
public sealed class IsolatedModeFitter
{
    public const int MinimumSamples = 12;
    public const int MaximumSamples = 20_000;
    public const double MinimumDamping = 0.0001;
    public const double MaximumDamping = 0.2;

    public Task<SingleModeFitResult> FitAsync(FrequencyResponse data, double minimumHz, double maximumHz,
        CancellationToken cancellationToken = default, LocalModalSearchSettings? searchSettings = null) => Task.Run(() => Fit(data, minimumHz, maximumHz, cancellationToken, searchSettings), cancellationToken);

    public SingleModeFitResult Fit(FrequencyResponse data, double minimumHz, double maximumHz, CancellationToken cancellationToken = default, LocalModalSearchSettings? searchSettings = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        cancellationToken.ThrowIfCancellationRequested();
        if (data.SourceUnit.Quantity != FrfQuantity.DisplacementPerForce)
            throw new ArgumentException("当前拟合仅支持位移/力 FRF（m/N、mm/N、μm/N、in/lbf）。");
        if (!double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) || minimumHz <= 0 || minimumHz >= maximumHz ||
            minimumHz < data.MinimumFrequencyHz || maximumHz > data.MaximumFrequencyHz)
            throw new ArgumentException("拟合频段必须位于数据范围内，起始频率大于 0 且小于结束频率。");
        var points = data.Samples.Where(p => p.FrequencyHz >= minimumHz && p.FrequencyHz <= maximumHz).ToArray();
        if (points.Length < MinimumSamples || points.Length > MaximumSamples)
            throw new ArgumentException($"拟合频段需要 {MinimumSamples}—{MaximumSamples} 个数据点，请调整频段。");
        var scale = points.Max(p => p.Magnitude);
        if (scale == 0) throw new ArgumentException("所选频段响应为零，无法识别模态。");
        var values = points.Select(p => p.Value / scale).ToArray();
        var mean = values.Aggregate(Complex.Zero, (sum, v) => sum + v) / values.Length;
        var norm = values.Sum(Squared);
        var variation = values.Sum(v => Squared(v - mean));
        if (variation < norm * 1e-12)
            throw new ArgumentException("所选频段没有足够的响应变化，无法识别模态。");

        var search = searchSettings ?? LocalModalSearchSettings.Default(points[0].FrequencyHz, points[^1].FrequencyHz);
        search.Validate(points[0].FrequencyHz, points[^1].FrequencyHz);
        var bounds = search.Bounds[0];
        var lower = bounds.MinimumFrequencyHz;
        var upper = bounds.MaximumFrequencyHz;
        var span = upper - lower;
        var logMin = Math.Log(bounds.MinimumDampingRatio);
        var logSpan = Math.Log(bounds.MaximumDampingRatio) - logMin;
        var basis = new Complex[points.Length];

        Candidate Evaluate(double x, double y)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (x <= 0 || x >= 1 || y < 0 || y > 1)
                return new Candidate(x, y, double.PositiveInfinity, 0, Complex.Zero);
            var frequency = lower + x * span;
            var damping = Math.Exp(logMin + y * logSpan);
            Complex basisMean = Complex.Zero;
            for (var i = 0; i < points.Length; i++)
            {
                var ratio = points[i].FrequencyHz / frequency;
                basis[i] = Complex.One / new Complex(1 - ratio * ratio, 2 * damping * ratio);
                basisMean += basis[i];
            }
            basisMean /= points.Length;
            double numerator = 0, denominator = 0;
            for (var i = 0; i < points.Length; i++)
            {
                var a = basis[i] - basisMean;
                var b = values[i] - mean;
                numerator += a.Real * b.Real + a.Imaginary * b.Imaginary;
                denominator += Squared(a);
            }
            if (denominator <= 1e-24 || !double.IsFinite(denominator))
                return new Candidate(x, y, double.PositiveInfinity, 0, Complex.Zero);
            var compliance = numerator / denominator;
            var background = mean - compliance * basisMean;
            double error = 0;
            for (var i = 0; i < points.Length; i++)
                error += Squared(values[i] - (compliance * basis[i] + background));
            return new Candidate(x, y, error / variation, compliance, background);
        }

        // Cover the band and add observed high-response locations to resolve narrow peaks.
        var frequencies = Enumerable.Range(1, 39).Select(i => i / 40.0).ToList();
        frequencies.AddRange(Enumerable.Range(1, points.Length - 2).OrderByDescending(i => Squared(values[i] - mean))
            .Where(i => points[i].FrequencyHz > lower && points[i].FrequencyHz < upper).Take(8).Select(i => (points[i].FrequencyHz - lower) / span));
        var seeds = frequencies.Distinct().SelectMany(x => Enumerable.Range(0, 21).Select(j => Evaluate(x, j / 20.0)))
            .OrderBy(c => c.Error).Take(6).ToArray();
        Candidate? best = null;
        foreach (var seed in seeds)
        {
            var refined = Minimize(seed, Evaluate);
            if (refined is not null && (best is null || refined.Error < best.Error)) best = refined;
        }
        if (best is null || !double.IsFinite(best.Error))
            throw new ArgumentException("拟合未收敛，请选择覆盖单个共振峰两侧的频段。");
        var fn = lower + best.X * span;
        var zeta = Math.Exp(logMin + best.Y * logSpan);
        if (search.BoundaryMessage([best.X, best.Y]) is { Length: > 0 } boundary) throw new ArgumentException(boundary);
        var bSi = best.Compliance * scale;
        var cSi = best.Background * scale;
        if (bSi == 0 || !double.IsFinite(bSi) || !double.IsFinite(cSi.Magnitude))
            throw new ArgumentException("模态幅值无法可靠表示，请检查输入数值和单位。");
        var fitted = points.Select(p => new FrfSample(p.FrequencyHz, EvaluateModel(p.FrequencyHz, fn, zeta, bSi, cSi))).ToArray();
        var errorRatio = Math.Sqrt(best.Error * variation / norm);
        var variationError = Math.Sqrt(best.Error);
        var warnings = new List<string>();
        if (errorRatio > 0.05 || variationError > 0.1)
            warnings.Add("单模态模型误差较大，可能存在相邻模态、噪声或相位约定差异。");
        if (fn - points[0].FrequencyHz < 2 * zeta * fn || points[^1].FrequencyHz - fn < 2 * zeta * fn)
            warnings.Add("频段没有充分覆盖共振两侧，请适当扩大频段后复核。");
        var near = points.Where(p => Math.Abs(p.FrequencyHz - fn) <= zeta * fn).ToArray();
        if (near.Length < 5 || near.Zip(near.Skip(1), (a, b) => b.FrequencyHz - a.FrequencyHz).DefaultIfEmpty(double.PositiveInfinity).Max() > zeta * fn / 2)
            warnings.Add("共振附近采样过稀，阻尼结果需要更细频率分辨率复核。");
        if (Math.Abs(best.Compliance) < 1e-12)
            warnings.Add("模态分量相对背景很弱，参数可能不稳定。");
        cancellationToken.ThrowIfCancellationRequested();
        return new SingleModeFitResult(data, minimumHz, maximumHz, fn, zeta, bSi, cSi, errorRatio, variationError, fitted, warnings, searchSettings);
    }

    public static Complex EvaluateModel(double frequencyHz, double naturalFrequencyHz, double dampingRatio, double compliance, Complex background)
    {
        var ratio = frequencyHz / naturalFrequencyHz;
        return compliance / new Complex(1 - ratio * ratio, 2 * dampingRatio * ratio) + background;
    }

    private static double Squared(Complex value) => value.Real * value.Real + value.Imaginary * value.Imaginary;
    private sealed record Candidate(double X, double Y, double Error, double Compliance, Complex Background);

    private static Candidate? Minimize(Candidate start, Func<double, double, Candidate> evaluate)
    {
        var simplex = new[] { start, evaluate(start.X + (start.X < 0.95 ? 0.02 : -0.02), start.Y),
            evaluate(start.X, start.Y + (start.Y < 0.9 ? 0.04 : -0.04)) };
        for (var iteration = 0; iteration < 300; iteration++)
        {
            Array.Sort(simplex, (a, b) => a.Error.CompareTo(b.Error));
            var best = simplex[0];
            var mid = simplex[1];
            var worst = simplex[2];
            if (Math.Max(Math.Abs(worst.X - best.X), Math.Abs(mid.X - best.X)) < 1e-9 &&
                Math.Max(Math.Abs(worst.Y - best.Y), Math.Abs(mid.Y - best.Y)) < 1e-8)
                return best;
            var x = (best.X + mid.X) / 2;
            var y = (best.Y + mid.Y) / 2;
            var reflected = evaluate(2 * x - worst.X, 2 * y - worst.Y);
            if (reflected.Error < best.Error)
            {
                var expanded = evaluate(3 * x - 2 * worst.X, 3 * y - 2 * worst.Y);
                simplex[2] = expanded.Error < reflected.Error ? expanded : reflected;
            }
            else if (reflected.Error < mid.Error) simplex[2] = reflected;
            else
            {
                var outside = reflected.Error < worst.Error;
                var contracted = evaluate(x + (outside ? 0.5 : -0.5) * (x - worst.X), y + (outside ? 0.5 : -0.5) * (y - worst.Y));
                if (contracted.Error < (outside ? reflected.Error : worst.Error)) simplex[2] = contracted;
                else
                {
                    simplex[1] = evaluate((best.X + mid.X) / 2, (best.Y + mid.Y) / 2);
                    simplex[2] = evaluate((best.X + worst.X) / 2, (best.Y + worst.Y) / 2);
                }
            }
        }
        return null;
    }
}
