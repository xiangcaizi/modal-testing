using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.Tests;

public sealed class SimulationReplayTests
{
    [Theory]
    [InlineData(SimulationScenario.SingleImpact, false, false)]
    [InlineData(SimulationScenario.DoubleImpact, false, true)]
    [InlineData(SimulationScenario.Overload, true, false)]
    [InlineData(SimulationScenario.TwoModes, false, false)]
    public async Task ScenariosHaveExpectedReviewHintsAndImmutableReplay(SimulationScenario scenario, bool overload, bool doubleImpact)
    {
        var recorder = new ImpactRecorder();
        var record = await recorder.CaptureAsync(new SimulatedImpactSource(AcquisitionSettings.Default, scenario, false, 31));
        Assert.Equal(overload, record.HasOverload); Assert.Equal(doubleImpact, record.HasPossibleDoubleImpact);
        var replay = await recorder.CaptureAsync(new RecordReplaySource(record, false, 17));
        Assert.Equal(record.Samples, replay.Samples); Assert.Equal(record.Settings, replay.Settings);
        Assert.Equal(CaptureOrigin.Replay, replay.Origin); Assert.Equal(0, replay.StartSample);
        Assert.Equal(record.HasOverload, replay.HasOverload); Assert.Equal(record.HasPossibleDoubleImpact, replay.HasPossibleDoubleImpact);
        var repeat = await recorder.CaptureAsync(new SimulatedImpactSource(AcquisitionSettings.Default, scenario, false, 4096));
        Assert.Equal(record.Samples, repeat.Samples);
    }

    [Fact]
    public async Task NoImpactNeverCreatesARecord()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => new ImpactRecorder().CaptureAsync(
            new SimulatedImpactSource(AcquisitionSettings.Default, SimulationScenario.NoImpact, false)));
    }

    [Fact]
    public async Task SyntheticRingDownHasIndependentFrequencyDampingAndInitialAccelerationChecks()
    {
        var defaults = AcquisitionSettings.Default;
        var settings = new AcquisitionSettings(12288, 12288, 256, 5, defaults.Force, defaults.Response);
        var record = await new ImpactRecorder().CaptureAsync(new SimulatedImpactSource(settings, paced: false));
        var firstForce = Enumerable.Range(0, record.Samples.Count).First(i => record.Samples[i].ForceVolts > 0);
        var first = record.Samples[firstForce];
        Assert.Equal(settings.Force.ToSi(first.ForceVolts) / 2, settings.Response.ToSi(first.ResponseVolts), 12);
        var lastForce = Enumerable.Range(0, record.Samples.Count).Last(i => record.Samples[i].ForceVolts > 0);
        var peaks = new List<(double Index, double Value)>();
        for (var i = lastForce + 2; i < record.Samples.Count - 1 && peaks.Count < 21; i++)
        {
            var a = record.Samples[i - 1].ResponseVolts; var b = record.Samples[i].ResponseVolts; var c = record.Samples[i + 1].ResponseVolts;
            if (b > 0 && b > a && b >= c)
            {
                var offset = .5 * (a - c) / (a - 2 * b + c);
                peaks.Add((i + offset, b - .25 * (a - c) * offset));
            }
        }
        Assert.Equal(21, peaks.Count);
        var fd = 20 * settings.SampleRateHz / (peaks[^1].Index - peaks[0].Index);
        var delta = Math.Log(peaks[0].Value / peaks[^1].Value) / 20;
        var zeta = delta / Math.Sqrt(4 * Math.PI * Math.PI + delta * delta);
        Assert.InRange(fd / Math.Sqrt(1 - zeta * zeta), 119.98, 120.02);
        Assert.InRange(zeta, .01998, .02002);
    }

    [Fact]
    public async Task PacedSourceHonorsPreCancelledToken()
    {
        using var stop = new CancellationTokenSource(); stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ImpactRecorder().CaptureAsync(
            new SimulatedImpactSource(AcquisitionSettings.Default), cancellationToken: stop.Token));
    }
}
