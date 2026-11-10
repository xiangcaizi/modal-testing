using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition;

public enum SimulationScenario { SingleImpact, DoubleImpact, Overload, NoImpact, TwoModes }

/// <summary>Deterministic half-sine force and a 120 Hz, 2% damped, 2 kg oscillator. No hardware I/O.</summary>
public sealed class SimulatedImpactSource : IAcquisitionSource
{
    public const string Algorithm = "simulated-impact-v1";
    private readonly SimulationScenario scenario;
    private readonly bool paced;
    private readonly int blockSize;
    public SimulatedImpactSource(AcquisitionSettings settings, SimulationScenario scenario = SimulationScenario.SingleImpact,
        bool paced = true, int blockSize = 128)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!Enum.IsDefined(scenario) || blockSize is < 1 or > 4096) throw new ArgumentException("模拟场景或块长度无效。");
        Settings = settings; this.scenario = scenario; this.paced = paced; this.blockSize = blockSize;
    }
    public AcquisitionSettings Settings { get; }
    public CaptureOrigin Origin => CaptureOrigin.Simulation;
    public string Description => scenario == SimulationScenario.TwoModes
        ? "simulated-two-mode-v1 / TwoModes / 120 Hz, 2%, 2 kg + 180 Hz, 1.5%, 1.5 kg"
        : $"{Algorithm} / {scenario} / 120 Hz, 2%, 2 kg";

    public async IAsyncEnumerable<SampleBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var fs = Settings.SampleRateHz;
        var impactStart = Settings.PreTriggerSamples + fs / 4;
        var pulseSamples = Math.Max(2, (int)Math.Round(.004 * fs));
        var secondStart = impactStart + (int)Math.Round(.03 * fs);
        var total = impactStart + Settings.SampleCount + fs / 10;
        var dt = 1d / fs;
        const double mass = 2, damping = .02;
        var wn = 2 * Math.PI * 120; var wd = wn * Math.Sqrt(1 - damping * damping);
        var stiffness = mass * wn * wn; var viscous = 2 * damping * mass * wn;
        var decay = Math.Exp(-damping * wn * dt); var sine = Math.Sin(wd * dt); var cosine = Math.Cos(wd * dt);
        double displacement = 0, velocity = 0;
        var extra = scenario == SimulationScenario.TwoModes ? new Oscillator(180, .015, 1.5, dt) : null;
        var amplitude = scenario == SimulationScenario.Overload ? Settings.Force.ToSi(Settings.Force.RangeVolts) * 1.5 : 100;
        double Pulse(int offset) => offset >= 0 && offset < pulseSamples ? Math.Sin(Math.PI * (offset + .5) / pulseSamples) : 0;
        for (var index = 0; index < total; index += blockSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var samples = new VoltageSample[Math.Min(blockSize, total - index)];
            for (var j = 0; j < samples.Length; j++)
            {
                var n = index + j;
                var force = scenario == SimulationScenario.NoImpact ? 0 : amplitude * (Pulse(n - impactStart) +
                    (scenario == SimulationScenario.DoubleImpact ? .75 * Pulse(n - secondStart) : 0));
                var acceleration = (force - viscous * velocity - stiffness * displacement) / mass + (extra?.Step(force) ?? 0);
                samples[j] = new(Math.Clamp(force * Settings.Force.VoltsPerUnit, -Settings.Force.RangeVolts, Settings.Force.RangeVolts),
                    Math.Clamp(acceleration * Settings.Response.VoltsPerUnit, -Settings.Response.RangeVolts, Settings.Response.RangeVolts));
                // Exact state transition for force held constant over this sample interval.
                var equilibrium = force / stiffness; var relative = displacement - equilibrium;
                displacement = equilibrium + decay * (relative * (cosine + damping * wn / wd * sine) + velocity / wd * sine);
                velocity = decay * (velocity * (cosine - damping * wn / wd * sine) - relative * wn * wn / wd * sine);
            }
            if (paced) await Task.Delay(TimeSpan.FromSeconds(samples.Length / (double)fs), cancellationToken).ConfigureAwait(false);
            yield return new SampleBlock(index, samples);
        }
    }
    private sealed class Oscillator(double frequency, double damping, double mass, double dt)
    {
        private double displacement, velocity;
        public double Step(double force)
        {
            var wn = 2 * Math.PI * frequency; var wd = wn * Math.Sqrt(1 - damping * damping);
            var stiffness = mass * wn * wn; var viscous = 2 * damping * mass * wn;
            var decay = Math.Exp(-damping * wn * dt); var sine = Math.Sin(wd * dt); var cosine = Math.Cos(wd * dt);
            var acceleration = (force - viscous * velocity - stiffness * displacement) / mass;
            var equilibrium = force / stiffness; var relative = displacement - equilibrium;
            displacement = equilibrium + decay * (relative * (cosine + damping * wn / wd * sine) + velocity / wd * sine);
            velocity = decay * (velocity * (cosine - damping * wn / wd * sine) - relative * wn * wn / wd * sine);
            return acceleration;
        }
    }
}
