using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static AdvancedSharedModalDocument? ToDocument(AdvancedSharedModalResult? r) => r is null ? null : new(
        AdvancedSharedModalResult.Algorithm, true, r.Input.Channels.Select(c => c.Definition.Id).ToArray(), r.Input.Fingerprint,
        r.Input.Options, r.Scan.Orders.ToArray(), r.Channels.Select((c,i) => new AdvancedSharedChannelDocument(r.Input.Channels[i].Definition.Id,
            c.Selected.ToArray(), c.UpperResidual, c.LowerResidual)).ToArray(), r.Consistency is not { } s ? null : new(SharedModalConsistency.Algorithm,s.Options,
            s.Estimates.Select(e=>new SharedOrderEstimateDocument(e.Order,e.Failure,e.Channels.Select(c=>new AdvancedSharedChannelDocument(c.MeasurementId,c.Residues.ToArray(),c.UpperResidual,c.LowerResidual)).ToArray())).ToArray()), r.Refinement?.Data, r.CurrentResult, r.RealRefinement?.Data);

    private static void ValidateAdvancedShared(AdvancedSharedModalDocument? r)
    {
        if (r is null) return;
        if (r.Algorithm != AdvancedSharedModalResult.Algorithm || !r.ReferenceConfirmed || r.Options is null || r.Orders is null ||
            r.MeasurementIds is not { Length: >= 2 and <= 32 } || r.MeasurementIds.Distinct().Count() != r.MeasurementIds.Length ||
            r.Channels is null || r.Channels.Length != r.MeasurementIds.Length || r.Channels.Any(c => c is null || c.Residues is null) ||
            !r.Channels.Select(c => c.MeasurementId).SequenceEqual(r.MeasurementIds)) throw new FormatException("共享极点算法、参考声明、响应顺序或参数无效。");
        CheckText(r.InputFingerprint, "共享极点输入校验"); r.Options.Validate();
        if(r.Consistency is { } s && (s.Algorithm!=SharedModalConsistency.Algorithm || s.Options is null || s.Estimates is null || s.Estimates.Any(e=>e is null || e.Channels is null || e.Channels.Any(c=>c is null || c.Residues is null))))
            throw new FormatException("响应一致性算法或逐阶重构记录无效。");
    }
    private static AdvancedSharedModalResult? FromDocument(AdvancedSharedModalDocument? r, Measurement[] items)
    {
        if (r is null) return null;
        var selected = r.MeasurementIds.Select(id => items.SingleOrDefault(m => m.Definition.Id == id)
            ?? throw new FormatException("共享极点引用了不存在的频响项。")).ToArray();
        var input = new AdvancedSharedModalInput(selected, r.Options, r.ReferenceConfirmed);
        if (input.Fingerprint != r.InputFingerprint) throw new FormatException("共享极点结果与测点定义或输入频响的校验不一致。");
        var channels=r.Channels.Select((c,i) => new AdvancedModalResult(input.Channels[i].Response, r.Options, r.Orders, c.Residues, c.UpperResidual, c.LowerResidual)).ToArray();
        var consistency=r.Consistency is not { } s ? null : new SharedModalConsistency(input,channels[0],s.Options,s.Estimates.Select(e=>
            new SharedOrderEstimate(e.Order,e.Failure,e.Channels.Select(c=>new SharedChannelEstimate(c.MeasurementId,c.Residues,c.UpperResidual,c.LowerResidual)).ToArray())));
        return new(input,channels,consistency,r.Refinement,r.CurrentResult ?? CommonModalResultKind.Original,r.RealRefinement);
    }
}
