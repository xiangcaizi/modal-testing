using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ModalTesting.Core.Models;

public sealed record VersionMode(string Key, double FrequencyHz, double DampingRatio)
{
    public string Label => $"{FrequencyHz:G8} Hz · ζ {DampingRatio:P3} · {Key}";
}
public sealed class ModalAnalysisVersion
{
    public const int MaximumCount = 20;
    public const string InputIdentityAlgorithm = "modal-version-input-v2-name-independent";
    public ModalAnalysisVersion(Guid id, string name, DateTimeOffset createdUtc, IEnumerable<Measurement> measurements,
        PolyreferenceAnalysis? polyreference = null, AdvancedSharedModalResult? shared = null, Guid? singleMeasurementId = null)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length > 80 || name != name.Trim() || name.Any(char.IsControl) ||
            createdUtc.Offset != TimeSpan.Zero || createdUtc == default || (polyreference is not null ? 1 : 0) + (shared is not null ? 1 : 0) + (singleMeasurementId is not null ? 1 : 0) != 1)
            throw new ArgumentException("分析版本需要唯一身份、1—80 字名称、UTC 时间以及一种已计算的高级分析。");
        var ids = singleMeasurementId is { } singleId ? [singleId] : polyreference?.Scan.Input.Measurements.Select(m => m.Definition.Id).ToArray() ?? shared!.Input.Channels.Select(c => c.Definition.Id).ToArray();
        var source = measurements.ToDictionary(m => m.Definition.Id);
        var items = ids.Select(id => source.TryGetValue(id, out var m) ? new Measurement(m.Definition,
            new MeasurementData(m.Data.Frf, view: m.Data.View, signalTransfer: m.Data.SignalTransfer, advancedModal: singleMeasurementId is not null
                ? m.Data.AdvancedModal ?? throw new ArgumentException("单响应版本需要已计算的高级扫描。") : null)) : throw new ArgumentException("版本输入不完整。")).ToArray();
        Snapshot = new(items, items[0].Definition.Id, advancedSharedModal: shared, polyreference: polyreference);
        Id = id; Name = name; CreatedUtc = createdUtc; InputIdentity = Identify(items);
    }
    public Guid Id { get; }
    public string Name { get; }
    public DateTimeOffset CreatedUtc { get; }
    public ModalProject Snapshot { get; }
    public string InputIdentity { get; }
    public AdvancedModalResult? Single => Snapshot.SelectedMeasurement.Data.AdvancedModal;
    public bool IsSingle => Single is not null;
    public string Method => Single is { } single ? "单响应 " + single.Options.MethodLabel + (single.Refinement is { } refined ? " + " + (refined.Data.Weighting == SharedRefinementWeighting.H1OutputNoise ? "H1 噪声精修" : "普通精修") + (single.RefinementAdopted ? "（已采用）" : "（未采用）") : "") : Snapshot.Polyreference is not null ? "矩阵 pLSCF" : Snapshot.AdvancedSharedModal?.Refinement is { } r
        ? "共享 LSCF + " + (r.Data.Weighting == SharedRefinementWeighting.H1OutputNoise ? "H1 噪声精修" : "等通道精修") : "共享极点 LSCF";
    public double MinimumHz => Single?.Options.MinimumHz ?? Snapshot.Polyreference?.Scan.Input.MinimumHz ?? Snapshot.AdvancedSharedModal!.Input.Options.MinimumHz;
    public double MaximumHz => Single?.Options.MaximumHz ?? Snapshot.Polyreference?.Scan.Input.MaximumHz ?? Snapshot.AdvancedSharedModal!.Input.Options.MaximumHz;
    public IReadOnlyList<VersionMode> Modes => Single is { } single ? single.AdoptedRefinement is { } refined
        ? refined.Data.Poles.Select(p=>new VersionMode(p.OriginalKey,p.FrequencyHz,p.DampingRatio)).ToArray()
        : single.SelectedPoles.Select(p=>new VersionMode(p.Key,p.FrequencyHz,p.DampingRatio)).ToArray() : Snapshot.Polyreference is { } p
        ? p.Reconstruction?.Selected.Select(m => new VersionMode(m.Key, m.FrequencyHz, m.DampingRatio)).ToArray() ?? []
        : Snapshot.AdvancedSharedModal!.Refinement is { } r ? r.Data.Poles.Select(m => new VersionMode(m.OriginalKey, m.FrequencyHz, m.DampingRatio)).ToArray()
        : Snapshot.AdvancedSharedModal.Scan.SelectedPoles.Select(m => new VersionMode(m.Key, m.FrequencyHz, m.DampingRatio)).ToArray();
    public IReadOnlyDictionary<Guid, double?> Errors => Single is { } single ? new Dictionary<Guid,double?> { [Snapshot.SelectedMeasurement.Definition.Id] = single.AdoptedRefinement?.RelativeErrors[0] ?? single.RelativeError } : Snapshot.Polyreference is { } p
        ? p.Scan.Input.Measurements.Select((m, i) => (m.Definition.Id, Error: p.Reconstruction?.RelativeErrors[i])).ToDictionary(v => v.Id, v => v.Error)
        : Snapshot.AdvancedSharedModal!.Input.Channels.Select((c, i) => (c.Definition.Id, Error: (double?)Snapshot.AdvancedSharedModal.Refinement?.RelativeErrors[i] ?? Snapshot.AdvancedSharedModal.Channels[i].RelativeError)).ToDictionary(v => v.Id, v => v.Error);
    public ModalAnalysisVersion Rename(string name) => new(Id, name, CreatedUtc, Snapshot.Measurements, Snapshot.Polyreference, Snapshot.AdvancedSharedModal, IsSingle ? Snapshot.SelectedMeasurement.Definition.Id : null);
    public bool MatchesInputs(IEnumerable<Measurement> current)
    {
        var ids = Snapshot.Measurements.Select(m => m.Definition.Id).ToHashSet(); var items = current.Where(m => ids.Contains(m.Definition.Id)).ToArray();
        return items.Length == ids.Count && items.All(m => m.Data.Frf is not null) && Identify(items) == InputIdentity;
    }
    private static string Identify(IEnumerable<Measurement> items)
    {
        using var stream = new MemoryStream(); using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        {
            writer.Write(InputIdentityAlgorithm);
            foreach (var m in items.OrderBy(m => m.Definition.Id))
            {
                var f = m.Data.Frf!; writer.Write(JsonSerializer.Serialize(new { m.Definition.Id, m.Definition.Response, m.Definition.Excitation })); writer.Write(f.Source); writer.Write(f.SourceUnit.Symbol); writer.Write((int)f.UnitOrigin);
                writer.Write(m.Data.SignalTransfer?.Spectrum.Fingerprint ?? ""); writer.Write(f.Samples.Count);
                foreach (var p in f.Samples) { writer.Write(p.FrequencyHz); writer.Write(p.Value.Real); writer.Write(p.Value.Imaginary); }
            }
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
    public static IReadOnlyList<ModalAnalysisVersion> Validate(IEnumerable<ModalAnalysisVersion>? versions)
    {
        var values = versions?.Take(MaximumCount + 1).ToArray() ?? [];
        if (values.Length > MaximumCount || values.Any(v => v is null) || values.Select(v => v.Id).Distinct().Count() != values.Length ||
            values.Select(v => v.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Length ||
            values.Sum(v => v.Snapshot.Measurements.Sum(m => (long)m.Data.Frf!.Samples.Count)) > 1_000_000)
            throw new ArgumentException("最多保留 20 个分析版本、合计 100 万个输入频点；名称和身份不能重复。");
        return Array.AsReadOnly(values);
    }
}

public sealed partial class ModalVersionComparison(ModalAnalysisVersion a, ModalAnalysisVersion b)
{
    public ModalAnalysisVersion A { get; } = a;
    public ModalAnalysisVersion B { get; } = b;
    public bool InputsMatch => A.InputIdentity == B.InputIdentity;
    public bool ErrorsComparable => InputsMatch && A.MinimumHz == B.MinimumHz && A.MaximumHz == B.MaximumHz;
    public string Status => !InputsMatch ? "输入、测点或来源不同：仅并列查看，不计算差值。" : !ErrorsComparable
        ? "输入相同，分析频段不同：候选可人工对照；逐组合误差仅并列显示，不计算误差差值。" : "输入与频段相同：可比较逐组合误差；请人工指定候选对，不自动认定为同一模态。";
}
