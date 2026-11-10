using System.Text.Json;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;

public sealed class IepeTests
{
    [Theory]
    [InlineData(-.001)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(.021)]
    public void InvalidCurrentCannotEnterSettings(double current) =>
        Assert.Throws<ArgumentException>(() => new VoltageInput("Dev1/ai0", InputCoupling.AC, excitationAmps: current));

    [Fact]
    public void ExcitationRequiresAcAndDeclaredDeviceSupport()
    {
        Assert.Throws<ArgumentException>(() => new SignalInputConditioning(InputCoupling.DC, .0021).Validate());
        var settings = new VoltageCaptureSettings("Dev1", [new("Dev1/ai0", InputCoupling.AC, excitationAmps: .0021)], 4096, 256);
        Assert.Throws<NotSupportedException>(() => VoltageDeviceCapabilities.LegacyPair.Validate(settings));
        new VoltageDeviceCapabilities(true, 4, 1000, 102400, null, "fixture", .0021).Validate(settings);
        Assert.Throws<NotSupportedException>(() => new VoltageDeviceCapabilities(true, 4, 1000, 102400, null, "fixture", .004).Validate(settings));
    }

    [Fact]
    public void LegacyChannelSerializationOmitsConditioningToPreserveH1Fingerprints()
    {
        var channel = SignalSetup.VoltagePair().Channels[0];
        Assert.DoesNotContain("\"Input\"", JsonSerializer.Serialize(channel));
        Assert.DoesNotContain("\"InputChannel\"", JsonSerializer.Serialize(channel));
    }

    [Fact]
    public void ActualHardwareConditioningMustMatchSnapshotAndDemoCannotClaimExcitation()
    {
        var pair = SignalSetup.VoltagePair();
        var setup = new SignalSetup(pair.Id, 2, pair.Channels.Select((c, i) => c with
        { InputChannel = $"Dev1/ai{i}", Input = new(InputCoupling.AC, .0021) }).ToArray());
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Hardware, "fixture", "test", 4096, 4096,
            [new("F", "Dev1/ai0", "V", "AC", 10, .0021), new("A", "Dev1/ai1", "V", "AC", 10, .0021)]);
        Assert.Equal(.0021, header.WithSetup(setup).Channels[1].ExcitationAmps);
        var wrong = new SignalSetup(pair.Id, 3, setup.Channels.Select(c => c with { Input = new(InputCoupling.AC, 0) }).ToArray());
        Assert.Throws<ArgumentException>(() => header.WithSetup(wrong));
        Assert.Throws<ArgumentException>(() => new SignalHeader(header.Id, header.StartedUtc, SignalOrigin.Simulation,
            header.Device, header.SerialNumber, 4096, 4096, header.Channels));
    }
}
