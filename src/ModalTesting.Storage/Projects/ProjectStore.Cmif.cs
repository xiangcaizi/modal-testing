using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;
public sealed partial class ProjectStore
{
    private static CmifDocument? ToDocument(CmifResult? r) => r is null ? null : new(CmifResult.Algorithm,
        r.Input.Measurements.Select(m => m.Definition.Id).ToArray(),r.Input.MinimumHz,r.Input.MaximumHz,true,r.Input.Fingerprint,r.SingularValues.Select(v => v.ToArray()).ToArray());
    private static CmifResult? FromDocument(CmifDocument? d, Measurement[] items)
    {
        if (d is null) return null;
        if (d.Algorithm != CmifResult.Algorithm || d.MeasurementIds is not { Length: >= 1 and <= 128 } || d.SingularValues is null || d.SingularValues.Any(v => v is null))
            throw new FormatException("CMIF 算法或参数不完整。");
        var input = new FrfMatrixInput(d.MeasurementIds.Select(id => items.SingleOrDefault(m => m.Definition.Id == id) ?? throw new FormatException("CMIF 输入项不存在。")),d.MinimumHz,d.MaximumHz,d.ConditionsConfirmed);
        if (input.Fingerprint != d.InputFingerprint) throw new FormatException("CMIF 输入校验不一致。");
        return new(input,d.SingularValues);
    }
}
