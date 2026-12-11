using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SensorCatalogChoice(SignalSensorSnapshot Sensor, string Binding)
{
    public Guid ComponentId => Sensor.ComponentId;
    public string Label => $"{Sensor.Name} · {Sensor.Component} · {Binding}";
}

public sealed class SignalSetupEditorModel : INotifyPropertyChanged
{
    private readonly SignalSetup original;
    private readonly SignalSensorCatalog originalCatalog;
    private SignalSensorCatalog catalog;
    private SignalChannelSetupDraft selected;
    private bool refreshing;
    private Guid? selectedComponentId;
    private readonly double iepeCurrentAmps;
    private readonly InputCoupling defaultCoupling;
    private readonly VoltageDeviceCapabilities? capabilities;
    public SignalSetupEditorModel(SignalSetup setup, IReadOnlyList<string> physicalChannels, IReadOnlyList<string>? availableInputs = null,
        SignalSensorCatalog? sensors = null, double iepeCurrentAmps = 0, InputCoupling defaultCoupling = InputCoupling.DC, double? inputRangeVolts = null,
        VoltageDeviceCapabilities? capabilities = null, string deviceStatus = "")
    {
        InputRangeSummary = inputRangeVolts is { } range ? $"本次输入量程 ±{range:G6} V（按设备能力配置）" : "连接并选择设备后显示输入量程";
        this.capabilities = capabilities; DeviceStatus = deviceStatus;
        original = setup; originalCatalog = catalog = sensors ?? SignalSensorCatalog.FromSetup(setup);
        this.iepeCurrentAmps = iepeCurrentAmps; this.defaultCoupling = defaultCoupling;
        catalog.ValidateBindings(setup);
        if (physicalChannels.Count != setup.Channels.Count) throw new ArgumentException("通道映射数量不一致。");
        AvailableInputs = availableInputs ?? physicalChannels.Where(c => !string.IsNullOrWhiteSpace(c)).ToArray();
        Channels = new(setup.Channels.Select((c, i) => new SignalChannelSetupDraft(c, physicalChannels[i], AvailableInputs, iepeCurrentAmps, defaultCoupling, capabilities)));
        foreach (var channel in Channels) channel.Edited += ChannelEdited;
        selected = Channels[0]; Refresh();
    }
    public string InputRangeSummary { get; }
    public string DeviceStatus { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<SignalChannelSetupDraft> Channels { get; }
    public ObservableCollection<SensorCatalogChoice> SensorChoices { get; } = [];
    public IReadOnlyList<string> AvailableInputs { get; }
    public bool CanAdd => Channels.Count < Math.Min(capabilities?.Supported == true ? capabilities.MaximumChannels : 64, AvailableInputs.Count);
    public bool CanRemove => Channels.Count > 1;
    public bool CanMoveUp => Channels.IndexOf(selected) > 0;
    public bool CanMoveDown => Channels.IndexOf(selected) < Channels.Count - 1;
    public Guid? SelectedComponentId
    {
        get => selectedComponentId;
        set { if (!refreshing) { selectedComponentId = value; NotifyCatalog(); } }
    }
    private SensorCatalogChoice? Chosen => SensorChoices.FirstOrDefault(c => c.ComponentId == selectedComponentId);
    private SignalChannelSetupDraft? Owner => Channels.FirstOrDefault(c => c.Calibration.UsesSensitivity && c.ComponentId == selectedComponentId);
    public bool CanBindSensor => Chosen is not null && Owner is null;
    public bool CanMoveSensor => Chosen is not null && Owner is not null && Owner != selected;
    public bool CanAddComponent => Chosen is not null;
    public string CatalogSummary => $"工程档案：{SensorChoices.Select(c => c.Sensor.SensorId).Distinct().Count()} 个传感器 / {SensorChoices.Count} 个分量；移除通道或解除绑定后档案保留。";
    public string CatalogSelectionDetails => SensorChoices.Count == 0 ? "档案为空。先在“通道设置”选择传感器类型，填写名称和灵敏度，即可建立档案。" : Chosen is not { } c ? "选择已有传感器分量后绑定；已被占用的分量可以明确移至当前通道。"
        : $"{c.Sensor.Model.DefaultIfBlank("型号未填")} · {c.Sensor.SerialNumber.DefaultIfBlank("序列号未填")} · 标定 v{c.Sensor.CalibrationRevision}：{c.Sensor.Calibration.Sensitivity:G7} {c.Sensor.Calibration.SensitivityLabel()} → {c.Sensor.Calibration.UnitLabel()}";
    public string ValidationSummary => Channels.Any(c => c.HasErrors) ? $"{Channels.Count(c => c.HasErrors)} 个通道需检查；点击应用会定位首个问题。" : $"{Channels.Count} 个通道配置有效。原始数据始终以 V 保存。";
    public SignalChannelSetupDraft SelectedChannel
    {
        get => selected;
        set { if (value is not null && Channels.Contains(value)) { selected = value; Notify(nameof(SelectedChannel)); Refresh(); } }
    }
    public void AddChannel()
    {
        if (!CanAdd) return;
        var input = AvailableInputs.FirstOrDefault(p => Channels.All(c => c.PhysicalChannel != p)); if (input is null) return;
        var number = 1; while (Channels.Any(c => c.Name == $"通道 {number}")) number++;
        var channel = new SignalChannelSetupDraft(new(Guid.NewGuid(), $"通道 {number}", "", MeasurementDirection.Unknown, SignalChannelRole.General), input, AvailableInputs, iepeCurrentAmps, defaultCoupling, capabilities);
        channel.Edited += ChannelEdited; Channels.Add(channel); SelectedChannel = channel;
    }
    public void RemoveChannel()
    {
        if (!CanRemove) return;
        Remember(selected); var index = Channels.IndexOf(selected); selected.Edited -= ChannelEdited;
        Channels.RemoveAt(index); SelectedChannel = Channels[Math.Min(index, Channels.Count - 1)];
    }
    public void MoveChannel(int offset)
    { var index = Channels.IndexOf(selected); var target = index + offset; if (target >= 0 && target < Channels.Count) { Channels.Move(index, target); Refresh(); } }
    public void NewSensor() { Remember(selected); selected.ReplaceSensor(); Refresh(); }
    public void DetachSensor() { Remember(selected); selected.LoadSensor(null); Refresh(); }
    public void BindSelectedSensor(bool move = false)
    {
        var choice = Chosen ?? throw new ArgumentException("请先选择传感器分量。");
        var owner = Owner;
        if (owner == selected) return;
        if (owner is not null && !move) throw new ArgumentException($"此分量已绑定到 {owner.Name}，请使用“移至当前通道”。");
        Remember(selected); if (owner is not null) Remember(owner);
        var sensor = CurrentCatalog().Components.Single(c => c.ComponentId == choice.ComponentId);
        if (owner is not null) owner.LoadSensor(null);
        selected.LoadSensor(sensor); Refresh();
    }
    public void AddSensorComponent()
    {
        var choice = Chosen ?? throw new ArgumentException("请先选择一个已有传感器。"); Remember(selected);
        var number = 1; var existing = CurrentCatalog().Components;
        while (existing.Any(c => c.SensorId == choice.Sensor.SensorId && c.Component == $"分量 {number}")) number++;
        selected.LoadSensor(choice.Sensor with { ComponentId = Guid.NewGuid(), Component = $"分量 {number}", CalibrationRevision = 1 }, newComponent: true);
        selected.Calibration.SensitivityText = ""; Refresh();
    }
    private void Remember(SignalChannelSetupDraft channel)
    {
        // Channel mapping/conditioning errors must not discard valid sensor edits when unbinding.
        // Invalid sensor fields still cannot replace the saved component.
        if (!channel.HasSensorErrors && channel.TrySensor() is { } sensor) catalog = catalog.Merge([sensor]);
    }
    private SignalSensorCatalog CurrentCatalog() => catalog.Merge(Channels.Select(c => c.TrySensor()).OfType<SignalSensorSnapshot>());
    public SignalSensorCatalog SnapshotCatalog() { _ = Snapshot(); return CurrentCatalog(); }
    public SignalSetup Snapshot()
    {
        Refresh();
        if (Channels.FirstOrDefault(c => c.HasErrors) is { } invalid)
        { SelectedChannel = invalid; throw new ArgumentException($"{invalid.Name}：{invalid.ErrorSummary}"); }
        var channels = Channels.Select(c => c.Snapshot()).ToArray();
        var sensors = CurrentCatalog();
        return channels.SequenceEqual(original.Channels) && sensors.Components.SequenceEqual(originalCatalog.Components)
            ? original : new(original.Id, checked(original.Revision + 1), channels);
    }
    private void ChannelEdited(SignalChannelSetupDraft source, string property)
    {
        if (refreshing) return;
        if (property is nameof(SignalChannelSetupDraft.SensorName) or nameof(SignalChannelSetupDraft.SensorModel) or nameof(SignalChannelSetupDraft.SensorSerial))
        {
            refreshing = true;
            try { foreach (var other in Channels.Where(c => c != source && c.SensorId == source.SensorId)) other.CopyIdentity(source); }
            finally { refreshing = false; }
        }
        Refresh();
    }
    private void Refresh()
    {
        if (refreshing) return; refreshing = true;
        try
        {
            foreach (var c in Channels)
            {
                var errors = new Dictionary<string, string>();
                if (Channels.Count(other => other.Name.Trim().Equals(c.Name.Trim(), StringComparison.OrdinalIgnoreCase)) > 1) errors[nameof(c.Name)] = "通道名称重复。";
                if (c.PhysicalChannel.Length > 0 && Channels.Count(other => other.PhysicalChannel.Equals(c.PhysicalChannel, StringComparison.OrdinalIgnoreCase)) > 1) errors[nameof(c.PhysicalChannel)] = "物理输入重复，请选择空闲输入。";
                if (c.Calibration.UsesSensitivity && Channels.Count(other => other.Calibration.UsesSensitivity && other.ComponentId == c.ComponentId) > 1) errors[nameof(c.Component)] = "传感器分量重复绑定。";
                if (c.Calibration.UsesSensitivity && Channels.Any(other => other != c && other.Calibration.UsesSensitivity && other.SensorId == c.SensorId && other.ComponentId != c.ComponentId && other.Component.Trim().Equals(c.Component.Trim(), StringComparison.OrdinalIgnoreCase))) errors[nameof(c.Component)] = "同一传感器的分量名称重复。";
                if (c.Calibration.UsesSensitivity && catalog.Components.Any(other => other.SensorId == c.SensorId && other.ComponentId != c.ComponentId && other.Component.Trim().Equals(c.Component.Trim(), StringComparison.OrdinalIgnoreCase) && Channels.All(ch => !ch.Calibration.UsesSensitivity || ch.ComponentId != other.ComponentId))) errors[nameof(c.Component)] = "与档案中其他分量名称重复。";
                c.SetExternalErrors(errors);
            }
            SignalSensorCatalog visible;
            try { visible = CurrentCatalog(); } catch (ArgumentException) { visible = catalog; }
            SensorChoices.Clear();
            foreach (var sensor in visible.Components)
            {
                var owner = Channels.FirstOrDefault(c => c.Calibration.UsesSensitivity && c.ComponentId == sensor.ComponentId);
                SensorChoices.Add(new(sensor, owner is null ? "未绑定" : $"已绑定 {owner.Name}"));
            }
            if (!SensorChoices.Any(c => c.ComponentId == selectedComponentId)) selectedComponentId = null;
        }
        finally { refreshing = false; }
        foreach (var property in new[] { nameof(CanAdd), nameof(CanRemove), nameof(CanMoveUp), nameof(CanMoveDown), nameof(ValidationSummary), nameof(CatalogSummary), nameof(SelectedComponentId) }) Notify(property);
        NotifyCatalog();
    }
    private void NotifyCatalog() { foreach (var p in new[] { nameof(CanBindSensor), nameof(CanMoveSensor), nameof(CanAddComponent), nameof(CatalogSelectionDetails) }) Notify(p); }
    private void Notify(string property) => PropertyChanged?.Invoke(this, new(property));
}

public sealed record SignalRoleChoice(SignalChannelRole Kind, string Label);
public sealed record SignalExcitationChoice(double Amps, string Label);
public sealed class SignalChannelSetupDraft : INotifyPropertyChanged, INotifyDataErrorInfo
{
    private readonly Guid channelId;
    private readonly string? originalInput;
    private SignalSensorSnapshot? originalSensor;
    private Guid sensorId, componentId;
    private string name, point, sensorName, sensorModel, sensorSerial, component, physicalChannel;
    private SignalChannelRole role;
    private MeasurementDirection direction;
    private readonly SignalInputConditioning? originalConditioning;
    private readonly IReadOnlyList<double> supportedCurrents;
    private readonly string powerAvailability;
    private InputCoupling coupling;
    private double excitationAmps;
    private Dictionary<string, string> externalErrors = [];
    public SignalChannelSetupDraft(SignalChannelSetup setup, string physicalChannel, IReadOnlyList<string>? availableInputs = null,
        double iepeCurrentAmps = 0, InputCoupling defaultCoupling = InputCoupling.DC, VoltageDeviceCapabilities? capabilities = null)
    {
        channelId = setup.Id; originalInput = setup.InputChannel; name = setup.Name; point = setup.Point; direction = setup.Direction; role = setup.Role;
        originalConditioning = setup.Input;
        supportedCurrents = capabilities?.IepeCurrents ?? (iepeCurrentAmps > 0 ? new[] { iepeCurrentAmps } : Array.Empty<double>());
        Couplings = capabilities?.Couplings ?? new[] { InputCoupling.DC, InputCoupling.AC };
        powerAvailability = capabilities?.IepeAvailability ?? "";
        coupling = setup.Input?.Coupling ?? defaultCoupling; excitationAmps = setup.Input?.ExcitationAmps ?? 0;
        // Keep an incompatible saved value visible; validation requires an explicit correction.
        CouplingChoices = Couplings.Contains(coupling) ? Couplings : Couplings.Append(coupling).ToArray();
        var choices = new List<SignalExcitationChoice> { new(0, "关闭（外部供电 / 普通电压）") };
        foreach (var current in supportedCurrents) choices.Add(new(current, $"内部 IEPE · {current * 1000:G4} mA"));
        if (excitationAmps > 0 && !supportedCurrents.Contains(excitationAmps)) choices.Add(new(excitationAmps, $"{excitationAmps * 1000:G4} mA（当前设备不可用）"));
        ExcitationChoices = choices.AsReadOnly();
        sensorId = setup.Sensor?.SensorId ?? Guid.NewGuid(); componentId = setup.Sensor?.ComponentId ?? Guid.NewGuid(); originalSensor = setup.Sensor;
        sensorName = setup.Sensor?.Name ?? ""; sensorModel = setup.Sensor?.Model ?? ""; sensorSerial = setup.Sensor?.SerialNumber ?? "";
        component = setup.Sensor?.Component ?? "单轴"; this.physicalChannel = physicalChannel;
        AvailableInputs = availableInputs ?? [physicalChannel]; Calibration = new(setup.Sensor?.Calibration ?? SignalCalibration.Voltage); Calibration.Edited += CalibrationEdited;
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    internal event Action<SignalChannelSetupDraft, string>? Edited;
    public Guid SensorId => sensorId;
    public Guid ComponentId => componentId;
    public IReadOnlyList<string> AvailableInputs { get; }
    public string PhysicalChannel { get => physicalChannel; set => Set(ref physicalChannel, value); }
    public IReadOnlyList<InputCoupling> Couplings { get; }
    public IReadOnlyList<InputCoupling> CouplingChoices { get; }
    public IReadOnlyList<SignalExcitationChoice> ExcitationChoices { get; }
    public bool CanSelectExcitation => ExcitationChoices.Count > 1;
    public InputCoupling Coupling { get => coupling; set { if (coupling != value) { coupling = value; Changed(nameof(Coupling)); } } }
    public double ExcitationAmps
    {
        get => excitationAmps;
        set
        {
            if (excitationAmps == value) return;
            excitationAmps = value;
            if (value > 0) Coupling = InputCoupling.AC;
            Changed(nameof(ExcitationAmps));
        }
    }
    public string InputSummary => $"{Coupling} · " + (ExcitationAmps == 0 ? "IEPE 关" : $"IEPE {ExcitationAmps * 1000:G4} mA");
    public string PowerHelp => supportedCurrents.Count > 0
        ? "仅对需要供电的 ICP/IEPE 传感器启用。自动使用 AC；开始采集后等待 5 秒，结束时关闭供电。"
        : powerAvailability.Length > 0 ? powerAvailability : "请先在信号采集页刷新并选择设备，再重新打开通道设置。";
    public SignalCalibrationDraft Calibration { get; private set; }
    public IReadOnlyList<SignalRoleChoice> Roles { get; } = [new(SignalChannelRole.General, "普通信号"), new(SignalChannelRole.Reference, "参考"), new(SignalChannelRole.Response, "响应")];
    public IReadOnlyList<DirectionOption> Directions { get; } = [new(MeasurementDirection.Unknown, "未设置"), new(MeasurementDirection.PositiveX, "+X"), new(MeasurementDirection.NegativeX, "−X"), new(MeasurementDirection.PositiveY, "+Y"), new(MeasurementDirection.NegativeY, "−Y"), new(MeasurementDirection.PositiveZ, "+Z"), new(MeasurementDirection.NegativeZ, "−Z")];
    public SignalChannelRole Role { get => role; set { if (role != value) { role = value; Changed(nameof(Role)); } } }
    public MeasurementDirection Direction { get => direction; set { if (direction != value) { direction = value; Changed(nameof(Direction)); } } }
    public string Name { get => name; set => Set(ref name, value); }
    public string Point { get => point; set => Set(ref point, value); }
    public string SensorName { get => sensorName; set => Set(ref sensorName, value); }
    public string SensorModel { get => sensorModel; set => Set(ref sensorModel, value); }
    public string SensorSerial { get => sensorSerial; set => Set(ref sensorSerial, value); }
    // Renaming an axis label must not create a different physical sensor component.
    public string Component { get => component; set => Set(ref component, value); }
    public string SensorSummary => Calibration.UsesSensitivity ? $"{SensorName.DefaultIfBlank("待填写")} · {Component}" : "未绑定 · 电压";
    public string DirectionLabel => Directions.FirstOrDefault(d => d.Kind == Direction)?.Label ?? "无效方向";
    public string RoleLabel => Roles.FirstOrDefault(r => r.Kind == Role)?.Label ?? "无效用途";
    public string CalibrationSummary => !Calibration.UsesSensitivity ? "V" : $"{Calibration.SensitivityText} {Calibration.SensitivityUnits.FirstOrDefault(u => u.Unit == Calibration.SensitivityUnit)?.Label}";
    public string ErrorSummary => string.Join(" ", Errors().Values.Distinct());
    public string RowState => HasErrors ? "需检查" : "有效";
    public bool HasErrors => Errors().Count != 0;
    internal bool HasSensorErrors => Errors().Keys.Any(p => p is nameof(SensorName) or nameof(Component) or nameof(SensorModel) or nameof(SensorSerial) or nameof(Calibration));
    public string? FirstErrorProperty => Errors().Keys.FirstOrDefault();
    public IEnumerable GetErrors(string? propertyName) => string.IsNullOrEmpty(propertyName) ? Errors().Values : Errors().TryGetValue(propertyName, out var error) ? new[] { error } : Array.Empty<string>();
    private Dictionary<string, string> Errors()
    {
        var result = new Dictionary<string, string>(externalErrors);
        foreach (var (property, value, required, label) in new[] {
            (nameof(Name), Name, true, "通道名称"), (nameof(Point), Point, false, "测点"),
            (nameof(SensorName), SensorName, Calibration.UsesSensitivity, "传感器名称"),
            (nameof(Component), Component, Calibration.UsesSensitivity, "分量 / 轴"),
            (nameof(SensorModel), SensorModel, false, "型号"), (nameof(SensorSerial), SensorSerial, false, "序列号") })
        {
            // A voltage snapshot has no sensor metadata; keep its hidden draft for a possible return,
            // but validate only fields that participate in the current configuration.
            if (!Calibration.UsesSensitivity && property is nameof(SensorName) or nameof(Component) or nameof(SensorModel) or nameof(SensorSerial)) continue;
            if (required && string.IsNullOrWhiteSpace(value)) result[property] = $"{label}不能为空。";
            else if (value.Length > 128) result[property] = $"{label}不能超过 128 字。";
            else if (value.Any(char.IsControl)) result[property] = $"{label}不能包含换行、制表符等控制字符。";
        }
        if (AvailableInputs.Count > 0 && !AvailableInputs.Contains(PhysicalChannel)) result[nameof(PhysicalChannel)] = "请选择当前数据源的物理输入。";
        if (Calibration.HasErrors) result[nameof(Calibration)] = string.Join(" ", Calibration.GetErrors(nameof(Calibration.SensitivityText)).Cast<string>());
        if (!VoltageInput.ValidExcitation(Coupling, ExcitationAmps)) result[nameof(Coupling)] = "启用 IEPE 时须选择 AC 耦合。";
        if (!Couplings.Contains(Coupling)) result[nameof(Coupling)] = "当前设备不支持此耦合方式，请重新选择。";
        if (ExcitationAmps != 0 && !supportedCurrents.Contains(ExcitationAmps))
            result[nameof(ExcitationAmps)] = "当前数据源不支持此 IEPE 电流；请选择支持的硬件或关闭供电。";
        return result;
    }
    internal void SetExternalErrors(Dictionary<string, string> errors) { externalErrors = errors; NotifyValidation(); }
    internal void CopyIdentity(SignalChannelSetupDraft source) { sensorName = source.SensorName; sensorModel = source.SensorModel; sensorSerial = source.SensorSerial; foreach (var p in new[] { nameof(SensorName), nameof(SensorModel), nameof(SensorSerial), nameof(SensorSummary) }) PropertyChanged?.Invoke(this, new(p)); }
    public void ReplaceSensor()
    {
        sensorId = Guid.NewGuid(); componentId = Guid.NewGuid(); originalSensor = null; sensorName = sensorModel = sensorSerial = ""; component = "单轴";
        if (Calibration.UsesSensitivity) Calibration.SensitivityText = "";
        NotifySensor();
    }
    internal void LoadSensor(SignalSensorSnapshot? sensor, bool newComponent = false)
    {
        originalSensor = newComponent ? null : sensor; sensorId = sensor?.SensorId ?? Guid.NewGuid(); componentId = sensor?.ComponentId ?? Guid.NewGuid();
        sensorName = sensor?.Name ?? ""; sensorModel = sensor?.Model ?? ""; sensorSerial = sensor?.SerialNumber ?? ""; component = sensor?.Component ?? "单轴";
        Calibration.Edited -= CalibrationEdited; Calibration = new(sensor?.Calibration ?? SignalCalibration.Voltage); Calibration.Edited += CalibrationEdited;
        NotifySensor();
    }
    private void NotifySensor() { foreach (var p in new[] { nameof(Calibration), nameof(SensorName), nameof(SensorModel), nameof(SensorSerial), nameof(Component) }) PropertyChanged?.Invoke(this, new(p)); Changed(nameof(SensorSummary)); }
    internal SignalSensorSnapshot? TrySensor() { try { return SensorSnapshot(); } catch (Exception e) when (e is ArgumentException or OverflowException) { return null; } }
    private SignalSensorSnapshot? SensorSnapshot()
    {
        var calibration = Calibration.Snapshot(); if (calibration.Kind == SignalSensorKind.Voltage) return null;
        var revision = originalSensor is null ? 1 : originalSensor.Calibration == calibration ? originalSensor.CalibrationRevision : checked(originalSensor.CalibrationRevision + 1);
        var result = new SignalSensorSnapshot(sensorId, componentId, SensorName.Trim(), SensorModel.Trim(), SensorSerial.Trim(), Component.Trim(), revision, calibration); result.Validate(); return result;
    }
    public SignalChannelSetup Snapshot()
    {
        if (HasErrors) throw new ArgumentException($"{Name}：{ErrorSummary}");
        // Null is the legacy DC/off default. An accepted AC default must survive changing devices or reopening.
        var conditioning = originalConditioning is null && Coupling == InputCoupling.DC && ExcitationAmps == 0
            ? null : new SignalInputConditioning(Coupling, ExcitationAmps);
        var result = new SignalChannelSetup(channelId, Name.Trim(), Point.Trim(), Direction, Role, SensorSnapshot(), string.IsNullOrWhiteSpace(PhysicalChannel) ? originalInput : PhysicalChannel, conditioning);
        result.Validate(); return result;
    }
    private void Set(ref string field, string value, [CallerMemberName] string? property = null) { value ??= ""; if (field != value) { field = value; Changed(property!); } }
    private void CalibrationEdited(object? sender, EventArgs e) => Changed(nameof(CalibrationSummary));
    private void Changed(string property) { PropertyChanged?.Invoke(this, new(property)); NotifyValidation(); Edited?.Invoke(this, property); }
    private void NotifyValidation()
    {
        foreach (var p in new[] { nameof(Name), nameof(Point), nameof(PhysicalChannel), nameof(SensorName), nameof(Component), nameof(SensorModel), nameof(SensorSerial), nameof(Calibration), nameof(Coupling), nameof(ExcitationAmps) }) ErrorsChanged?.Invoke(this, new(p));
        foreach (var p in new[] { nameof(HasErrors), nameof(ErrorSummary), nameof(RowState), nameof(SensorSummary), nameof(DirectionLabel), nameof(RoleLabel), nameof(CalibrationSummary), nameof(InputSummary) }) PropertyChanged?.Invoke(this, new(p));
    }
}

internal static class SignalTextDisplay
{
    internal static string DefaultIfBlank(this string text, string fallback) => string.IsNullOrWhiteSpace(text) ? fallback : text;
}
