namespace ModalTesting.Core.Acquisition;

public enum InputCoupling { DC, AC }

/// <summary>Uncalibrated inputs. This first hardware workflow is limited to ±10 V with excitation off.</summary>
public sealed record VoltageInput
{
    public VoltageInput(string physicalChannel, InputCoupling coupling, double rangeVolts = 10, double excitationAmps = 0)
    {
        if (string.IsNullOrWhiteSpace(physicalChannel) || physicalChannel.Length > 256 ||
            physicalChannel.Split('/') is not [var device, var channel] || string.IsNullOrWhiteSpace(device) ||
            !channel.StartsWith("ai", StringComparison.Ordinal) || !int.TryParse(channel.AsSpan(2), out var number) || number < 0 ||
            !Enum.IsDefined(coupling) || rangeVolts != 10 || excitationAmps != 0)
            throw new ArgumentException("电压输入须为设备/ai通道，量程 ±10 V、IEPE 关闭，耦合为 AC 或 DC。");
        PhysicalChannel = physicalChannel; Coupling = coupling; RangeVolts = rangeVolts; ExcitationAmps = excitationAmps;
    }
    public string PhysicalChannel { get; }
    public InputCoupling Coupling { get; }
    public double RangeVolts { get; }
    public double ExcitationAmps { get; }
}

public sealed record VoltageCaptureSettings
{
    public const int MaximumSamples = 262144;
    public VoltageCaptureSettings(string deviceName, VoltageInput channel1, VoltageInput channel2,
        double requestedRateHz, int sampleCount)
    {
        ArgumentNullException.ThrowIfNull(channel1); ArgumentNullException.ThrowIfNull(channel2);
        if (string.IsNullOrWhiteSpace(deviceName) || deviceName.Length > 128 || deviceName.Contains('/') ||
            channel1.PhysicalChannel == channel2.PhysicalChannel ||
            !channel1.PhysicalChannel.StartsWith(deviceName + "/", StringComparison.Ordinal) ||
            !channel2.PhysicalChannel.StartsWith(deviceName + "/", StringComparison.Ordinal) ||
            !ValidRate(requestedRateHz) || sampleCount is < 256 or > MaximumSamples)
            throw new ArgumentException("请选择同一设备的两个不同输入通道、1000—102400 Hz 采样率和 256—262144 点。");
        DeviceName = deviceName; Channel1 = channel1; Channel2 = channel2; RequestedRateHz = requestedRateHz; SampleCount = sampleCount;
    }
    public string DeviceName { get; }
    public VoltageInput Channel1 { get; }
    public VoltageInput Channel2 { get; }
    public double RequestedRateHz { get; }
    public int SampleCount { get; }
    public static bool ValidRate(double value) => double.IsFinite(value) && value is >= 1000 and <= 102400;
}

public sealed class VoltageDevice
{
    public VoltageDevice(string name, string product, string serialNumber, bool isSimulated, IEnumerable<string> inputChannels)
    {
        ArgumentNullException.ThrowIfNull(inputChannels);
        var channels = inputChannels.Take(65).ToArray();
        if (new[] { name, product, serialNumber }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 128) ||
            channels.Length is < 2 or > 64 || channels.Distinct(StringComparer.Ordinal).Count() != channels.Length ||
            channels.Any(s => string.IsNullOrWhiteSpace(s) || !s.StartsWith(name + "/ai", StringComparison.Ordinal) || s.Length > 256))
            throw new ArgumentException("设备标识或输入通道无效。");
        Name = name; Product = product; SerialNumber = serialNumber; IsSimulated = isSimulated;
        InputChannels = Array.AsReadOnly(channels);
    }
    public string Name { get; }
    public string Product { get; }
    public string SerialNumber { get; }
    public bool IsSimulated { get; }
    public IReadOnlyList<string> InputChannels { get; }
    public string DisplayName => $"{Name} · {Product} · {SerialNumber}";
}

public sealed record VoltageStreamInfo
{
    public VoltageStreamInfo(VoltageDevice device, VoltageCaptureSettings settings, double actualRateHz)
    {
        ArgumentNullException.ThrowIfNull(device); ArgumentNullException.ThrowIfNull(settings);
        if (device.Name != settings.DeviceName || device.IsSimulated || device.Product != "USB-4431" ||
            !device.InputChannels.Contains(settings.Channel1.PhysicalChannel) || !device.InputChannels.Contains(settings.Channel2.PhysicalChannel) ||
            !VoltageCaptureSettings.ValidRate(actualRateHz))
            throw new ArgumentException("设备、通道或实际采样率与物理 USB-4431 电压采集不一致。");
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
    {
        ArgumentNullException.ThrowIfNull(samples);
        var copy = samples.Take(4097).ToArray();
        if (copy.Length is < 1 or > 4096 || startSample < 0 || startSample > long.MaxValue - copy.Length ||
            copy.Any(s => !double.IsFinite(s.Channel1Volts) || !double.IsFinite(s.Channel2Volts)))
            throw new ArgumentException("电压采样块的序号、点数或数据无效。");
        StartSample = startSample; Samples = Array.AsReadOnly(copy);
    }
    public long StartSample { get; }
    public IReadOnlyList<RawVoltageSample> Samples { get; }
}

/// <summary>A complete voltage-only hardware record; no sensor sensitivity or impact trigger is assumed.</summary>
public sealed class VoltageRecord
{
    public VoltageRecord(Guid id, DateTimeOffset completedUtc, VoltageStreamInfo info, IEnumerable<RawVoltageSample> samples)
    {
        ArgumentNullException.ThrowIfNull(info); ArgumentNullException.ThrowIfNull(samples);
        var copy = samples.Take(info.Settings.SampleCount + 1).ToArray();
        if (id == Guid.Empty || completedUtc == default || completedUtc.Offset != TimeSpan.Zero ||
            copy.Length != info.Settings.SampleCount || copy.Any(s => !double.IsFinite(s.Channel1Volts) || !double.IsFinite(s.Channel2Volts)))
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
    IAsyncEnumerable<RawVoltageBlock> ReadAsync(CancellationToken cancellationToken = default);
}
