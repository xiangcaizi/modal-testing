using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace ModalTesting.Core.Models;

public sealed record SharedModalChannel(MeasurementDefinition Definition, FrequencyResponse Response,
    IReadOnlyList<FrfSample> Samples, SpectralFitInput? SpectralInput);

/// <summary>One fixed reference, one response axis, identical frequency rows. No interpolation or phase guessing.</summary>
public sealed class SharedModalInput
{
    public const int MaximumChannels = 32;
    public SharedModalInput(IEnumerable<Measurement> measurements, MultiModeSource source, double minimumHz, double maximumHz,
        IEnumerable<double> initialFrequencies, bool referenceConfirmed, LocalModalSearchSettings? searchSettings = null)
    {
        ArgumentNullException.ThrowIfNull(measurements); ArgumentNullException.ThrowIfNull(initialFrequencies);
        if (!referenceConfirmed) throw new ArgumentException("请确认这些频响来自同一结构状态、同一固定激励参考，且保留相位、标定及方向约定。");
        if (!Enum.IsDefined(source)) throw new ArgumentException("共同拟合的数据来源无效。");
        var items = measurements.Take(MaximumChannels + 1).ToArray(); var seeds = initialFrequencies.Take(5).ToArray();
        if (items.Length is < 2 or > MaximumChannels || items.Any(m => m is null) || items.Select(m => m.Definition.Id).Distinct().Count() != items.Length)
            throw new ArgumentException("请选择 2—32 个不同的测量项。");
        var reference = items[0].Definition.Excitation; var axis = Axis(items[0].Definition.Response.Direction);
        if (reference.Code.Length == 0 || reference.Direction == MeasurementDirection.Unknown || axis == "?")
            throw new ArgumentException("共同拟合需要明确的激励点、激励方向和响应方向。");
        if (items.Any(m => m.Definition.Excitation != reference)) throw new ArgumentException("所选项的激励点、方向或坐标不一致；首版需要同一固定参考。");
        if (items.Any(m => m.Definition.Response.Code.Length == 0 || Axis(m.Definition.Response.Direction) != axis))
            throw new ArgumentException("请填写响应点编号，并使用同一响应轴（允许正负方向不同）。");
        if (items.Select(m => m.Definition.Response.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length)
            throw new ArgumentException("所选项存在重复响应自由度；同一测点同一响应轴只能选择一次。");
        var channels = new List<SharedModalChannel>();
        foreach (var item in items)
        {
            SpectralFitInput? derived = null;
            if (source == MultiModeSource.ImpactSpectra)
            {
                var spectrum = item.Data.Spectra ?? throw new ArgumentException($"{item.Definition.Name} 缺少当前有效 H1。");
                if (spectrum.Options != items[0].Data.Spectra!.Options) throw new ArgumentException("所选 H1 的窗函数或去均值设置不一致。");
                if (spectrum.Settings.Force.Point != reference.Code || ParseDirection(spectrum.Settings.Force.Direction) != reference.Direction ||
                    spectrum.Settings.Response.Point != item.Definition.Response.Code || ParseDirection(spectrum.Settings.Response.Direction) != item.Definition.Response.Direction)
                    throw new ArgumentException($"{item.Definition.Name} 的测点定义与原始采集通道点号/方向不一致。");
                derived = new(spectrum, minimumHz, maximumHz);
            }
            var response = derived?.Response ?? item.Data.Frf ?? throw new ArgumentException($"{item.Definition.Name} 缺少频响数据；请导入 FRF 或将计算好的 H1 加入工程。");
            var selected = MultiModeFitResult.SelectBand(response, derived?.Response.MinimumFrequencyHz ?? minimumHz,
                derived?.Response.MaximumFrequencyHz ?? maximumHz, seeds);
            if (channels.Count > 0 && !channels[0].Samples.Select(p => p.FrequencyHz).SequenceEqual(selected.Select(p => p.FrequencyHz)))
                throw new ArgumentException("所选频段的频率网格不同；请准备相同频点的数据，不自动插值或补零。");
            channels.Add(new(item.Definition, response, Array.AsReadOnly(selected), derived));
        }
        if ((long)channels.Count * channels[0].Samples.Count > 200_000) throw new ArgumentException("共同拟合最多处理 20 万个复数频点，请缩小频段或减少测点。");
        Source = source; MinimumHz = minimumHz; MaximumHz = maximumHz; InitialFrequencies = Array.AsReadOnly(seeds);
        Channels = channels.AsReadOnly(); ResponseAxis = axis;
        searchSettings?.Validate(Channels[0].Samples[0].FrequencyHz, Channels[0].Samples[^1].FrequencyHz, InitialFrequencies);
        SearchSettings = searchSettings?.Snapshot(); Fingerprint = ComputeFingerprint();
    }
    public MultiModeSource Source { get; }
    public LocalModalSearchSettings? SearchSettings { get; }
    public double MinimumHz { get; }
    public double MaximumHz { get; }
    public string ResponseAxis { get; }
    public bool ReferenceConfirmed => true;
    public IReadOnlyList<double> InitialFrequencies { get; }
    public IReadOnlyList<SharedModalChannel> Channels { get; }
    public string Fingerprint { get; }
    public bool Matches(IEnumerable<Measurement> measurements)
    {
        var items = measurements.ToDictionary(m => m.Definition.Id);
        return Channels.All(c => items.TryGetValue(c.Definition.Id, out var m) && m.Definition.Name == c.Definition.Name &&
            m.Definition.Response == c.Definition.Response && m.Definition.Excitation == c.Definition.Excitation &&
            (Source == MultiModeSource.ImportedFrf ? ReferenceEquals(m.Data.Frf, c.Response) : ReferenceEquals(m.Data.Spectra, c.SpectralInput!.Spectrum)));
    }
    public static string Axis(MeasurementDirection d) => d switch
    { MeasurementDirection.PositiveX or MeasurementDirection.NegativeX => "X", MeasurementDirection.PositiveY or MeasurementDirection.NegativeY => "Y", MeasurementDirection.PositiveZ or MeasurementDirection.NegativeZ => "Z", _ => "?" };
    public static int Sign(MeasurementDirection d) => d is MeasurementDirection.NegativeX or MeasurementDirection.NegativeY or MeasurementDirection.NegativeZ ? -1 : 1;
    public static MeasurementDirection ParseDirection(string text) => text.Trim().Replace('−', '-') switch
    { "+X" => MeasurementDirection.PositiveX, "-X" => MeasurementDirection.NegativeX, "+Y" => MeasurementDirection.PositiveY, "-Y" => MeasurementDirection.NegativeY, "+Z" => MeasurementDirection.PositiveZ, "-Z" => MeasurementDirection.NegativeZ, _ => MeasurementDirection.Unknown };
    private string ComputeFingerprint()
    {
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
        writer.Write(SharedModalResult.Algorithm); writer.Write((int)Source); writer.Write(MinimumHz); writer.Write(MaximumHz);
        foreach (var seed in InitialFrequencies) writer.Write(seed);
        if (SearchSettings is not null) writer.Write(System.Text.Json.JsonSerializer.Serialize(SearchSettings));
        foreach (var c in Channels)
        {
            writer.Write(c.Definition.Id.ToByteArray()); writer.Write(c.Definition.Name);
            foreach (var p in new[] { c.Definition.Response, c.Definition.Excitation })
            {
                writer.Write(p.Code); writer.Write((int)p.Direction);
                foreach (var v in new[] { p.XMetres, p.YMetres, p.ZMetres }) { writer.Write(v.HasValue); if (v.HasValue) writer.Write(v.Value); }
            }
            writer.Write(c.Response.Source); writer.Write(c.Response.SourceUnit.Symbol); writer.Write((int)c.Response.UnitOrigin);
            writer.Write(c.SpectralInput?.SourceFingerprint ?? "");
            foreach (var p in c.Response.Samples) { writer.Write(p.FrequencyHz); writer.Write(p.Value.Real); writer.Write(p.Value.Imaginary); }
        }
        writer.Flush(); return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}
