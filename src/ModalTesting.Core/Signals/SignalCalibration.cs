namespace ModalTesting.Core.Signals;

public enum SignalSensorKind { Voltage, Force, Acceleration }
public enum SignalSensitivityUnit { None, MillivoltsPerNewton, VoltsPerNewton, MillivoltsPerG, VoltsPerG, MillivoltsPerAcceleration, VoltsPerAcceleration }
public enum SignalOutputUnit { Volt, Newton, MetresPerSecondSquared, G }

/// <summary>User-supplied linear sensitivity; never modifies raw voltage or configures sensor excitation.</summary>
public sealed record SignalCalibration(SignalSensorKind Kind, double Sensitivity, SignalSensitivityUnit SensitivityUnit, SignalOutputUnit OutputUnit)
{
    public const double StandardGravity = 9.80665;
    public static SignalCalibration Voltage { get; } = new(SignalSensorKind.Voltage, 1, SignalSensitivityUnit.None, SignalOutputUnit.Volt);

    public void Validate()
    {
        if (!Enum.IsDefined(Kind) || !Enum.IsDefined(SensitivityUnit) || !Enum.IsDefined(OutputUnit) || !double.IsFinite(Sensitivity) || Sensitivity <= 0)
            throw new ArgumentException("灵敏度必须为大于 0 的有限数值，并选择有效的传感器和单位。");
        var valid = Kind switch
        {
            SignalSensorKind.Voltage => Sensitivity == 1 && SensitivityUnit == SignalSensitivityUnit.None && OutputUnit == SignalOutputUnit.Volt,
            SignalSensorKind.Force => SensitivityUnit is SignalSensitivityUnit.MillivoltsPerNewton or SignalSensitivityUnit.VoltsPerNewton && OutputUnit == SignalOutputUnit.Newton,
            SignalSensorKind.Acceleration => SensitivityUnit is SignalSensitivityUnit.MillivoltsPerG or SignalSensitivityUnit.VoltsPerG or SignalSensitivityUnit.MillivoltsPerAcceleration or SignalSensitivityUnit.VoltsPerAcceleration &&
                OutputUnit is SignalOutputUnit.MetresPerSecondSquared or SignalOutputUnit.G,
            _ => false
        };
        if (!valid) throw new ArgumentException("传感器类型、灵敏度单位和结果单位不匹配。");
        var scale = CalculateScale();
        if (!double.IsFinite(scale * scale) || scale * scale <= 0) throw new ArgumentException("灵敏度超出可计算范围。");
    }
    public double ScalePerVolt() { Validate(); return CalculateScale(); }
    private double CalculateScale()
    {
        if (Kind == SignalSensorKind.Voltage) return 1;
        var milli = SensitivityUnit is SignalSensitivityUnit.MillivoltsPerNewton or SignalSensitivityUnit.MillivoltsPerG or SignalSensitivityUnit.MillivoltsPerAcceleration;
        var scale = (milli ? 1000d : 1d) / Sensitivity;
        if (Kind == SignalSensorKind.Acceleration)
        {
            var perG = SensitivityUnit is SignalSensitivityUnit.MillivoltsPerG or SignalSensitivityUnit.VoltsPerG;
            if (perG && OutputUnit == SignalOutputUnit.MetresPerSecondSquared) scale *= StandardGravity;
            if (!perG && OutputUnit == SignalOutputUnit.G) scale /= StandardGravity;
        }
        return scale;
    }
    public string UnitLabel() => OutputUnit switch { SignalOutputUnit.Volt => "V", SignalOutputUnit.Newton => "N", SignalOutputUnit.G => "g", _ => "m/s²" };
    public string PowerUnitLabel() => OutputUnit == SignalOutputUnit.MetresPerSecondSquared ? "(m/s²)²" : UnitLabel() + "²";
    public string CsvUnitToken() => OutputUnit == SignalOutputUnit.MetresPerSecondSquared ? "m_per_s2" : UnitLabel();
    public string CsvPowerUnitToken() => OutputUnit == SignalOutputUnit.MetresPerSecondSquared ? "m2_per_s4" : UnitLabel() + "2";
    public string SensitivityLabel() => SensitivityUnit switch
    {
        SignalSensitivityUnit.MillivoltsPerNewton => "mV/N", SignalSensitivityUnit.VoltsPerNewton => "V/N",
        SignalSensitivityUnit.MillivoltsPerG => "mV/g", SignalSensitivityUnit.VoltsPerG => "V/g",
        SignalSensitivityUnit.MillivoltsPerAcceleration => "mV/(m/s²)", SignalSensitivityUnit.VoltsPerAcceleration => "V/(m/s²)", _ => "无换算"
    };
}

public sealed record SignalCalibrationSet
{
    public SignalCalibrationSet(SignalCalibration? channel1 = null, SignalCalibration? channel2 = null, IReadOnlyList<SignalCalibration>? channels = null)
    { Channel1 = channel1; Channel2 = channel2; Channels = channels is null ? null : Array.AsReadOnly(channels.ToArray()); }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SignalCalibration? Channel1 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SignalCalibration? Channel2 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SignalCalibration>? Channels { get; }
    [System.Text.Json.Serialization.JsonIgnore] public int Count => Channels?.Count ?? 2;
    public static SignalCalibrationSet From(IReadOnlyList<SignalCalibration> channels) => channels.Count == 2
        ? new(channels[0], channels[1]) : new(null, null, channels);
    public static SignalCalibrationSet Voltage { get; } = new(SignalCalibration.Voltage, SignalCalibration.Voltage);
    public void Validate()
    {
        if (Channels is not null)
        {
            if (Channel1 is not null || Channel2 is not null || Channels.Count is < 1 or > 64 || Channels.Any(c => c is null))
                throw new ArgumentException("分析方案的通道换算列表不完整或与旧字段混用。");
            foreach (var c in Channels) c.Validate();
        }
        else
        {
            if (Channel1 is null || Channel2 is null) throw new ArgumentException("分析方案须同时记录两个通道的换算设置。");
            Channel1.Validate(); Channel2.Validate();
        }
    }
    public SignalCalibration ForChannel(int channel) => channel >= 0 && channel < Count
        ? Channels is { } items ? items[channel] : (channel == 0 ? Channel1 : Channel2) ?? throw new ArgumentException("缺少通道换算。")
        : throw new ArgumentOutOfRangeException(nameof(channel));
    public bool Equals(SignalCalibrationSet? other) => other is not null && Count == other.Count && Channel1 == other.Channel1 && Channel2 == other.Channel2 &&
        (Channels is null ? other.Channels is null : other.Channels is not null && Channels.SequenceEqual(other.Channels));
    public override int GetHashCode() { var hash = new HashCode(); hash.Add(Channel1); hash.Add(Channel2); if (Channels is not null) foreach (var c in Channels) hash.Add(c); return hash.ToHashCode(); }
}
