using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Acquisition.Signals;

public sealed class VoltageSignalSource : ISignalSource
{
    private readonly IVoltageStream stream;
    public VoltageSignalSource(IVoltageStream stream)
    {
        this.stream = stream ?? throw new ArgumentNullException(nameof(stream));
        var i = stream.Info;
        Header = new(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Hardware, i.Device.Product + " / " + i.Device.Name,
            i.Device.SerialNumber, i.Settings.RequestedRateHz, i.ActualRateHz,
            i.Settings.Inputs.Select((c, n) =>
                new SignalChannel($"通道 {n + 1}", c.PhysicalChannel, "V", c.Coupling.ToString(), c.RangeVolts, c.ExcitationAmps)).ToArray());
    }
    public SignalHeader Header { get; }
    public IepeDiagnosticSnapshot? IepeDiagnostics => stream.IepeDiagnostics;
    public IAsyncEnumerable<RawVoltageBlock> ReadAsync(CancellationToken cancellationToken = default) => stream.ReadAsync(cancellationToken);
    public void Dispose() => stream.Dispose();
}
