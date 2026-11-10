using System.Collections;
using System.ComponentModel;
using System.Globalization;
using ModalTesting.Core.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SignalSensorChoice(SignalSensorKind Kind, string Label);
public sealed record SignalSensitivityChoice(SignalSensitivityUnit Unit, string Label);
public sealed record SignalOutputChoice(SignalOutputUnit Unit, string Label);

public sealed class SignalCalibrationDraft : INotifyPropertyChanged, INotifyDataErrorInfo
{
    private static readonly SignalSensitivityChoice[] VoltageSensitivity = [new(SignalSensitivityUnit.None, "无换算")];
    private static readonly SignalSensitivityChoice[] ForceSensitivity = [new(SignalSensitivityUnit.MillivoltsPerNewton, "mV/N"), new(SignalSensitivityUnit.VoltsPerNewton, "V/N")];
    private static readonly SignalSensitivityChoice[] AccelerationSensitivity = [new(SignalSensitivityUnit.MillivoltsPerG, "mV/g"), new(SignalSensitivityUnit.VoltsPerG, "V/g"), new(SignalSensitivityUnit.MillivoltsPerAcceleration, "mV/(m/s²)"), new(SignalSensitivityUnit.VoltsPerAcceleration, "V/(m/s²)")];
    private static readonly SignalOutputChoice[] VoltageOutputs = [new(SignalOutputUnit.Volt, "V")];
    private static readonly SignalOutputChoice[] ForceOutputs = [new(SignalOutputUnit.Newton, "N")];
    private static readonly SignalOutputChoice[] AccelerationOutputs = [new(SignalOutputUnit.MetresPerSecondSquared, "m/s²"), new(SignalOutputUnit.G, "g")];
    public IReadOnlyList<SignalSensorChoice> SensorTypes { get; } = [new(SignalSensorKind.Voltage, "原始电压"), new(SignalSensorKind.Force, "力传感器 / 力锤"), new(SignalSensorKind.Acceleration, "加速度传感器")];
    private SignalSensorKind kind;
    private SignalSensitivityUnit sensitivityUnit;
    private SignalOutputUnit outputUnit;
    private string sensitivity;
    private readonly Func<bool> canEdit;
    private bool notifying;
    public SignalCalibrationDraft(SignalCalibration calibration, Func<bool>? canEdit = null)
    {
        calibration.Validate(); kind = calibration.Kind; sensitivityUnit = calibration.SensitivityUnit; outputUnit = calibration.OutputUnit;
        // Use the shortest decimal that restores the same value, without exposing binary floating-point tails.
        sensitivity = calibration.Sensitivity.ToString("R", CultureInfo.InvariantCulture); this.canEdit = canEdit ?? (() => true);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    public event EventHandler? Edited;
    public SignalCalibrationInput Input() => new(kind, sensitivity, sensitivityUnit, outputUnit);
    public SignalCalibrationDraft(SignalCalibrationInput input, Func<bool>? canEdit = null)
    {
        input.ValidateShape(); kind = input.Kind; sensitivity = input.Sensitivity;
        sensitivityUnit = input.SensitivityUnit; outputUnit = input.OutputUnit; this.canEdit = canEdit ?? (() => true);
    }
    public SignalSensorChoice SensorType
    {
        get => SensorTypes.Single(t => t.Kind == kind);
        set
        {
            if (!CanSet || value is null || !SensorTypes.Contains(value) || kind == value.Kind) return;
            kind = value.Kind; sensitivity = kind == SignalSensorKind.Voltage ? "1" : "";
            sensitivityUnit = SensitivityUnits[0].Unit; outputUnit = OutputUnits[0].Unit;
            Notify();
        }
    }
    public IReadOnlyList<SignalSensitivityChoice> SensitivityUnits => kind switch { SignalSensorKind.Force => ForceSensitivity, SignalSensorKind.Acceleration => AccelerationSensitivity, _ => VoltageSensitivity };
    public IReadOnlyList<SignalOutputChoice> OutputUnits => kind switch { SignalSensorKind.Force => ForceOutputs, SignalSensorKind.Acceleration => AccelerationOutputs, _ => VoltageOutputs };
    public SignalSensitivityUnit? SensitivityUnit
    {
        get => sensitivityUnit;
        set { if (CanSet && value is { } unit && SensitivityUnits.Any(u => u.Unit == unit) && sensitivityUnit != unit) { sensitivityUnit = unit; Notify(); } }
    }
    public SignalOutputUnit? OutputUnit
    {
        get => outputUnit;
        set { if (CanSet && value is { } unit && OutputUnits.Any(u => u.Unit == unit) && outputUnit != unit) { outputUnit = unit; Notify(); } }
    }
    public string SensitivityText
    {
        get => sensitivity;
        set { if (CanSet && sensitivity != value) { sensitivity = value; Notify(); } }
    }
    public bool UsesSensitivity => kind != SignalSensorKind.Voltage;
    public bool HasErrors => ValidationMessage() is not null;
    public string Summary
    {
        get
        {
            if (!UsesSensitivity) return "保持电压单位 V。选择传感器后，按其实际灵敏度换算。";
            if (HasErrors) return "填写当前传感器的灵敏度后计算。各通道的设置分别保留。";
            var c = Snapshot();
            return $"1 V → {c.ScalePerVolt():G7} {c.UnitLabel()}。按输入参数换算；不代表已完成实物标定。";
        }
    }
    public SignalCalibration Snapshot()
    {
        if (!double.TryParse(sensitivity, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) throw new ArgumentException("请填写灵敏度数值，单位见右侧选项。");
        var result = new SignalCalibration(kind, number, sensitivityUnit, outputUnit); result.Validate(); return result;
    }
    public IEnumerable GetErrors(string? propertyName) => propertyName is null or "" or nameof(SensitivityText) && ValidationMessage() is { } message ? new[] { message } : Array.Empty<string>();
    private string? ValidationMessage() { try { Snapshot(); return null; } catch (ArgumentException e) { return e.Message; } }
    private bool CanSet => canEdit() && !notifying;
    private void Notify()
    {
        // Replacing the unit lists can cause Selector to write its old value back. Ignore those binding echoes.
        notifying = true;
        try
        {
            foreach (var name in new[] { nameof(UsesSensitivity), nameof(SensorType), nameof(SensitivityUnits), nameof(OutputUnits), nameof(SensitivityUnit), nameof(OutputUnit), nameof(SensitivityText), nameof(HasErrors), nameof(Summary) })
                PropertyChanged?.Invoke(this, new(name));
            ErrorsChanged?.Invoke(this, new(nameof(SensitivityText)));
        }
        finally { notifying = false; }
        Edited?.Invoke(this, EventArgs.Empty);
    }
}
