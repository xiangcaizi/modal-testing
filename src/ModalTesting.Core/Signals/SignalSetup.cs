using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Signals;

public enum SignalChannelRole { General, Reference, Response }

/// <summary>Input conditioning belongs to the channel, independently of sensor calibration.</summary>
public sealed record SignalInputConditioning(InputCoupling Coupling, double ExcitationAmps = 0)
{
    public void Validate()
    {
        if (!VoltageInput.ValidExcitation(Coupling, ExcitationAmps))
            throw new ArgumentException("输入耦合或激励电流无效；启用 IEPE 须用 AC 耦合。");
    }
}

public sealed record SignalSensorSnapshot(Guid SensorId, Guid ComponentId, string Name, string Model,
    string SerialNumber, string Component, int CalibrationRevision, SignalCalibration Calibration)
{
    public void Validate()
    {
        if (SensorId == Guid.Empty || ComponentId == Guid.Empty || CalibrationRevision < 1 ||
            !SignalChannelSetup.Text(Name, true) || !SignalChannelSetup.Text(Model) || !SignalChannelSetup.Text(SerialNumber) ||
            !SignalChannelSetup.Text(Component, true) || Calibration is null || Calibration.Kind == SignalSensorKind.Voltage)
            throw new ArgumentException("传感器身份、名称、分量或标定版本无效。");
        Calibration.Validate();
    }
}

public sealed record SignalChannelSetup(Guid Id, string Name, string Point, MeasurementDirection Direction,
    SignalChannelRole Role, SignalSensorSnapshot? Sensor = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? InputChannel = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SignalInputConditioning? Input = null)
{
    internal static bool Text(string? text, bool required = false) => text is not null && text.Length <= 128 &&
        !text.Any(char.IsControl) && (!required || !string.IsNullOrWhiteSpace(text));
    public void Validate()
    {
        if (Id == Guid.Empty || !Text(Name, true) || !Text(Point) || !Enum.IsDefined(Direction) || !Enum.IsDefined(Role))
            throw new ArgumentException("通道身份、名称、测点、方向或用途无效。");
        if (InputChannel is not null && (string.IsNullOrWhiteSpace(InputChannel) || InputChannel.Length > 256 || InputChannel.Any(char.IsControl)))
            throw new ArgumentException("通道的物理输入标识无效。");
        Sensor?.Validate();
        Input?.Validate();
    }
}

/// <summary>Immutable configuration for future recordings; independent of device aliases and sample order.</summary>
public sealed class SignalSetup
{
    public SignalSetup(Guid id, int revision, IReadOnlyList<SignalChannelSetup> channels)
    {
        if (id == Guid.Empty || revision < 1 || channels is null || channels.Count is < 1 or > 64 || channels.Any(c => c is null))
            throw new ArgumentException("采集配置须有有效身份、版本及 1—64 个通道。");
        foreach (var channel in channels) channel.Validate();
        if (channels.Select(c => c.Id).Distinct().Count() != channels.Count ||
            channels.Select(c => c.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != channels.Count)
            throw new ArgumentException("通道身份和名称不能重复。");
        var sensors = channels.Where(c => c.Sensor is not null).Select(c => c.Sensor!).ToArray();
        var mapped = channels.Where(c => c.InputChannel is not null).Select(c => c.InputChannel!).ToArray();
        if (mapped.Distinct(StringComparer.OrdinalIgnoreCase).Count() != mapped.Length) throw new ArgumentException("物理输入不能重复分配。");
        if (sensors.Select(s => s.ComponentId).Distinct().Count() != sensors.Length)
            throw new ArgumentException("同一传感器分量不能重复绑定到多个通道。");
        foreach (var sensor in sensors.GroupBy(s => s.SensorId))
            if (sensor.Select(s => (s.Name, s.Model, s.SerialNumber)).Distinct().Count() != 1)
                throw new ArgumentException("同一传感器的身份信息不一致。");
        Id = id; Revision = revision; Channels = Array.AsReadOnly(channels.ToArray());
    }
    public Guid Id { get; }
    public int Revision { get; }
    public IReadOnlyList<SignalChannelSetup> Channels { get; }
    public static SignalSetup VoltagePair() => VoltageChannels(2);
    public static SignalSetup VoltageChannels(int count) => new(Guid.NewGuid(), 1,
        Enumerable.Range(1, count).Select(i => new SignalChannelSetup(Guid.NewGuid(), $"通道 {i}", "", MeasurementDirection.Unknown, SignalChannelRole.General, null)).ToArray());
}

public sealed record SignalChannelRoute(Guid ChannelId, string PhysicalChannel);

/// <summary>Actual logical-to-physical assignment frozen into one recording, with its configuration.</summary>
public sealed class SignalCaptureConfiguration
{
    public SignalCaptureConfiguration(SignalSetup setup, IReadOnlyList<SignalChannelRoute> routes)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (routes is null || routes.Count != setup.Channels.Count || routes.Any(r => r is null ||
            string.IsNullOrWhiteSpace(r.PhysicalChannel) || r.PhysicalChannel.Length > 256 || r.PhysicalChannel.Any(char.IsControl)) ||
            routes.Select(r => r.ChannelId).Distinct().Count() != routes.Count ||
            routes.Select(r => r.PhysicalChannel).Distinct(StringComparer.Ordinal).Count() != routes.Count ||
            routes.Any(r => !setup.Channels.Any(c => c.Id == r.ChannelId)))
            throw new ArgumentException("记录的通道映射缺失、重复或不属于采集配置。");
        Setup = setup; Routes = Array.AsReadOnly(routes.ToArray());
        if (routes.Any(r => setup.Channels.Single(c => c.Id == r.ChannelId).InputChannel is { } input && input != r.PhysicalChannel))
            throw new ArgumentException("记录中的物理映射与通道绑定不一致。");
    }
    public SignalSetup Setup { get; }
    public IReadOnlyList<SignalChannelRoute> Routes { get; }
    public SignalChannelSetup ForPhysicalChannel(string physical) => Setup.Channels.Single(c => c.Id == Routes.Single(r => r.PhysicalChannel == physical).ChannelId);
}
