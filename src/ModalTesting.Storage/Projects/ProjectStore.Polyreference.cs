using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;
public sealed partial class ProjectStore
{
    private static ComplexDocument ComplexDocument(Complex value) => new(value.Real, value.Imaginary);
    private static PolyreferenceDocument? ToDocument(PolyreferenceAnalysis? result)
    {
        if (result is null) return null;
        var scan = result.Scan; var input = scan.Input;
        var fit = result.Reconstruction;
        return new(PolyreferenceModalResult.Algorithm, input.Measurements.Select(m => m.Definition.Id).ToArray(),
            input.MinimumHz, input.MaximumHz, true, input.Fingerprint, scan.Options, scan.ReferenceSingularRatio,
            scan.Orders.Select(o => new PolyreferenceOrderDocument(o.Degree, o.CompanionDimension, o.EffectiveRank, o.EquationRelativeError, o.Failure,
                o.Poles.Select(p => new PolyreferencePoleDocument(p.Degree, p.Index, p.FrequencyHz, p.DampingRatio, p.Participation.Select(ComplexDocument).ToArray(),
                    p.EigenpairResidual, p.RepeatedCluster, p.PreviousIndex, p.FrequencyChange, p.DampingChange, p.ParticipationMac, p.StableTransitions)).ToArray())).ToArray(),
            fit is null ? null : new(fit.Selected.Select(p => p.Key).ToArray(), fit.Components.Select(v => v.Select(ComplexDocument).ToArray()).ToArray(),
                fit.UpperResiduals.ToArray(), fit.LowerResiduals.ToArray()), result.RealModal?.Data, result.CurrentResult);
    }
    private static PolyreferenceAnalysis? FromDocument(PolyreferenceDocument? d, Measurement[] items)
    {
        if (d is null) return null;
        if (d.Algorithm != PolyreferenceModalResult.Algorithm || d.MeasurementIds is not { Length: >= 1 and <= 128 } ||
            d.MeasurementIds.Distinct().Count() != d.MeasurementIds.Length || d.Options is null || d.Orders is null ||
            d.Orders.Any(o => o is null || o.Poles is null || o.Poles.Any(p => p is null || p.Participation is null || p.Participation.Any(z => z is null))))
            throw new FormatException("多参考识别算法、输入或次数记录不完整。");
        var input = new FrfMatrixInput(d.MeasurementIds.Select(id => items.SingleOrDefault(m => m.Definition.Id == id) ?? throw new FormatException("多参考输入项不存在。")),
            d.MinimumHz, d.MaximumHz, d.ConditionsConfirmed);
        if (input.Fingerprint != d.InputFingerprint || !input.Measurements.Select(m => m.Definition.Id).SequenceEqual(d.MeasurementIds))
            throw new FormatException("多参考输入校验或矩阵顺序不一致。");
        var scan = new PolyreferenceModalResult(input, d.Options, d.Orders.Select(o => new PolyreferenceOrderResult(o.Degree, o.CompanionDimension, o.EffectiveRank, o.EquationRelativeError, o.Failure,
            o.Poles.Select(p => new PolyreferencePole(p.Degree, p.Index, p.FrequencyHz, p.DampingRatio, p.Participation.Select(z => new Complex(z.Real, z.Imaginary)).ToArray(),
                p.EigenpairResidual, p.RepeatedCluster, p.PreviousIndex, p.FrequencyChange, p.DampingChange, p.ParticipationMac, p.StableTransitions)).ToArray())), d.ReferenceSingularRatio);
        if (d.Reconstruction is not { } f)
        {
            if (d.RealModal is not null) throw new FormatException("耦合动力学缺少共同模态重构。");
            return new(scan, currentResult: d.CurrentResult ?? CommonModalResultKind.Original);
        }
        if (f.SelectedKeys is null || f.Components is null || f.Components.Any(v => v is null || v.Any(z => z is null)) || f.UpperResiduals is null || f.LowerResiduals is null)
            throw new FormatException("多参考重构记录不完整。");
        var selected = PolyreferenceReconstruction.ValidateSelection(scan, f.SelectedKeys);
        var fit = new PolyreferenceReconstruction(scan, selected, f.Components.Select(v => v.Select(z => new Complex(z.Real, z.Imaginary))), f.UpperResiduals, f.LowerResiduals);
        return new(scan, fit, d.RealModal, d.CurrentResult ?? CommonModalResultKind.Original);
    }
}
