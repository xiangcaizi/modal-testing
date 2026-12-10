using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.NiDaqmx;

// Narrow native boundary, injectable for lifecycle tests without loading a driver or creating a device.
internal interface INiDaqmxApi
{
    IReadOnlyList<VoltageDevice> GetDevices();
    nint CreateTask();
    void CreateInput(nint task, VoltageInput input);
    void ConfigureInput(nint task, VoltageInput input, VoltageDeviceCapabilities capabilities);
    void ConfigureClock(nint task, double rateHz, ulong bufferSamples);
    void Commit(nint task);
    double GetActualRate(nint task);
    void VerifyInput(nint task, VoltageInput input, VoltageDeviceCapabilities capabilities);
    void Start(nint task);
    uint Available(nint task);
    int Read(nint task, int samplesPerChannel, double[] interleaved);
    IepeDiagnosticSnapshot ReadIepeDiagnostics(nint task, IReadOnlyList<VoltageInput> inputs, long throughSample);
    void Stop(nint task);
    void DisableExcitation(nint task, IReadOnlyList<VoltageInput> inputs);
    void Clear(nint task);
}

public sealed class NiDaqmxException(string operation, int code, string detail)
    : IOException($"NI-DAQmx {operation}：{code}，{detail}")
{
    public int Code { get; } = code;
}
