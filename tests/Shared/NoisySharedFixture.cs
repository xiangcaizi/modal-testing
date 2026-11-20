using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

/// <summary>Analytical development fixture only. Synthetic spectral covariance, not a hardware accuracy claim.</summary>
public static class NoisySharedFixture
{
    public static readonly double[] Frequencies = [70, 145, 152, 240];
    public static readonly double[] Damping = [.012, .018, .014, .02];
    private static readonly double[][] Gains = [[1, .7, -.4, .12], [.4, -.3, .8, .06]];
    public static Complex Truth(int channel, double f)
    {
        var h = new Complex(1e-9, 0);
        for (var j = 0; j < Frequencies.Length; j++) h += 1e-7 * Gains[channel][j] / new Complex(1 - Math.Pow(f / Frequencies[j], 2), 2 * Damping[j] * f / Frequencies[j]);
        return h;
    }
    public static Measurement[] Create(double noise = .003, int seed = 7, int averages = 64, bool onlyNoise = false, double narrowInterference = 0, bool sharedNoise = false, double interferenceDamping = .0001)
    {
        var header = SignalTransferFixture.Header();
        var options = SignalTransferFixture.Options(header, 2048L * averages) with { SegmentLength = 2048 };
        return Enumerable.Range(0, 2).Select(c =>
        {
            var random = new Random(seed + (sharedNoise ? 0 : 7919 * c));
            double Gaussian() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            var spectrum = new SignalTransferSpectrum(new(header, new(options.SampleCount, header.StartedUtc.AddSeconds(options.SampleCount / header.ActualRateHz), SignalCompletion.Stopped, ""),
                options, c, new string((char)('A' + c), 64), 0, 0), Enumerable.Range(0, 1025).Select(k =>
            {
                var f = .5 * k; var std = 1e-6 * noise * (c == 0 && f is >= 130 and <= 165 ? 20 : 1);
                var measured = (onlyNoise ? Complex.Zero : Truth(c, f)) + std / Math.Sqrt(2) * new Complex(Gaussian(), Gaussian());
                if (narrowInterference > 0) measured += narrowInterference * (c == 0 ? 1 : .6) / new Complex(1 - Math.Pow(f / 180, 2), 2 * interferenceDamping * f / 180);
                var omega2 = Math.Pow(2 * Math.PI * f, 2); var h = -omega2 * measured;
                return new SpectralDensity(1, h.Magnitude * h.Magnitude + averages * Math.Pow(omega2 * std, 2), h);
            }));
            var input = new SignalTransferInput(spectrum, 20, 400);
            return new Measurement(new(Guid.Parse($"20000000-0000-0000-0000-{c + 1:D12}"), $"P{c + 1}", new($"P{c + 1}", MeasurementDirection.PositiveZ), new("F1", MeasurementDirection.PositiveZ)),
                new(input.Response, view: new(20, 400, CurveKind.Magnitude), signalTransfer: input));
        }).ToArray();
    }
    public static AdvancedSharedModalInput Input(double noise = .003, int seed = 7) => new(Create(noise, seed), new(20, 400, 4, 20), true);
}
