using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition;

/// <summary>Replays only the original voltage samples and calibration of a complete saved record.</summary>
public sealed class RecordReplaySource : IAcquisitionSource
{
    private readonly ImpactRecord record;
    private readonly bool paced;
    private readonly int blockSize;
    public RecordReplaySource(ImpactRecord record, bool paced = true, int blockSize = 128)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (blockSize is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(blockSize));
        this.record = record; this.paced = paced; this.blockSize = blockSize;
    }
    public AcquisitionSettings Settings => record.Settings;
    public CaptureOrigin Origin => CaptureOrigin.Replay;
    public string Description => $"工程原始记录回放 / {record.Id} / 原始来源 {record.Origin}";
    public async IAsyncEnumerable<SampleBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (var index = 0; index < record.Samples.Count; index += blockSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var samples = record.Samples.Skip(index).Take(blockSize).ToArray();
            if (paced) await Task.Delay(TimeSpan.FromSeconds(samples.Length / (double)Settings.SampleRateHz), cancellationToken).ConfigureAwait(false);
            yield return new SampleBlock(index, samples);
        }
    }
}
