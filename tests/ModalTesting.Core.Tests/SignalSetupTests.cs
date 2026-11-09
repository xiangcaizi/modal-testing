using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;

public sealed class SignalSetupTests
{
    [Fact]
    public void ConfigurationCopiesItsCollectionsAndResolvesCalibrationByIdentityAfterReordering()
    {
        var original = SignalSetup.VoltagePair();
        var force = new SignalCalibration(SignalSensorKind.Force, 10, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton);
        var first = original.Channels[0] with { Sensor = new(Guid.NewGuid(), Guid.NewGuid(), "Hammer", "", "", "单轴", 1, force) };
        var channels = new[] { original.Channels[1], first };
        var setup = new SignalSetup(original.Id, 2, channels); channels[1] = original.Channels[0];
        var routes = new[] { new SignalChannelRoute(first.Id, "Dev1/ai1"), new(original.Channels[1].Id, "Dev1/ai0") };
        var config = new SignalCaptureConfiguration(setup, routes); routes[0] = new(Guid.NewGuid(), "other");
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "fixture", "test", 4096, 4096,
            [new("Force", "Dev1/ai1", "V", "DC", 10, 0), new("Voltage", "Dev1/ai0", "V", "DC", 10, 0)], config);
        Assert.Equal(force, header.RecordedCalibration(0)); Assert.Equal(SignalCalibration.Voltage, header.RecordedCalibration(1));
        Assert.Equal(first, config.ForPhysicalChannel("Dev1/ai1"));
    }

    [Theory]
    [InlineData("id")] [InlineData("name")] [InlineData("component")] [InlineData("calibration")] [InlineData("enum")]
    public void InvalidOrAmbiguousBindingsAreRejected(string defect)
    {
        var pair = SignalSetup.VoltagePair(); var channels = pair.Channels.ToArray();
        var sensor = new SignalSensorSnapshot(Guid.NewGuid(), Guid.NewGuid(), "Sensor", "", "", "X", 1,
            new(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G));
        channels[0] = channels[0] with { Sensor = sensor };
        channels[1] = defect switch
        {
            "id" => channels[1] with { Id = channels[0].Id }, "name" => channels[1] with { Name = " " + channels[0].Name },
            "component" => channels[1] with { Sensor = sensor },
            "calibration" => channels[1] with { Sensor = sensor with { ComponentId = Guid.NewGuid(), Calibration = sensor.Calibration with { Sensitivity = 0 } } },
            _ => channels[1] with { Role = (SignalChannelRole)999 }
        };
        Assert.Throws<ArgumentException>(() => new SignalSetup(pair.Id, 2, channels));
    }

    [Theory]
    [InlineData("physical")] [InlineData("logical")] [InlineData("missing")]
    public void IncompleteOrDuplicatePhysicalRoutesAreRejected(string defect)
    {
        var pair = SignalSetup.VoltagePair();
        var routes = new[] { new SignalChannelRoute(pair.Channels[0].Id, "Dev1/ai0"), new(pair.Channels[1].Id, "Dev1/ai1") };
        routes[1] = defect switch { "physical" => routes[1] with { PhysicalChannel = routes[0].PhysicalChannel },
            "logical" => routes[1] with { ChannelId = routes[0].ChannelId }, _ => routes[1] with { ChannelId = Guid.NewGuid() } };
        Assert.Throws<ArgumentException>(() => new SignalCaptureConfiguration(pair, routes));
    }
}
