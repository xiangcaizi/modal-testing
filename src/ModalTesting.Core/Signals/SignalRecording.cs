using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Signals;

public enum SignalOrigin { Hardware, Simulation }
public enum SignalCompletion { Stopped, SourceEnded, Interrupted }
public sealed record SignalChannel(string Name, string PhysicalChannel, string Unit, string Coupling, double RangeVolts, double ExcitationAmps);

public sealed class SignalHeader
{
    public SignalHeader(Guid id, DateTimeOffset startedUtc, SignalOrigin origin, string device, string serialNumber,
        double requestedRateHz, double actualRateHz, IReadOnlyList<SignalChannel> channels, SignalCaptureConfiguration? configuration = null)
    {
        if (id == Guid.Empty || startedUtc == default || startedUtc.Offset != TimeSpan.Zero || !Enum.IsDefined(origin) ||
            string.IsNullOrWhiteSpace(device) || device.Length > 256 || string.IsNullOrWhiteSpace(serialNumber) || serialNumber.Length > 256 ||
            !VoltageCaptureSettings.ValidRate(requestedRateHz) || !VoltageCaptureSettings.ValidRate(actualRateHz) ||
            channels is null || channels.Count is < 1 or > 64 || channels.Any(c => c is null || string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 256 ||
                string.IsNullOrWhiteSpace(c.PhysicalChannel) || c.PhysicalChannel.Length > 256 || c.Unit != "V" ||
                c.Coupling is not ("AC" or "DC") || (!double.IsFinite(c.RangeVolts) || c.RangeVolts <= 0) ||
                !VoltageInput.ValidExcitation(c.Coupling == "AC" ? InputCoupling.AC : InputCoupling.DC, c.ExcitationAmps) ||
                origin == SignalOrigin.Simulation && c.ExcitationAmps != 0) ||
            channels.Select(c => c.PhysicalChannel).Distinct().Count() != channels.Count)
            throw new ArgumentException("信号记录须有有效来源、实际采样率及 1—64 个不同的电压通道（有限正量程）；IEPE 须用 AC，演示源不能供电。");
        Id = id; StartedUtc = startedUtc; Origin = origin; Device = device; SerialNumber = serialNumber;
        RequestedRateHz = requestedRateHz; ActualRateHz = actualRateHz; Channels = Array.AsReadOnly(channels.ToArray());
        if (configuration is not null && (configuration.Routes.Count != channels.Count ||
            channels.Any(c => !configuration.Routes.Any(r => r.PhysicalChannel == c.PhysicalChannel))))
            throw new ArgumentException("采集配置映射与记录中的物理通道不一致。");
        Configuration = configuration;
        if (configuration is not null && origin == SignalOrigin.Hardware && channels.Any(c =>
            configuration.ForPhysicalChannel(c.PhysicalChannel).Input is { } input &&
            (input.Coupling.ToString() != c.Coupling || input.ExcitationAmps != c.ExcitationAmps)))
            throw new ArgumentException("记录的实际输入设置与采集配置不一致。");
    }
    public Guid Id { get; }
    public DateTimeOffset StartedUtc { get; }
    public SignalOrigin Origin { get; }
    public string Device { get; }
    public string SerialNumber { get; }
    public double RequestedRateHz { get; }
    public double ActualRateHz { get; }
    public IReadOnlyList<SignalChannel> Channels { get; }
    public SignalCaptureConfiguration? Configuration { get; }
    public SignalHeader WithSetup(SignalSetup setup)
    {
        if (setup.Channels.Count != Channels.Count) throw new ArgumentException("采集配置通道数与数据源不一致。");
        return new(Id, StartedUtc, Origin, Device, SerialNumber, RequestedRateHz, ActualRateHz,
            Channels.Select((c, i) => c with { Name = setup.Channels[i].Name }).ToArray(),
            new(setup, Channels.Select((c, i) => new SignalChannelRoute(setup.Channels[i].Id, c.PhysicalChannel)).ToArray()));
    }
    public SignalCalibration RecordedCalibration(int channel) => channel >= 0 && channel < Channels.Count
        ? Configuration?.ForPhysicalChannel(Channels[channel].PhysicalChannel).Sensor?.Calibration ?? SignalCalibration.Voltage
        : throw new ArgumentOutOfRangeException(nameof(channel));
}

public sealed record SignalFooter(long SampleCount, DateTimeOffset FinishedUtc, SignalCompletion Completion, string Message);
public sealed record SignalCaptureProgress(long SampleCount, double ActualRateHz, RawVoltageBlock? LatestBlock,
    SignalLivePreview? Preview = null, SignalStorageStatus? Storage = null,
    SignalCapturePhase Phase = SignalCapturePhase.Recording, string Message = "", IepeDiagnosticSnapshot? IepeDiagnostics = null);
public sealed record SignalCaptureOutcome(long SampleCount, SignalCompletion Completion, string Message);

public interface ISignalSource : IDisposable
{
    SignalHeader Header { get; }
    IepeDiagnosticSnapshot? IepeDiagnostics => null;
    IAsyncEnumerable<RawVoltageBlock> ReadAsync(CancellationToken cancellationToken = default);
}

public interface ISignalSink : IAsyncDisposable
{
    Task AppendAsync(RawVoltageBlock block);
    Task CompleteAsync(SignalFooter footer);
}

// Read one channel and one bounded range without loading the entire recording.
public interface ISignalReader
{
    SignalHeader Header { get; }
    SignalFooter Footer { get; }
    long SampleCount { get; }
    Task<double[]> ReadChannelAsync(int channel, long start, int count, CancellationToken token = default);
}
