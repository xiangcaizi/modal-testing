using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed class SignalSetupEditorModel : INotifyPropertyChanged
{
    private readonly SignalSetup original;
    private SignalChannelSetupDraft selected;
    public SignalSetupEditorModel(SignalSetup setup, IReadOnlyList<string> physicalChannels, IReadOnlyList<string>? availableInputs = null)
    {
        original = setup;
        if (physicalChannels.Count != setup.Channels.Count) throw new ArgumentException("通道映射数量不一致。");
        AvailableInputs = availableInputs ?? physicalChannels.Where(c => !string.IsNullOrWhiteSpace(c)).ToArray();
        Channels = new(setup.Channels.Select((c, i) => new SignalChannelSetupDraft(c, physicalChannels[i], AvailableInputs)));
        Channels.CollectionChanged += (_, _) => { PropertyChanged?.Invoke(this, new(nameof(CanAdd))); PropertyChanged?.Invoke(this, new(nameof(CanRemove))); };
        selected = Channels[0];
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<SignalChannelSetupDraft> Channels { get; }
    public IReadOnlyList<string> AvailableInputs { get; }
    public bool CanAdd => Channels.Count < Math.Min(64, AvailableInputs.Count);
    public bool CanRemove => Channels.Count > 1;
    public void AddChannel()
    {
        if (!CanAdd) return;
        var input = AvailableInputs.FirstOrDefault(p => Channels.All(c => c.PhysicalChannel != p));
        if (input is null) return;
        var number = 1; while (Channels.Any(c => c.Name == $"通道 {number}")) number++;
        var channel = new SignalChannelSetup(Guid.NewGuid(), $"通道 {number}", "", MeasurementDirection.Unknown, SignalChannelRole.General);
        Channels.Add(new(channel, input, AvailableInputs)); SelectedChannel = Channels[^1];
    }
    public void RemoveChannel()
    { if (CanRemove) { var index = Channels.IndexOf(selected); Channels.RemoveAt(index); SelectedChannel = Channels[Math.Min(index, Channels.Count - 1)]; } }
    public void MoveChannel(int offset)
    { var index = Channels.IndexOf(selected); var target = index + offset; if (target >= 0 && target < Channels.Count) Channels.Move(index, target); }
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
    private readonly string? originalInput;
    private SignalSensorSnapshot? originalSensor;
    private Guid sensorId, componentId;
    private string name, point, sensorName, sensorModel, sensorSerial, component, physicalChannel;
    public SignalChannelSetupDraft(SignalChannelSetup setup, string physicalChannel, IReadOnlyList<string>? availableInputs = null)
    {
        channelId = setup.Id; originalInput = setup.InputChannel; name = setup.Name; point = setup.Point; Direction = setup.Direction; Role = setup.Role;
        originalSensor = setup.Sensor; sensorId = setup.Sensor?.SensorId ?? Guid.NewGuid(); componentId = setup.Sensor?.ComponentId ?? Guid.NewGuid();
        sensorName = setup.Sensor?.Name ?? ""; sensorModel = setup.Sensor?.Model ?? ""; sensorSerial = setup.Sensor?.SerialNumber ?? "";
        component = setup.Sensor?.Component ?? "单轴"; this.physicalChannel = physicalChannel;
        AvailableInputs = availableInputs ?? new[] { physicalChannel };
        Calibration = new(setup.Sensor?.Calibration ?? SignalCalibration.Voltage);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<string> AvailableInputs { get; }
    public string PhysicalChannel { get => physicalChannel; set => Set(ref physicalChannel, value ?? ""); }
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
            if (AvailableInputs.Count > 0 && !AvailableInputs.Contains(PhysicalChannel))
                throw new ArgumentException("请为此通道选择当前数据源的物理输入。");
            var calibration = Calibration.Snapshot(); SignalSensorSnapshot? sensor = null;
            if (calibration.Kind != SignalSensorKind.Voltage)
            {
                var revision = originalSensor is null || originalSensor.ComponentId != componentId ? 1
                    : originalSensor.Calibration == calibration ? originalSensor.CalibrationRevision : checked(originalSensor.CalibrationRevision + 1);
                sensor = new(sensorId, componentId, SensorName.Trim(), SensorModel.Trim(), SensorSerial.Trim(), Component.Trim(), revision, calibration);
            }
            var result = new SignalChannelSetup(channelId, Name.Trim(), Point.Trim(), Direction, Role, sensor,
                string.IsNullOrWhiteSpace(PhysicalChannel) ? originalInput : PhysicalChannel);
            result.Validate(); return result;
        }
        catch (ArgumentException e) { throw new ArgumentException($"{Name}：{e.Message}", e); }
    }
    private void Set(ref string field, string value, [CallerMemberName] string? name = null)
    { if (field != value) { field = value; PropertyChanged?.Invoke(this, new(name)); } }
}
