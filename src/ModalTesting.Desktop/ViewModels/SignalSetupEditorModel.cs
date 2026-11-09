using System.ComponentModel;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed class SignalSetupEditorModel : INotifyPropertyChanged
{
    private readonly SignalSetup original;
    private SignalChannelSetupDraft selected;
    public SignalSetupEditorModel(SignalSetup setup, IReadOnlyList<string> physicalChannels)
    {
        original = setup;
        if (physicalChannels.Count != setup.Channels.Count) throw new ArgumentException("通道映射数量不一致。");
        Channels = setup.Channels.Select((c, i) => new SignalChannelSetupDraft(c, physicalChannels[i])).ToArray();
        selected = Channels[0];
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<SignalChannelSetupDraft> Channels { get; }
    public SignalChannelSetupDraft SelectedChannel
    {
        get => selected;
        set { if (value is not null && Channels.Contains(value)) { selected = value; PropertyChanged?.Invoke(this, new(nameof(SelectedChannel))); } }
    }
    public SignalSetup Snapshot()
    {
        var channels = Channels.Select(c => c.Snapshot()).ToArray();
        return channels.SequenceEqual(original.Channels) ? original : new(original.Id, checked(original.Revision + 1), channels);
    }
}

public sealed record SignalRoleChoice(SignalChannelRole Kind, string Label);
public sealed class SignalChannelSetupDraft : INotifyPropertyChanged
{
    private readonly Guid channelId;
    private SignalSensorSnapshot? originalSensor;
    private Guid sensorId, componentId;
    private string name, point, sensorName, sensorModel, sensorSerial, component;
    public SignalChannelSetupDraft(SignalChannelSetup setup, string physicalChannel)
    {
        channelId = setup.Id; name = setup.Name; point = setup.Point; Direction = setup.Direction; Role = setup.Role;
        originalSensor = setup.Sensor; sensorId = setup.Sensor?.SensorId ?? Guid.NewGuid(); componentId = setup.Sensor?.ComponentId ?? Guid.NewGuid();
        sensorName = setup.Sensor?.Name ?? ""; sensorModel = setup.Sensor?.Model ?? ""; sensorSerial = setup.Sensor?.SerialNumber ?? "";
        component = setup.Sensor?.Component ?? "单轴"; PhysicalChannel = string.IsNullOrWhiteSpace(physicalChannel) ? "尚未选择物理通道" : physicalChannel;
        Calibration = new(setup.Sensor?.Calibration ?? SignalCalibration.Voltage);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string PhysicalChannel { get; }
    public SignalCalibrationDraft Calibration { get; }
    public IReadOnlyList<SignalRoleChoice> Roles { get; } = [new(SignalChannelRole.General, "普通信号"), new(SignalChannelRole.Reference, "参考"), new(SignalChannelRole.Response, "响应")];
    public IReadOnlyList<DirectionOption> Directions { get; } = [new(MeasurementDirection.Unknown, "未设置"),
        new(MeasurementDirection.PositiveX, "+X"), new(MeasurementDirection.NegativeX, "−X"),
        new(MeasurementDirection.PositiveY, "+Y"), new(MeasurementDirection.NegativeY, "−Y"),
        new(MeasurementDirection.PositiveZ, "+Z"), new(MeasurementDirection.NegativeZ, "−Z")];
    public SignalChannelRole Role { get; set; }
    public MeasurementDirection Direction { get; set; }
    public string Name { get => name; set => Set(ref name, value); }
    public string Point { get => point; set => Set(ref point, value); }
    public string SensorName { get => sensorName; set => Set(ref sensorName, value); }
    public string SensorModel { get => sensorModel; set => Set(ref sensorModel, value); }
    public string SensorSerial { get => sensorSerial; set => Set(ref sensorSerial, value); }
    public string Component
    {
        get => component;
        set { if (component != value) { Set(ref component, value); componentId = Guid.NewGuid(); } }
    }
    public void ReplaceSensor()
    {
        sensorId = Guid.NewGuid(); componentId = Guid.NewGuid(); originalSensor = null;
        SensorName = SensorModel = SensorSerial = ""; Component = "单轴";
        if (Calibration.UsesSensitivity) Calibration.SensitivityText = "";
    }
    public SignalChannelSetup Snapshot()
    {
        try
        {
            var calibration = Calibration.Snapshot(); SignalSensorSnapshot? sensor = null;
            if (calibration.Kind != SignalSensorKind.Voltage)
            {
                var revision = originalSensor is null || originalSensor.ComponentId != componentId ? 1
                    : originalSensor.Calibration == calibration ? originalSensor.CalibrationRevision : checked(originalSensor.CalibrationRevision + 1);
                sensor = new(sensorId, componentId, SensorName.Trim(), SensorModel.Trim(), SensorSerial.Trim(), Component.Trim(), revision, calibration);
            }
            var result = new SignalChannelSetup(channelId, Name.Trim(), Point.Trim(), Direction, Role, sensor);
            result.Validate(); return result;
        }
        catch (ArgumentException e) { throw new ArgumentException($"{Name}：{e.Message}", e); }
    }
    private void Set(ref string field, string value, [CallerMemberName] string? name = null)
    { if (field != value) { field = value; PropertyChanged?.Invoke(this, new(name)); } }
}
