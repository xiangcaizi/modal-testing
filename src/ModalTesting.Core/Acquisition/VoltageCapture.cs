namespace ModalTesting.Core.Acquisition;

public enum InputCoupling { DC, AC }

/// <summary>Uncalibrated voltage inputs; actual excitation support is checked by the device adapter.</summary>
public sealed record VoltageInput
{
    public VoltageInput(string physicalChannel, InputCoupling coupling, double rangeVolts = 10, double excitationAmps = 0)
    {
        if (string.IsNullOrWhiteSpace(physicalChannel) || physicalChannel.Length > 256 ||
            physicalChannel.Split('/') is not [var device, var channel] || string.IsNullOrWhiteSpace(device) ||
            !channel.StartsWith("ai", StringComparison.Ordinal) || !int.TryParse(channel.AsSpan(2), out var number) || number < 0 ||
            (!double.IsFinite(rangeVolts) || rangeVolts <= 0) || !ValidExcitation(coupling, excitationAmps))
            throw new ArgumentException("电压输入须为设备/ai通道及有效正量程，激励电流须在 0—20 mA 内；启用 IEPE 时须用 AC 耦合。");
        PhysicalChannel = physicalChannel; Coupling = coupling; RangeVolts = rangeVolts; ExcitationAmps = excitationAmps;
    }
    public string PhysicalChannel { get; }
    public InputCoupling Coupling { get; }
    public double RangeVolts { get; }
    public double ExcitationAmps { get; }
    public static bool ValidExcitation(InputCoupling coupling, double amps) => Enum.IsDefined(coupling) &&
        double.IsFinite(amps) && amps >= 0 && amps <= .02 && (amps == 0 || coupling == InputCoupling.AC);
}

public sealed record VoltageCaptureSettings
{
    public const int MaximumSamples = 262144;
    public VoltageCaptureSettings(string deviceName, VoltageInput channel1, VoltageInput channel2,
        double requestedRateHz, int sampleCount)
        : this(deviceName, new[] { channel1, channel2 }, requestedRateHz, sampleCount) { }
    public VoltageCaptureSettings(string deviceName, IReadOnlyList<VoltageInput> inputs, double requestedRateHz, int sampleCount)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (string.IsNullOrWhiteSpace(deviceName) || deviceName.Length > 128 || deviceName.Contains('/') ||
            inputs.Count is < 1 or > 64 || inputs.Any(c => c is null || !c.PhysicalChannel.StartsWith(deviceName + "/", StringComparison.Ordinal)) ||
            inputs.Select(c => c.PhysicalChannel).Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Count ||
            !ValidRate(requestedRateHz) || sampleCount is < 256 or > MaximumSamples)
            throw new ArgumentException("请选择同一设备的 1—64 个不同输入通道、1000—102400 Hz 采样率和 256—262144 点。");
        DeviceName = deviceName; Inputs = Array.AsReadOnly(inputs.ToArray()); RequestedRateHz = requestedRateHz; SampleCount = sampleCount;
    }
    public string DeviceName { get; }
    public IReadOnlyList<VoltageInput> Inputs { get; }
    public VoltageInput Channel1 => Inputs[0];
    public VoltageInput Channel2 => Inputs[1];
    public double RequestedRateHz { get; }
    public int SampleCount { get; }
    public static bool ValidRate(double value) => double.IsFinite(value) && value is >= 1000 and <= 102400;
    public bool Equals(VoltageCaptureSettings? other) => other is not null && DeviceName == other.DeviceName &&
        RequestedRateHz == other.RequestedRateHz && SampleCount == other.SampleCount && Inputs.SequenceEqual(other.Inputs);
    public override int GetHashCode() { var hash = new HashCode(); hash.Add(DeviceName); hash.Add(RequestedRateHz); hash.Add(SampleCount); foreach (var c in Inputs) hash.Add(c); return hash.ToHashCode(); }
}

public sealed class VoltageDevice
{
    public VoltageDevice(string name, string product, string serialNumber, bool isSimulated, IEnumerable<string> inputChannels,
        VoltageDeviceCapabilities? capabilities = null)
    {
        ArgumentNullException.ThrowIfNull(inputChannels);
        var channels = inputChannels.Take(65).ToArray();
        if (new[] { name, product, serialNumber }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 128) ||
            channels.Length is < 1 or > 64 || channels.Distinct(StringComparer.Ordinal).Count() != channels.Length ||
            channels.Any(s => string.IsNullOrWhiteSpace(s) || !s.StartsWith(name + "/ai", StringComparison.Ordinal) || s.Length > 256))
            throw new ArgumentException("设备标识或输入通道无效。");
        Name = name; Product = product; SerialNumber = serialNumber; IsSimulated = isSimulated;
        InputChannels = Array.AsReadOnly(channels);
        Capabilities = capabilities ?? VoltageDeviceCapabilities.LegacyPair;
    }
    public string Name { get; }
    public string Product { get; }
    public string SerialNumber { get; }
    public bool IsSimulated { get; }
    public IReadOnlyList<string> InputChannels { get; }
    public VoltageDeviceCapabilities Capabilities { get; }
    public string DisplayName => $"{Name} · {Product} · {SerialNumber}";
}

