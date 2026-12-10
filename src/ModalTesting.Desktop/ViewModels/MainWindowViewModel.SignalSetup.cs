using ModalTesting.Core.Signals;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public SignalSetup SignalCaptureSetup { get; private set; } = SignalSetup.VoltagePair();
    public SignalSensorCatalog SignalSensors { get; private set; } = SignalSensorCatalog.Empty;
    public string SignalSetupSummary
    {
        get
        {
            var inputs = ResolveSignalInputs();
            return $"{SignalCaptureSetup.Channels.Count} 个通道 · 已绑定 {SignalCaptureSetup.Channels.Count(c => c.Sensor is not null)} 个分量 · 档案 {SignalSensors.Components.Select(c => c.SensorId).Distinct().Count()} 个传感器\n" +
                string.Join("\n", SignalCaptureSetup.Channels.Select((c, i) =>
                    $"{c.Name}：{c.InputChannel ?? (inputs[i].Length > 0 ? inputs[i] + "（自动）" : "待绑定")} · " +
                    (c.Input is null && SelectedVoltageDevice?.Capabilities.Supported != true ? "耦合待确认" : ResolveSignalCoupling(c).ToString()) + " · " +
                    (c.Input?.ExcitationAmps is > 0 ? $"IEPE {c.Input.ExcitationAmps * 1000:G4} mA" : "IEPE 关")));
        }
    }
    public IReadOnlyList<string> SignalAvailableInputs => VoltageChannels;
    public string SignalDeviceCapabilities => SelectedVoltageDevice?.Capabilities.Description ?? "请先刷新并选择设备，再设置通道的量程与 IEPE。";
    private string[] ResolveSignalInputs() => SignalCaptureSetup.Channels.Select((c, i) => c.InputChannel is { } physical
        ? SignalAvailableInputs.Contains(physical) ? physical : ""
        : SignalAvailableInputs.ElementAtOrDefault(i) ?? "").ToArray();
    public SignalSetupEditorModel CreateSignalSetupEditor() => new(SignalCaptureSetup, ResolveSignalInputs(), SignalAvailableInputs, SignalSensors,
        SelectedVoltageDevice?.Capabilities.IepeCurrentAmps ?? 0,
        defaultCoupling: SelectedVoltageDevice?.Capabilities.Couplings.FirstOrDefault() ?? InputCoupling.DC,
        inputRangeVolts: SelectedVoltageDevice is { Capabilities.Supported: true } device ? device.Capabilities.InputRangeVolts : null,
        capabilities: SelectedVoltageDevice?.Capabilities ?? VoltageDeviceCapabilities.Unsupported with
        { IepeAvailability = "尚未读取设备能力。请关闭此窗口，在信号采集页点击“刷新 NI 设备”并选择设备，再重新打开通道设置。" },
        deviceStatus: SelectedVoltageDevice is { } selected ? selected.DisplayName + (selected.Capabilities.Supported ? " · 能力已读取" : " · 当前不可采集") : "尚未选择设备 · 请先刷新 NI 设备");
    public bool ApplySignalSetup(SignalSetup setup, SignalSensorCatalog? sensors = null)
    {
        if (IsBusy) return false;
        if (setup.Id != SignalCaptureSetup.Id ||
            !(setup.Revision == SignalCaptureSetup.Revision + 1 ||
              setup.Revision == SignalCaptureSetup.Revision && setup.Channels.SequenceEqual(SignalCaptureSetup.Channels)))
            throw new ArgumentException("配置已过期或通道数量不匹配，请重新打开通道设置。");
        var catalog = sensors ?? SignalSensors.Merge(setup.Channels.Where(c => c.Sensor is not null).Select(c => c.Sensor!));
        catalog.ValidateBindings(setup);
        if (setup.Revision == SignalCaptureSetup.Revision && !catalog.Components.SequenceEqual(SignalSensors.Components))
            throw new ArgumentException("传感器档案已改变，请重新生成配置版本。");
        if (setup.Revision == SignalCaptureSetup.Revision) return true;
        SignalSensors = catalog; Changed(nameof(SignalSensors));
        SignalCaptureSetup = setup; ResetIepeDiagnostics(); Changed(nameof(SignalCaptureSetup)); Changed(nameof(SignalSetupSummary));
        NotifyLiveImpacts(); RefreshCaptureInputs();
        if (lastCapturePreview is null) NotifySignalPreviewGroups();
        MarkProjectChanged(); StatusText = "通道与传感器配置已应用到后续采集；已有记录及后处理换算保持不变。"; return true;
    }
    private void RestoreSignalSetup(SignalSetup? setup)
    {
        SignalCaptureSetup = setup ?? SignalSetup.VoltagePair();
        ResetIepeDiagnostics();
        Changed(nameof(SignalCaptureSetup)); Changed(nameof(SignalSetupSummary));
        NotifyLiveImpacts(); RefreshCaptureInputs();
        if (lastCapturePreview is null) NotifySignalPreviewGroups();
    }
    public string SignalRecordedChannelDetails
    {
        get
        {
            if (signalReader is null) return "打开记录后查看采集时的通道与传感器配置。";
            var input = signalReader.Header.Channels[signalChannel];
            var physical = input.PhysicalChannel;
            var conditioning = $"{input.Coupling} · ±{input.RangeVolts:G4} V · " + (input.ExcitationAmps == 0 ? "IEPE 关闭" : $"IEPE {input.ExcitationAmps * 1000:G4} mA");
            if (signalReader.Header.Configuration is not { } config) return $"{physical} · {conditioning} · 旧记录未保存传感器身份；默认按原始电压读取。";
            var channel = config.ForPhysicalChannel(physical);
            var sensor = channel.Sensor;
            return $"采集时：{channel.Name} · {physical} · {conditioning}\n测点 {(channel.Point.Length == 0 ? "未设置" : channel.Point)} · {MeasurementDirections.Single(d => d.Kind == channel.Direction).Label}\n" +
                (sensor is null ? "未绑定传感器 · 原始电压 V。" : $"{sensor.Name} · 型号 {(sensor.Model.Length == 0 ? "未知" : sensor.Model)} · 序列号 {(sensor.SerialNumber.Length == 0 ? "未知" : sensor.SerialNumber)} · {sensor.Component}\n标定 v{sensor.CalibrationRevision}：{sensor.Calibration.Sensitivity:G9} {sensor.Calibration.SensitivityLabel()} → {sensor.Calibration.UnitLabel()}");
        }
    }
    public string SignalCalibrationOrigin
    {
        get
        {
            if (signalReader is null) return "";
            try
            {
                var current = SignalCalibration?.Snapshot();
                return current == signalReader.Header.RecordedCalibration(signalChannel)
                    ? signalReader.Header.Configuration is null ? "当前：旧记录的原始电压；没有采集时传感器快照。" : "当前：使用采集时的换算设置。"
                    : "当前：使用后处理换算；采集时配置与原始电压保持不变。";
            }
            catch (ArgumentException) { return "当前：后处理换算尚未填写完整。"; }
        }
    }
    public bool CanRestoreSignalCalibration
    {
        get
        {
            if (IsBusy || signalReader is null || SignalCalibration is not { } calibration) return false;
            try { return calibration.Snapshot() != signalReader.Header.RecordedCalibration(signalChannel); }
            catch (ArgumentException) { return true; }
        }
    }
    public void UseRecordedSignalCalibration()
    {
        if (!CanRestoreSignalCalibration) return;
        // Restore only the selected channel; preserve the other channel's analysis settings.
        var old = signalCalibrations[signalChannel]; old.Edited -= SignalCalibrationEdited;
        var restored = new SignalCalibrationDraft(signalReader!.Header.RecordedCalibration(signalChannel), () => !IsBusy);
        restored.Edited += SignalCalibrationEdited; signalCalibrations[signalChannel] = restored;
        Changed(nameof(SignalCalibration)); InvalidateSignalResult();
    }
}
