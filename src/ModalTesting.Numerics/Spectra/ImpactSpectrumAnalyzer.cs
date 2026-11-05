using System.Numerics;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Numerics.Spectra;

public sealed class ImpactSpectrumAnalyzer
{
    public SpectralAnalysis Analyze(AcquisitionSession session, SpectralOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        var records = SpectralAnalysis.AcceptedInputs(session);
        var n = records[0].Settings.SampleCount;
        var fs = records[0].Settings.SampleRateHz;
        var window = Enumerable.Range(0, n).Select(i => options.Window == SpectralWindow.Rectangular
            ? 1d : .5 - .5 * Math.Cos(2 * Math.PI * i / n)).ToArray();
        var normalisation = fs * window.Sum(w => w * w);
        var spectra = new SpectralDensity[n / 2 + 1];
        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var force = record.Samples.Select(s => record.Settings.Force.ToSi(s.ForceVolts)).ToArray();
            var response = record.Samples.Select(s => record.Settings.Response.ToSi(s.ResponseVolts)).ToArray();
            var forceMean = options.RemovePreTriggerMean ? force.Take(record.Settings.PreTriggerSamples).Average() : 0;
            var responseMean = options.RemovePreTriggerMean ? response.Take(record.Settings.PreTriggerSamples).Average() : 0;
            for (var i = 0; i < n; i++) { force[i] = (force[i] - forceMean) * window[i]; response[i] = (response[i] - responseMean) * window[i]; }
            var f = FourierTransform.Forward(force, cancellationToken);
            var a = FourierTransform.Forward(response, cancellationToken);
            for (var k = 0; k < spectra.Length; k++)
            {
                // DC and (only for even N) Nyquist have no distinct negative-frequency partner.
                var factor = (k == 0 || (n % 2 == 0 && k == n / 2) ? 1d : 2d) / normalisation / records.Length;
                var old = spectra[k];
                spectra[k] = new(old.Force + (f[k].Real * f[k].Real + f[k].Imaginary * f[k].Imaginary) * factor,
                    old.Response + (a[k].Real * a[k].Real + a[k].Imaginary * a[k].Imaginary) * factor,
                    old.Cross + Complex.Conjugate(f[k]) * a[k] * factor);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new SpectralAnalysis(session, options, spectra);
    }
}
