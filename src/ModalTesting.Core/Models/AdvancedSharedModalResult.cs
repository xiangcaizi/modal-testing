using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ModalTesting.Core.Models;

/// <summary>Single fixed reference, calibrated receptance responses on identical frequency rows.</summary>
public sealed class AdvancedSharedModalInput
{
    public AdvancedSharedModalInput(IEnumerable<Measurement> measurements, ModalScanOptions options, bool referenceConfirmed)
    {
        ArgumentNullException.ThrowIfNull(measurements); ArgumentNullException.ThrowIfNull(options); options.Validate();
        if (options.Method != ModalIdentificationMethod.Lscf) throw new ArgumentException("共同模态当前使用 LSCF；VF 请在单响应模态分析中选择。");
        if (!referenceConfirmed) throw new ArgumentException("请确认同一结构状态、同一固定激励参考，以及标定、相位和方向约定一致。");
        var items = measurements.Take(33).ToArray();
        if (items.Length is < 2 or > 32 || items.Any(m => m is null) || items.Select(m => m.Definition.Id).Distinct().Count() != items.Length)
            throw new ArgumentException("共享极点识别需要 2—32 个不同的频响项。");
        var reference = items[0].Definition.Excitation;
        if (reference.Code.Length == 0 || reference.Direction == MeasurementDirection.Unknown || items.Any(m => m.Definition.Excitation != reference))
            throw new ArgumentException("所有频响须有相同且明确的固定激励点、方向及坐标。");
        if (items.Any(m => m.Definition.Response.Code.Length == 0 || m.Definition.Response.Direction == MeasurementDirection.Unknown) ||
            items.Select(m => (m.Definition.Response.Code.ToUpperInvariant(), SharedModalInput.Axis(m.Definition.Response.Direction))).Distinct().Count() != items.Length)
            throw new ArgumentException("请明确每个响应点及方向；同一测点同一轴只能选择一次。");
        var channels = new List<SharedModalChannel>();
        foreach (var item in items)
        {
            var response = item.Data.Frf ?? throw new ArgumentException($"{item.Definition.Name} 缺少频响；请先将 H1 加入工程或导入 FRF。");
            FrfSample[] band;
            try { band = AdvancedModalResult.SelectBand(response, options); }
            catch (ArgumentException e) { throw new ArgumentException(item.Definition.Name + "：" + e.Message, e); }
            if (channels.Count > 0 && !channels[0].Samples.Select(p => p.FrequencyHz).SequenceEqual(band.Select(p => p.FrequencyHz)))
                throw new ArgumentException(item.Definition.Name + "：频率网格不一致；不自动插值或补零。");
            channels.Add(new(item.Definition, response, Array.AsReadOnly(band), null));
        }
        if ((long)channels.Count * channels[0].Samples.Count > 200_000) throw new ArgumentException("最多处理 20 万个复数频点，请缩小频段或减少响应。");
        Channels = channels.AsReadOnly(); Options = options;
        Transfers = Array.AsReadOnly(items.Select(m => m.Data.SignalTransfer).ToArray());
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        {
            writer.Write(AdvancedSharedModalResult.Algorithm); writer.Write(JsonSerializer.Serialize(options));
            foreach (var c in Channels)
            {
                writer.Write(JsonSerializer.Serialize(c.Definition)); writer.Write(c.Response.Source);
                writer.Write(c.Response.SourceUnit.Symbol); writer.Write((int)c.Response.UnitOrigin);
                foreach (var p in c.Response.Samples) { writer.Write(p.FrequencyHz); writer.Write(p.Value.Real); writer.Write(p.Value.Imaginary); }
            }
        }
        Fingerprint = Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
    public IReadOnlyList<SharedModalChannel> Channels { get; }
    public ModalScanOptions Options { get; }
    public string Fingerprint { get; }
    public IReadOnlyList<ModalTesting.Core.Signals.SignalTransferInput?> Transfers { get; }
    public bool Matches(IEnumerable<Measurement> measurements)
    {
        var items = measurements.ToDictionary(m => m.Definition.Id);
        return Channels.All(c => items.TryGetValue(c.Definition.Id, out var m) && m.Definition.Name == c.Definition.Name && m.Definition.Response == c.Definition.Response && m.Definition.Excitation == c.Definition.Excitation && ReferenceEquals(m.Data.Frf, c.Response));
    }
}

public sealed record AdvancedComplexShape(string PoleKey, Guid AnchorMeasurementId, IReadOnlyList<Complex> Components);

/// <summary>One common order scan, separate complex residues and residual terms for every response.</summary>
public sealed class AdvancedSharedModalResult
{
    public const string Algorithm = "simo-lscf-equal-channel-lsfd-v1";
    public AdvancedSharedModalResult(AdvancedSharedModalInput input, IEnumerable<AdvancedModalResult> channels, SharedModalConsistency? consistency = null, SharedRefinementData? refinement = null, CommonModalResultKind currentResult = CommonModalResultKind.Original, SharedRefinementData? realRefinement = null)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(channels);
        var results = channels.ToArray();
        if (results.Length != input.Channels.Count || results.Any(r => r is null)) throw new ArgumentException("共享极点结果的响应数量无效。");
        var first = results[0];
        for (var i = 0; i < results.Length; i++)
        {
            var r = results[i];
            if (!ReferenceEquals(r.Input, input.Channels[i].Response) || r.Options != input.Options ||
                !r.Selected.Select(p => p.PoleKey).SequenceEqual(first.Selected.Select(p => p.PoleKey)) ||
                r.Orders.Count != first.Orders.Count || r.Orders.Where((s,j) => s.Order != first.Orders[j].Order || s.EffectiveRank != first.Orders[j].EffectiveRank ||
                    s.ExcludedPoles != first.Orders[j].ExcludedPoles || s.Failure != first.Orders[j].Failure || !s.Poles.SequenceEqual(first.Orders[j].Poles)).Any())
                throw new ArgumentException("各响应必须绑定同一输入快照、阶次扫描和所选共同极点。");
        }
        if(consistency is not null && (!ReferenceEquals(consistency.Input,input) || !consistency.Scan.Poles.SequenceEqual(first.Poles) || !consistency.Scan.Orders.Select(o=>(o.Order,o.Failure,o.EffectiveRank,o.ExcludedPoles)).SequenceEqual(first.Orders.Select(o=>(o.Order,o.Failure,o.EffectiveRank,o.ExcludedPoles)))))
            throw new ArgumentException("响应一致性记录与共享扫描不一致。");
        Consistency=consistency;
        Input = input; Channels = Array.AsReadOnly(results);
        EqualChannelError = first.Selected.Count == 0 ? null : Math.Sqrt(results.Average(r => r.RelativeError!.Value * r.RelativeError.Value));
        var shapes = new List<AdvancedComplexShape>();
        for (var j = 0; j < first.Selected.Count; j++)
        {
            var values = results.Select((r,i) => new Complex(r.Selected[j].Real, r.Selected[j].Imaginary) *
                SharedModalInput.Sign(input.Channels[i].Definition.Response.Direction) * SharedModalInput.Sign(input.Channels[i].Definition.Excitation.Direction)).ToArray();
            var maximum = values.Max(v => v.Magnitude);
            if (maximum == 0) throw new ArgumentException("所选极点在所有响应中的留数均为零。");
            var anchor = Enumerable.Range(0, values.Length).Where(i => values[i].Magnitude >= maximum * (1 - 1e-8))
                .OrderBy(i => input.Channels[i].Definition.Response.Code, StringComparer.Ordinal).ThenBy(i => input.Channels[i].Definition.Response.Direction).First();
            var rotation = Complex.Conjugate(values[anchor] / values[anchor].Magnitude);
            shapes.Add(new(first.Selected[j].PoleKey, input.Channels[anchor].Definition.Id, Array.AsReadOnly(values.Select(v => v / maximum * rotation).ToArray())));
        }
        Shapes = shapes.AsReadOnly();
        Refinement = refinement is null ? null : new SharedModalRefinement(input, Channels, refinement);
        if (refinement?.Algorithm == SharedModalRefinement.SharedRealAlgorithm || realRefinement is not null && realRefinement.Algorithm != SharedModalRefinement.SharedRealAlgorithm)
            throw new ArgumentException("共同精修模型类型与结果位置不一致。");
        RealRefinement = realRefinement is null ? null : new SharedModalRefinement(input, Channels, realRefinement);
        if (!Enum.IsDefined(currentResult) || currentResult == CommonModalResultKind.ComplexRefinement && Refinement is null || currentResult == CommonModalResultKind.RealModal && RealRefinement is null)
            throw new ArgumentException("所选共同模态结果不存在。");
        CurrentResult = currentResult;
    }
    public CommonModalResultKind CurrentResult { get; }
    public AdvancedSharedModalResult WithCurrentResult(CommonModalResultKind kind) => new(Input, Channels, Consistency, Refinement?.Data, kind, RealRefinement?.Data);
    public SharedModalRefinement? Refinement { get; }
    public SharedModalRefinement? RealRefinement { get; }
    public SharedModalConsistency? Consistency { get; }
    public AdvancedSharedModalInput Input { get; }
    public IReadOnlyList<AdvancedModalResult> Channels { get; }
    public AdvancedModalResult Scan => Channels[0];
    public double? EqualChannelError { get; }
    public IReadOnlyList<AdvancedComplexShape> Shapes { get; }
}
