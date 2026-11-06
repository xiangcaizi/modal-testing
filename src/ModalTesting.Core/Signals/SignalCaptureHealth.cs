namespace ModalTesting.Core.Signals;

public enum SignalCapturePhase { Recording, Finalizing }
public enum SignalStorageHealth { Normal, Warning, Stop }

public sealed record SignalStorageStatus(long FileBytes, long? AvailableBytes, double? RemainingSeconds,
    SignalStorageHealth Health, string Message);

public interface ISignalCaptureMonitor
{
    SignalStorageStatus Check(long sampleCount, double actualRateHz);
}

public sealed record SignalPreviewPoint(long Sample, double Volts);
public sealed record SignalLivePreview(IReadOnlyList<SignalPreviewPoint> Channel1, IReadOnlyList<SignalPreviewPoint> Channel2);
