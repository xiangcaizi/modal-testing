using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Storage.Signals;

internal static class SignalFileFormat
{
    internal static readonly byte[] Magic = "MTSIG001"u8.ToArray();
    internal static readonly byte[] ConfiguredMagic = "MTSIG002"u8.ToArray();
    internal static readonly byte[] MultiChannelMagic = "MTSIG003"u8.ToArray();
    internal static readonly byte[] ConditionedMagic = "MTSIG004"u8.ToArray();
    internal static bool HasConditioning(SignalHeader header) => header.Channels.Any(c => c.ExcitationAmps != 0) ||
        header.Configuration?.Setup.Channels.Any(c => c.Input is not null) == true;
    internal const uint Data = 0x41544144, End = 0x21444E45;
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }, MaxDepth = 16
    };
    internal static readonly JsonSerializerOptions HeaderJson = new(Json)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, AllowDuplicateProperties = false,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };
    internal static byte[] Int32(int value) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, value); return b; }
}

/// <summary>Append-only, two-channel Float64 records. A partial tail never invalidates earlier verified blocks.</summary>
public sealed class SignalFileWriter : ISignalSink
{
    private readonly FileStream file;
    private readonly Stopwatch checkpoint = Stopwatch.StartNew();
    private long count;
    private bool finished, failed;
    private readonly int channels;
    private SignalFileWriter(FileStream file, int channels) { this.file = file; this.channels = channels; }
    public long BytesWritten => file.Position;

    public static async Task<SignalFileWriter> CreateAsync(string path, SignalHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (header.Channels.Count != 2 && header.Configuration is null) throw new ArgumentException("可变通道记录必须保存完整通道配置。");
        if (SignalFileFormat.HasConditioning(header) && header.Configuration is null) throw new ArgumentException("带输入调理的记录必须保存完整通道配置。");
        if (!string.Equals(Path.GetExtension(path), ".mtsignal", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("连续记录文件须使用 .mtsignal 扩展名。");
        var json = JsonSerializer.SerializeToUtf8Bytes(header, SignalFileFormat.HeaderJson);
        if (json.Length > 65536) throw new ArgumentException("记录头过大。");
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            var multiChannel = header.Channels.Count != 2 || header.Configuration?.Setup.Channels.Any(c => c.InputChannel is not null) == true;
            await file.WriteAsync(SignalFileFormat.HasConditioning(header) ? SignalFileFormat.ConditionedMagic : multiChannel ? SignalFileFormat.MultiChannelMagic : header.Configuration is null ? SignalFileFormat.Magic : SignalFileFormat.ConfiguredMagic); await file.WriteAsync(SignalFileFormat.Int32(json.Length));
            await file.WriteAsync(json); await file.WriteAsync(SHA256.HashData(json)); file.Flush(true);
            return new(file, header.Channels.Count);
        }
        catch { await file.DisposeAsync(); throw; }
    }

    public async Task AppendAsync(RawVoltageBlock block)
    {
        if (finished || failed) throw new InvalidOperationException("记录文件已经结束或写入失败。");
        if (block.StartSample != count || block.ChannelCount != channels) throw new InvalidDataException("保存的采样块不连续或通道数不一致。");
        var size = block.SampleCount * channels * 8;
        var buffer = new byte[48 + size];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, SignalFileFormat.Data);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4), block.SampleCount);
        BinaryPrimitives.WriteInt64LittleEndian(buffer.AsSpan(8), count);
        for (var i = 0; i < block.Interleaved.Count; i++)
            BinaryPrimitives.WriteDoubleLittleEndian(buffer.AsSpan(48 + 8 * i), block.Interleaved[i]);
        SHA256.HashData(buffer.AsSpan(48), buffer.AsSpan(16, 32));
        try
        {
            await file.WriteAsync(buffer); count = checked(count + block.SampleCount);
            if (checkpoint.ElapsedMilliseconds >= 1000) { file.Flush(true); checkpoint.Restart(); }
        }
        catch { failed = true; throw; }
    }

    public async Task CompleteAsync(SignalFooter footer)
    {
        if (finished || failed || footer.SampleCount != count || footer.Message is null || footer.Message.Length > 4096 ||
            footer.FinishedUtc == default || footer.FinishedUtc.Offset != TimeSpan.Zero || !Enum.IsDefined(footer.Completion))
            throw new InvalidOperationException("无法结束此记录。");
        var json = JsonSerializer.SerializeToUtf8Bytes(footer, SignalFileFormat.Json);
        var tag = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(tag, SignalFileFormat.End);
        try
        {
            await file.WriteAsync(tag); await file.WriteAsync(SignalFileFormat.Int32(json.Length)); await file.WriteAsync(json);
            await file.FlushAsync(); file.Flush(true); finished = true;
        }
        catch { failed = true; throw; }
    }
    public ValueTask DisposeAsync() => file.DisposeAsync();
}