public sealed record VoltageStreamInfo
{
    public VoltageStreamInfo(VoltageDevice device, VoltageCaptureSettings settings, double actualRateHz)
    {
        ArgumentNullException.ThrowIfNull(device); ArgumentNullException.ThrowIfNull(settings);
        if (device.Name != settings.DeviceName || device.IsSimulated ||
            settings.Inputs.Any(c => !device.InputChannels.Contains(c.PhysicalChannel)) ||
            !VoltageCaptureSettings.ValidRate(actualRateHz))
            throw new ArgumentException("设备、通道或实际采样率与物理电压采集不一致。");
        device.Capabilities.Validate(settings, actualRateHz);
        Device = device; Settings = settings; ActualRateHz = actualRateHz;
    }
    public VoltageDevice Device { get; }
    public VoltageCaptureSettings Settings { get; }
    public double ActualRateHz { get; }
}

public readonly record struct RawVoltageSample(double Channel1Volts, double Channel2Volts);

public sealed class RawVoltageBlock
{
    public RawVoltageBlock(long startSample, IEnumerable<RawVoltageSample> samples)
        : this(startSample, 2, (samples ?? throw new ArgumentNullException(nameof(samples))).Take(4097).SelectMany(s => new[] { s.Channel1Volts, s.Channel2Volts })) { }
    public RawVoltageBlock(long startSample, int channelCount, IEnumerable<double> interleaved)
    {
        ArgumentNullException.ThrowIfNull(interleaved);
        if (channelCount is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(channelCount));
        var copy = interleaved.Take(4096 * channelCount + 1).ToArray();
        if (copy.Length < channelCount || copy.Length > 4096 * channelCount || copy.Length % channelCount != 0 ||
            startSample < 0 || startSample > long.MaxValue - copy.Length / channelCount || copy.Any(v => !double.IsFinite(v)))
            throw new ArgumentException("电压采样块的序号、点数或数据无效。");
        StartSample = startSample; ChannelCount = channelCount; Interleaved = Array.AsReadOnly(copy);
    }
    public long StartSample { get; }
    public int ChannelCount { get; }
    public int SampleCount => Interleaved.Count / ChannelCount;
    public IReadOnlyList<double> Interleaved { get; }
    public double Value(int sample, int channel) => sample >= 0 && sample < SampleCount && channel >= 0 && channel < ChannelCount
        ? Interleaved[sample * ChannelCount + channel] : throw new ArgumentOutOfRangeException(nameof(channel));
    private IReadOnlyList<RawVoltageSample>? pairs;
    public IReadOnlyList<RawVoltageSample> Samples => ChannelCount == 2
        ? pairs ??= Array.AsReadOnly(Enumerable.Range(0, SampleCount).Select(i => new RawVoltageSample(Value(i, 0), Value(i, 1))).ToArray())
        : throw new InvalidOperationException("双通道兼容视图不能用于其他通道数量。");
}

/// <summary>A complete voltage-only hardware record; no sensor sensitivity or impact trigger is assumed.</summary>
public sealed class VoltageRecord
{
    public VoltageRecord(Guid id, DateTimeOffset completedUtc, VoltageStreamInfo info, IEnumerable<RawVoltageSample> samples)
    {
        ArgumentNullException.ThrowIfNull(info); ArgumentNullException.ThrowIfNull(samples);
        var copy = samples.Take(info.Settings.SampleCount + 1).ToArray();
        if (id == Guid.Empty || completedUtc == default || completedUtc.Offset != TimeSpan.Zero ||
            info.Settings.Inputs.Count != 2 || copy.Length != info.Settings.SampleCount || copy.Any(s => !double.IsFinite(s.Channel1Volts) || !double.IsFinite(s.Channel2Volts)))
            throw new ArgumentException("电压记录的标识、完成时间、点数或数据无效。");
        Id = id; CompletedUtc = completedUtc; Info = info; Samples = Array.AsReadOnly(copy);
    }
    public Guid Id { get; }
    public DateTimeOffset CompletedUtc { get; }
    public VoltageStreamInfo Info { get; }
    public IReadOnlyList<RawVoltageSample> Samples { get; }
    public double DurationSeconds => Samples.Count / Info.ActualRateHz;
    public double TimeSeconds(int index) => index >= 0 && index < Samples.Count
        ? index / Info.ActualRateHz : throw new ArgumentOutOfRangeException(nameof(index));
    public bool HasOverload => Samples.Any(s => Math.Abs(s.Channel1Volts) >= Info.Settings.Channel1.RangeVolts ||
        Math.Abs(s.Channel2Volts) >= Info.Settings.Channel2.RangeVolts);
}

public interface IVoltageDeviceProvider
{
    IReadOnlyList<VoltageDevice> GetDevices();
    IVoltageStream Open(VoltageCaptureSettings settings);
}

/// <summary>One committed task, one reader. Dispose releases its hardware resources.</summary>
public interface IVoltageStream : IDisposable
{
    VoltageStreamInfo Info { get; }
    IepeDiagnosticSnapshot? IepeDiagnostics => null;
    IAsyncEnumerable<RawVoltageBlock> ReadAsync(CancellationToken cancellationToken = default);
}
