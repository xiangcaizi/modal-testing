using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public static class H1ReadoutFixture
{
    public static SignalTransferSpectrum Spectrum(bool impact = false)
    {
        var source = SignalTransferFixture.Spectrum().Source;
        if (impact) source = source with { Impacts = new(new(10, 64), [0],
            new[] { 64L, 1088L, 2112L }.Select(t => new SignalImpactCandidate(t, 0, SignalImpactFlags.None, 0, 0,
                new string('B', 64), ImpactDecision.Accepted, "")).ToArray()) };
        return new(source, Enumerable.Range(0, 513).Select(k =>
        {
            if (k is 10 or 510) return new SpectralDensity(0, 1, Complex.Zero);
            var force = 1 + .01 * k;
            var h = k == 60 ? Complex.Zero : Complex.FromPolarCoordinates(1 + .01 * k, (k <= 100 ? 179 : -179) * Math.PI / 180);
            var response = k == 60 ? 1 : force * h.Magnitude * h.Magnitude / (.5 + .0005 * k);
            return new SpectralDensity(force, response, force * h);
        }));
    }
    public static ModalProject Project(bool impact = false)
    {
        var input = new SignalTransferInput(Spectrum(impact), 80, 140);
        var measurement = new Measurement(MeasurementDefinition.Unspecified(),
            new(input.Response, view: new(80, 140, CurveKind.Magnitude), signalTransfer: input));
        return new([measurement], measurement.Definition.Id);
    }
}
