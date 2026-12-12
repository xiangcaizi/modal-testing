using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.TestSupport;

public static class StabilityReadoutFixture
{
    private static readonly Lazy<ModalProject> Shared = new(() => ModalFocusFixture.Common(false));
    private static readonly Lazy<ModalProject> Vf = new(() =>
    {
        var item = Shared.Value.Measurements[0];
        var scan = AdvancedModalIdentifier.Scan(item.Data.Frf!, new(40, 300, 4, 12) { Method = ModalIdentificationMethod.VectorFitting });
        var fit = AdvancedModalIdentifier.Reconstruct(scan, NoisySharedFixture.Frequencies.Select(f => scan.Poles.MinBy(p => Math.Abs(p.FrequencyHz - f))!.Key));
        return new([new(item.Definition, new(fit.Input, view: new(40, 300, CurveKind.Magnitude), advancedModal: fit))], item.Definition.Id);
    });
    public static ModalProject Create(int method)
    {
        if (method >= 3) return ModalSelectionFixture.Matrix();
        if (method == 2) return Shared.Value;
        if (method == 1) return Vf.Value;
        var shared = Shared.Value; var item = shared.Measurements[0]; var fit = shared.AdvancedSharedModal!.Channels[0];
        return new([new(item.Definition, new(fit.Input, view: new(40, 300, CurveKind.Magnitude), advancedModal: fit))], item.Definition.Id);
    }
}
