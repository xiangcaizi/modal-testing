using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Signals;

public enum SignalOrigin { Hardware, Simulation }
public enum SignalCompletion { Stopped, SourceEnded, Interrupted }
public sealed record SignalChannel(string Name, string PhysicalChannel, string Unit, string Coupling, double RangeVolts, double ExcitationAmps);

public sealed class SignalHeader
{
    public SignalHeader(Guid id, DateTimeOffset startedUtc, SignalOrigin origin, string device, string serialNumber,
        double requestedRateHz, double actualRateHz, IReadOnlyList<SignalChannel> channels)
    {
        if (id == Guid.Empty || startedUtc == default || startedUtc.Offset != TimeSpan.Zero || !Enum.IsDefined(origin) ||
            string.IsNullOrWhiteSpace(device) || device.Length > 256 || string.IsNullOrWhiteSpace(serialNumber) || serialNumber.Length > 256 ||
            !VoltageCaptureSettings.ValidRate(requestedRateHz) || !VoltageCaptureSettings.ValidRate(actualRateHz) ||
            channels is null || channels.Count != 2 || channels.Any(c => c is null || string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 256 ||
                string.IsNullOrWhiteSpace(c.PhysicalChannel) || c.PhysicalChannel.Length > 256 || c.Unit != "V" ||
                c.Coupling is not ("AC" or "DC") || c.RangeVolts != 10 || c.ExcitationAmps != 0) ||
            channels.Select(c => c.PhysicalChannel).Distinct().Count() != channels.Count)
            throw new ArgumentException("信号记录须有有效来源、实际采样率及两个不同的电压通道（±10 V，激励关闭）。");
        Id = id; StartedUtc = startedUtc; Origin = origin; Device = device; SerialNumber = serialNumber;
        RequestedRateHz = requestedRateHz; ActualRateHz = actualRateHz; Channels = Array.AsReadOnly(channels.ToArray());
    }
    public Guid Id { get; }
    public DateTimeOffset StartedUtc { get; }
    public SignalOrigin Origin { get; }
    public string Device { get; }
    public string SerialNumber { get; }
    public double RequestedRateHz { get; }
    public double ActualRateHz { get; }
    public IReadOnlyList<SignalChannel> Channels { get; }
}

public sealed record SignalFooter(long SampleCount, DateTimeOffset FinishedUtc, SignalCompletion Completion, string Message);
public sealed record SignalCaptureProgress(long SampleCount, double ActualRateHz, RawVoltageBlock? LatestBlock,
    SignalLivePreview? Preview = null, SignalStorageStatus? Storage = null,
    SignalCapturePhase Phase = SignalCapturePhase.Recording, string Message = "");
public sealed record SignalCaptureOutcome(long SampleCount, SignalCompletion Completion, string Message);

public interface ISignalSource : IDisposable
{
    SignalHeader Header { get; }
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
