namespace ModalTesting.Core.Acquisition;

public enum SignalQuantity { Force, Acceleration }
public enum CaptureOrigin { Simulation, Replay }
public enum CaptureState { Idle, Armed, Recording, Review, Stopped, Faulted }
public enum ImpactDecision { Pending, Accepted, Rejected }

public sealed record ChannelSettings
{
    public ChannelSettings(string name, string point, string direction, SignalQuantity quantity,
        double voltsPerUnit, double rangeVolts)
    {
        if (new[] { name, point, direction }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 80) ||
            !Enum.IsDefined(quantity) || !double.IsFinite(voltsPerUnit) || voltsPerUnit is < 1e-9 or > 1000 ||
            !double.IsFinite(rangeVolts) || rangeVolts is < .001 or > 100)
            throw new ArgumentException("通道名称、测点、方向、灵敏度或电压量程无效。");
        Name = name; Point = point; Direction = direction; Quantity = quantity;
        VoltsPerUnit = voltsPerUnit; RangeVolts = rangeVolts;
    }
    public string Name { get; }
    public string Point { get; }
    public string Direction { get; }
    public SignalQuantity Quantity { get; }
    public double VoltsPerUnit { get; }
    public double RangeVolts { get; }
    public string Unit => Quantity == SignalQuantity.Force ? "N" : "m/s²";
    public double ToSi(double volts) => volts / VoltsPerUnit;
}

public sealed record AcquisitionSettings
{
    public AcquisitionSettings(int sampleRateHz, int sampleCount, int preTriggerSamples, double triggerNewtons,
        ChannelSettings force, ChannelSettings response)
    {
        ArgumentNullException.ThrowIfNull(force); ArgumentNullException.ThrowIfNull(response);
        if (sampleRateHz is < 1024 or > 51200 || sampleCount is < 256 or > 32768 ||
            preTriggerSamples < 1 || preTriggerSamples > sampleCount / 2 ||
            !double.IsFinite(triggerNewtons) || triggerNewtons <= 0 || triggerNewtons >= force.ToSi(force.RangeVolts) ||
            force.Quantity != SignalQuantity.Force || response.Quantity != SignalQuantity.Acceleration)
            throw new ArgumentException("需设置 1024—51200 Hz 采样率、256—32768 点、1—半段长度的预触发点数，以及力通道量程以内的正触发阈值。");
        SampleRateHz = sampleRateHz; SampleCount = sampleCount; PreTriggerSamples = preTriggerSamples;
        TriggerNewtons = triggerNewtons; Force = force; Response = response;
    }
    public int SampleRateHz { get; }
    public int SampleCount { get; }
    public int PreTriggerSamples { get; }
    public double TriggerNewtons { get; }
    public ChannelSettings Force { get; }
    public ChannelSettings Response { get; }
    public static AcquisitionSettings Default { get; } = new(4096, 4096, 256, 20,
        new("力锤", "F1", "+Z", SignalQuantity.Force, .01, 10),
        new("响应", "R1", "+Z", SignalQuantity.Acceleration, .01, 10));
}