public sealed class SignalFileReader : ISignalReader, IDisposable
{
    private readonly FileStream file;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<(long Sample, long Offset)> index = [];
    private List<Envelope> overview = [];
    private long overviewBinSamples = 1;
    private long dataEnd;
    private SignalFileReader(FileStream file, SignalHeader header, string path) { this.file = file; Header = header; FilePath = path; }
    public string FilePath { get; }
    public SignalHeader Header { get; }
    public long SampleCount { get; private set; }
    public SignalFooter Footer { get; private set; } = null!;
    public double DurationSeconds => SampleCount / Header.ActualRateHz;
    private int FrameBytes => Header.Channels.Count * 8;

    public static async Task<SignalFileReader> OpenAsync(string path, CancellationToken token = default, IProgress<SignalOperationProgress>? progress = null)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.RandomAccess);
        try
        {
            var magic = new byte[8]; await file.ReadExactlyAsync(magic, token);
            var conditioned = magic.SequenceEqual(SignalFileFormat.ConditionedMagic);
            var multiChannel = conditioned || magic.SequenceEqual(SignalFileFormat.MultiChannelMagic);
            var configured = multiChannel || magic.SequenceEqual(SignalFileFormat.ConfiguredMagic);
            if (!configured && !magic.SequenceEqual(SignalFileFormat.Magic)) throw new FormatException("不是受支持的信号记录格式。");
            var lengthBytes = new byte[4]; await file.ReadExactlyAsync(lengthBytes, token);
            var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
            if (length is < 2 or > 65536) throw new FormatException("记录头长度无效。");
            var json = new byte[length]; await file.ReadExactlyAsync(json, token);
            var hash = new byte[32]; await file.ReadExactlyAsync(hash, token);
            if (!SHA256.HashData(json).SequenceEqual(hash)) throw new FormatException("记录头校验失败。");
            var header = JsonSerializer.Deserialize<SignalHeader>(json, SignalFileFormat.HeaderJson) ?? throw new FormatException("缺少记录头。");
            if (!conditioned && SignalFileFormat.HasConditioning(header)) throw new FormatException("旧记录版本不能携带输入调理或 IEPE 设置。");
            if (configured != (header.Configuration is not null)) throw new FormatException("记录版本与采集配置快照不一致。");
            if (!multiChannel && header.Channels.Count != 2) throw new FormatException("旧记录版本必须恰有两个通道。");
            if (!multiChannel && header.Configuration?.Setup.Channels.Any(c => c.InputChannel is not null) == true) throw new FormatException("旧记录版本不能携带输入绑定字段。");
            var reader = new SignalFileReader(file, header, Path.GetFullPath(path));
            await reader.ScanAsync(token, progress); return reader;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or EndOfStreamException)
        { await file.DisposeAsync(); throw new FormatException("信号文件元数据无效或不完整。", e); }
        catch { await file.DisposeAsync(); throw; }
    }

    private async Task ScanAsync(CancellationToken token, IProgress<SignalOperationProgress>? progress)
    {
        var tag = new byte[4]; var blockHeader = new byte[44]; var payload = new byte[4096 * FrameBytes];
        long blocks = 0; dataEnd = file.Position;
        var clock = Stopwatch.StartNew();
        progress?.Report(new("校验原始记录", 0, file.Length, "字节"));
        while (file.Position < file.Length)
        {
            token.ThrowIfCancellationRequested(); var offset = file.Position;
            if (file.Length - offset < 4) break;
            await file.ReadExactlyAsync(tag, token);
            var type = BinaryPrimitives.ReadUInt32LittleEndian(tag);
            if (type == SignalFileFormat.End)
            {
                if (file.Length - file.Position < 4) break;
                await file.ReadExactlyAsync(tag, token); var length = BinaryPrimitives.ReadInt32LittleEndian(tag);
                if (length is < 2 or > 32768) throw new FormatException("记录结束信息长度无效。");
                if (file.Length - file.Position < length) break;
                var json = new byte[length]; await file.ReadExactlyAsync(json, token);
                var footer = JsonSerializer.Deserialize<SignalFooter>(json, SignalFileFormat.Json);
                if (footer is null || footer.SampleCount != SampleCount || !Enum.IsDefined(footer.Completion) || footer.FinishedUtc == default ||
                    footer.FinishedUtc.Offset != TimeSpan.Zero || footer.Message is null || footer.Message.Length > 4096 || file.Position != file.Length)
                    throw new FormatException("记录结束信息与样本不一致。");
                token.ThrowIfCancellationRequested();
                Footer = footer; progress?.Report(new("校验原始记录", file.Length, file.Length, "字节")); return;
            }
            if (type != SignalFileFormat.Data) throw new FormatException("未知的数据块标记。");
            if (file.Length - file.Position < 44) break;
            await file.ReadExactlyAsync(blockHeader, token);
            var count = BinaryPrimitives.ReadInt32LittleEndian(blockHeader);
            var start = BinaryPrimitives.ReadInt64LittleEndian(blockHeader.AsSpan(4));
            if (count is < 1 or > 4096 || start != SampleCount || start > long.MaxValue - count) throw new FormatException("记录的采样块序号或长度无效。");
            var size = count * FrameBytes;
            if (file.Length - file.Position < size) break;
            await file.ReadExactlyAsync(payload.AsMemory(0, size), token);
            if (!SHA256.HashData(payload.AsSpan(0, size)).AsSpan().SequenceEqual(blockHeader.AsSpan(12, 32))) throw new FormatException("信号样本校验失败，不能作为原始记录分析。");
            for (var i = 0; i < count * Header.Channels.Count; i++)
                if (!double.IsFinite(BinaryPrimitives.ReadDoubleLittleEndian(payload.AsSpan(i * 8)))) throw new FormatException("信号含非有限样本。");
            for (var i = 0; i < count; i++)
            {
                var sample = start + i;
                // Every bin uses the same sample width, including bins appended after compaction.
                // Grouping by file blocks would make the display depend on USB read sizes.
                if (sample / overviewBinSamples >= 2048)
                {
                    var reduced = new List<Envelope>(2048);
                    for (var bin = 0; bin < overview.Count; bin += 2)
                    {
                        var item = overview[bin];
                        if (bin + 1 < overview.Count) item.Merge(overview[bin + 1]);
                        reduced.Add(item);
                    }
                    overview = reduced;
                    overviewBinSamples *= 2;
                }
                var bucket = (int)(sample / overviewBinSamples);
                if (bucket == overview.Count) overview.Add(new Envelope(Header.Channels.Count));
                for (var c = 0; c < Header.Channels.Count; c++)
                    overview[bucket].Add(sample, c, BinaryPrimitives.ReadDoubleLittleEndian(payload.AsSpan(i * FrameBytes + c * 8)));
            }
            if (blocks++ % 256 == 0) index.Add((start, offset));
            SampleCount += count; dataEnd = file.Position;
            if (clock.ElapsedMilliseconds >= 100)
            {
                progress?.Report(new("校验原始记录", file.Position, file.Length, "字节")); clock.Restart();
            }
        }
        Footer = new(SampleCount, DateTimeOffset.UtcNow, SignalCompletion.Interrupted,
            "记录缺少完整结束信息；仅恢复校验通过的连续数据块，未使用不完整尾部。结束时间为恢复时间。");
        token.ThrowIfCancellationRequested();
        progress?.Report(new("校验原始记录", file.Length, file.Length, "字节"));
    }

    public async Task<double[]> ReadChannelAsync(int channel, long start, int count, CancellationToken token = default)
    {
        if (channel < 0 || channel >= Header.Channels.Count || start < 0 || count is < 0 or > 1048576 || start > SampleCount - count)
            throw new ArgumentOutOfRangeException(nameof(count), "读取范围超出记录，单次最多读取 1048576 点。");
        var output = new double[count]; if (count == 0) return output;
        await gate.WaitAsync(token);
        try
        {
            var low = 0; var high = index.Count - 1;
            while (low < high) { var mid = (low + high + 1) / 2; if (index[mid].Sample <= start) low = mid; else high = mid - 1; }
            file.Position = index[low].Offset;
            var header = new byte[48]; var payload = new byte[4096 * FrameBytes]; var end = start + count;
            while (file.Position < dataEnd)
            {
                token.ThrowIfCancellationRequested(); await file.ReadExactlyAsync(header, token);
                var n = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
                var first = BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(8));
                if (first >= end) break;
                if (first + n <= start) { file.Seek(n * (long)FrameBytes, SeekOrigin.Current); continue; }
                await file.ReadExactlyAsync(payload.AsMemory(0, n * FrameBytes), token);
                for (var sample = Math.Max(first, start); sample < Math.Min(first + n, end); sample++)
                    output[sample - start] = BinaryPrimitives.ReadDoubleLittleEndian(payload.AsSpan((int)(sample - first) * FrameBytes + channel * 8));
            }
            return output;
        }
        finally { gate.Release(); }
    }
    public void Dispose() { file.Dispose(); gate.Dispose(); }

    public IReadOnlyList<SignalTimePoint> Overview(int channel)
    {
        if (channel < 0 || channel >= Header.Channels.Count) throw new ArgumentOutOfRangeException(nameof(channel));
        var result = new List<SignalTimePoint>(overview.Count * 2);
        foreach (var e in overview)
        {
            var a = e.MinAt[channel]; var b = e.MaxAt[channel];
            if (a <= b) { result.Add(new(a / Header.ActualRateHz, e.Min[channel])); if (a != b) result.Add(new(b / Header.ActualRateHz, e.Max[channel])); }
            else { result.Add(new(b / Header.ActualRateHz, e.Max[channel])); result.Add(new(a / Header.ActualRateHz, e.Min[channel])); }
        }
        return result.AsReadOnly();
    }
    private sealed class Envelope(int channels)
    {
        public double[] Min { get; } = Enumerable.Repeat(double.PositiveInfinity, channels).ToArray();
        public double[] Max { get; } = Enumerable.Repeat(double.NegativeInfinity, channels).ToArray();
        public long[] MinAt { get; } = new long[channels];
        public long[] MaxAt { get; } = new long[channels];
        public void Add(long at, int c, double v)
        {
            if (v < Min[c]) { Min[c] = v; MinAt[c] = at; } if (v > Max[c]) { Max[c] = v; MaxAt[c] = at; }
        }
        public void Merge(Envelope other)
        {
            for (var c = 0; c < channels; c++)
            {
                if (other.Min[c] < Min[c]) { Min[c] = other.Min[c]; MinAt[c] = other.MinAt[c]; }
                if (other.Max[c] > Max[c]) { Max[c] = other.Max[c]; MaxAt[c] = other.MaxAt[c]; }
            }
        }
    }
}
