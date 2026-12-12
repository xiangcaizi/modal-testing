using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public static class H1BandFixture
{
    public static SignalTransferSpectrum EmptyPlotSpectrum(bool impact, string state)
    {
        var source = H1ReadoutFixture.Spectrum(impact).Source;
        return new(source, Enumerable.Range(0, 513).Select(k => state switch
        {
            "force" => new SpectralDensity(0, 1, Complex.Zero),
            "response" => new SpectralDensity(1, 0, Complex.Zero),
            "phase" => new SpectralDensity(1, 1, Complex.Zero),
            "partial" => k is >= 100 and <= 140 ? new SpectralDensity(1, 4, new Complex(2, 0)) : new SpectralDensity(0, 0, Complex.Zero),
            _ => throw new ArgumentException("Unknown generated spectrum state")
        }));
    }
    public static SignalTransferSpectrum Spectrum(bool impact = false, bool singleAverage = false)
    {
        var source = H1ReadoutFixture.Spectrum(impact).Source;
        if (singleAverage)
            source = impact ? source with { Impacts = new(source.Impacts!.Settings, source.Impacts.Responses, source.Impacts.Candidates.Take(1).ToArray()) }
                : source with { Options = source.Options with { SampleCount = 1024 } };
        // Exact band coherences at 80..83 Hz: 0, .2, .8, 1. Missing values are distinct from zero.
        return new(source, Enumerable.Range(0, 513).Select(k => k is 79 or 84 ? new SpectralDensity(0, 1, Complex.Zero)
            : new SpectralDensity(1, 1, new Complex(Math.Sqrt(k is >= 90 and <= 121
                ? new[] { 0, .2, .8, 1 }[(k - 90) % 4] : k switch { 80 => 0, 81 => .2, 82 => .8, _ => 1 }), 0))));
    }
    public static ModalProject Project(bool impact = false, bool singleAverage = false)
    {
        var input = new SignalTransferInput(Spectrum(impact, singleAverage), 90, 121);
        var m = new Measurement(MeasurementDefinition.Unspecified(), new(input.Response, view: new(90, 121, CurveKind.Magnitude), signalTransfer: input));
        return new([m], m.Definition.Id);
    }
}
