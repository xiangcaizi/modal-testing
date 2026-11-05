namespace ModalTesting.Core.Acquisition;

public sealed class SampleBlock
{
    public SampleBlock(long startSample, IEnumerable<VoltageSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var copy = samples.Take(4097).ToArray();
        if (startSample < 0 || startSample > long.MaxValue - copy.Length || copy.Length is < 1 or > 4096 ||
            copy.Any(s => !double.IsFinite(s.ForceVolts) || !double.IsFinite(s.ResponseVolts)))
            throw new ArgumentException("采样块的序号、长度或电压值无效。");
        StartSample = startSample; Samples = Array.AsReadOnly(copy);
    }
    public long StartSample { get; }
    public IReadOnlyList<VoltageSample> Samples { get; }
}

/// <summary>Each enumeration starts a new synchronized two-channel stream at sample zero.</summary>
public interface IAcquisitionSource
{
    AcquisitionSettings Settings { get; }
    CaptureOrigin Origin { get; }
    string Description { get; }
    IAsyncEnumerable<SampleBlock> ReadAsync(CancellationToken cancellationToken = default);
}
