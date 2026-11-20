using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

/// <summary>New validation cohort, frozen before any batch output. Prior 238 cases are all regression now.</summary>
public sealed record IteratedScanCase(DiverseModalCase Structure, string NoiseShape, int[] WeakTruthIndices)
{
    public double NoiseMultiplier(double f) => NoiseShape switch
    {
        "valley" => 1 + 11 * Math.Pow(Math.Cos(Math.PI * (f - 175) / 480), 2),
        "double-hump" => 1 + 13 * Math.Exp(-Math.Pow((f - 72) / 26, 2)) + 9 * Math.Exp(-Math.Pow((f - 302) / 33, 2)),
        "tilted-ripple" => 1 + 8 * f / 400 + 3 * Math.Pow(Math.Sin(f / 41), 2),
        "low-shelf" => 1 + 12 / (1 + Math.Exp((f - 125) / 18)),
        _ => throw new ArgumentException("Unknown frozen iteration study noise shape.")
    };
    public SignalTransferInput Covariance(double noise, int seed)
    {
        const int n = 2048, averages = 64;
        var header = SignalTransferFixture.Header(); var options = SignalTransferFixture.Options(header, n * averages) with { SegmentLength = n };
        var random = new Random(seed);
        double Gaussian() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var spectrum = new SignalTransferSpectrum(new(header, new(options.SampleCount, header.StartedUtc.AddSeconds(options.SampleCount / header.ActualRateHz), SignalCompletion.Stopped, ""),
            options, 1, new string('F', 64), 0, 0), Enumerable.Range(0, n / 2 + 1).Select(k =>
            {
                var f = .5 * k; var std = 1e-6 * noise * NoiseMultiplier(f);
                var measured = Structure.Response(1, f) + std / Math.Sqrt(2) * new Complex(Gaussian(), Gaussian());
                var omega2 = Math.Pow(2 * Math.PI * f, 2); var h = -omega2 * measured;
                return new SpectralDensity(1, h.Magnitude * h.Magnitude + averages * Math.Pow(omega2 * std, 2), h);
            }));
        return new(spectrum, 20, 400);
    }
    public static IReadOnlyList<IteratedScanCase> Validation { get; } = [
        new(new("sk-close-three", [116, 122, 130], [.016, .021, .018], [1, -.6, .5]), "valley", []),
        new(new("sk-weak-low", [74, 159, 239, 329], [.014, .019, .023, .017], [.025, 1, -.65, .4]), "low-shelf", [0]),
        new(new("sk-weak-high", [55, 141, 218, 306], [.018, .015, .021, .014], [.8, -.5, 1, .025]), "double-hump", [3]),
        new(new("sk-six", [44, 91, 163, 207, 273, 362], [.014, .019, .012, .023, .017, .026], [1, -.4, .7, -.5, .3, .25]), "tilted-ripple", []),
        new(new("sk-broad-edge", [26, 169, 391], [.06, .095, .025], [.55, 1, -.4]), "valley", []),
        new(new("sk-separated-four", [63, 184, 258, 344], [.012, .016, .025, .019], [1, -.7, .5, -.35]), "double-hump", []),
        new(new("sk-noise", [], [], []), "tilted-ripple", []),
        new(new("sk-coherent", [], [], [], Interference: true), "low-shelf", [])
    ];
}
