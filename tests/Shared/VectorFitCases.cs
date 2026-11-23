using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;

namespace ModalTesting.TestSupport;
public sealed record VectorFitCase(DiverseModalCase Structure, string NoiseShape, int[] WeakIndices)
{
    public double NoiseMultiplier(double f) => NoiseShape switch
    {
        "shelf" => 1 + 8 / (1 + Math.Exp((f - 110) / 22)),
        "tilt" => 1 + 4 * f / 400 + 2 * Math.Pow(Math.Sin(f / 37), 2),
        "humps" => 1 + 7 * Math.Exp(-Math.Pow((f - 80) / 24, 2)) + 8 * Math.Exp(-Math.Pow((f - 315) / 40, 2)),
        "valley" => 1 + 6 * Math.Pow(Math.Cos(Math.PI * (f - 190) / 460), 2),
        _ => throw new ArgumentException("Unknown VF cohort noise shape.")
    };
    public async Task<SignalTransferInput> CreateAsync(string domain, double noise, int seed)
    {
        var onlyNoise = Structure.Name == "vf-noise";
        if (domain == "time-h1")
        {
            var reader = new ControlledTimeTransferFixture(noise, seed, onlyNoise: onlyNoise, response: Structure.Response, noiseShape: NoiseMultiplier);
            return new((await new SignalTransferAnalyzer().AnalyzeAsync(reader, reader.Options, [1]))[0], 20, 400);
        }
        if (domain != "covariance") throw new ArgumentException("Unknown VF cohort domain.");
        const int n = 2048, averages = 64;
        var header = SignalTransferFixture.Header(); var options = SignalTransferFixture.Options(header, n * averages) with { SegmentLength = n };
        var random = new Random(seed);
        double Gaussian() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var spectrum = new SignalTransferSpectrum(new(header, new(options.SampleCount, header.StartedUtc.AddSeconds(options.SampleCount / header.ActualRateHz), SignalCompletion.Stopped, ""),
            options, 1, new string('A', 64), 0, 0), Enumerable.Range(0, n / 2 + 1).Select(k =>
            {
                var f = .5 * k; var std = 1e-6 * noise * NoiseMultiplier(f);
                var measured = (onlyNoise ? Complex.Zero : Structure.Response(1, f)) + std / Math.Sqrt(2) * new Complex(Gaussian(), Gaussian());
                var omega2 = Math.Pow(2 * Math.PI * f, 2); var h = -omega2 * measured;
                return new SpectralDensity(1, h.Magnitude * h.Magnitude + averages * Math.Pow(omega2 * std, 2), h);
            }));
        return new(spectrum, 20, 400);
    }
    public static readonly int[] Seeds = [740011, 740051, 740083, 740117];
    public static IReadOnlyList<VectorFitCase> Validation { get; } = [
        new(new("vf-close-three", [103,108,115], [.017,.022,.016], [1,-.55,.45]), "valley", []),
        new(new("vf-weak-low", [67,172,251,338], [.016,.018,.021,.019], [.03,1,-.6,.35]), "shelf", [0]),
        new(new("vf-weak-high", [48,137,225,321], [.019,.016,.02,.015], [.75,-.45,1,.03]), "humps", [3]),
        new(new("vf-separated", [58,179,264,352], [.013,.018,.024,.02], [1,-.65,.45,-.3]), "humps", []),
        new(new("vf-edge-broad", [29,196,387], [.04,.055,.022], [.6,1,-.45]), "valley", []),
        new(new("vf-six", [42,88,154,213,282,368], [.015,.02,.014,.021,.018,.024], [1,-.45,.65,-.5,.3,.22]), "tilt", []),
        new(new("vf-noise", [],[],[]), "tilt", []),
        new(new("vf-coherent", [],[],[], Interference: true), "shelf", [])
    ];
}
