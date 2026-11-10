namespace ModalTesting.Core.Acquisition;

/// <summary>Adapter-declared supported subset. Discovery is not authorization to apply unknown hardware settings.</summary>
public sealed record VoltageDeviceCapabilities(bool Supported, int MaximumChannels, double MinimumRateHz,
    double MaximumRateHz, double? AggregateRateHz, string Description, double IepeCurrentAmps = 0, double InputRangeVolts = 10)
{
    public static VoltageDeviceCapabilities LegacyPair { get; } = new(true, 2, 1000, 102400, null, "既有双通道电压适配接口");
    public static VoltageDeviceCapabilities Unsupported { get; } = new(false, 0, 0, 0, null, "已发现设备，尚无经配置核对的采集适配；不能开始采集。");
    public void Validate(VoltageCaptureSettings settings, double? actualRate = null)
    {
        if (!Supported) throw new NotSupportedException(Description);
        if (!double.IsFinite(InputRangeVolts) || InputRangeVolts <= 0 || settings.Inputs.Any(i => i.RangeVolts != InputRangeVolts))
            throw new NotSupportedException("所选量程不属于当前设备适配器声明的输入量程。");
        if (!double.IsFinite(IepeCurrentAmps) || IepeCurrentAmps < 0 || IepeCurrentAmps > .02 ||
            settings.Inputs.Any(i => i.ExcitationAmps != 0 && (IepeCurrentAmps == 0 || i.ExcitationAmps != IepeCurrentAmps)))
            throw new NotSupportedException("所选设备适配器不支持此 IEPE 电流，请核对通道供电设置。");
        var rate = actualRate ?? settings.RequestedRateHz;
        if (MaximumChannels is < 1 or > 64 || !double.IsFinite(MinimumRateHz) || !double.IsFinite(MaximumRateHz) || MinimumRateHz <= 0 ||
            MaximumRateHz < MinimumRateHz || AggregateRateHz is { } a && (!double.IsFinite(a) || a <= 0) ||
            settings.Inputs.Count > MaximumChannels || !double.IsFinite(rate) || rate < MinimumRateHz || rate > MaximumRateHz ||
            AggregateRateHz is { } total && rate * settings.Inputs.Count > total)
            throw new ArgumentException("通道数量或采样率超出适配器支持的设备能力。");
    }
}
