using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.TestSupport;

public static class ModalFocusFixture
{
    public static ModalProject Single()
    {
        var item = NoisySharedFixture.Create(.0001)[1];
        var poles = NoisySharedFixture.Frequencies.Select((f, i) => new ModalPole(8, i, f, .02, PoleStability.New, 0, null, null, null)).ToArray();
        var scan = new AdvancedModalResult(item.Data.Frf!, new(40, 300, 8, 12),
            [new(8, 8, 0, null, poles), new(10, 10, 0, null, []), new(12, 12, 0, null, [])], [], 0, 0);
        var result = AdvancedModalIdentifier.Reconstruct(scan, poles.Select(p => p.Key));
        var definition = new MeasurementDefinition(Guid.NewGuid(), item.Definition.Name, item.Definition.Response, item.Definition.Excitation);
        return new([new(definition, new(result.Input, view: new(40, 300, CurveKind.Magnitude), advancedModal: result))], definition.Id);
    }

    public static ModalProject Common(bool matrix, double noise = .0001)
    {
        if (matrix) return MatrixDynamicsFixture.Project(MatrixDynamicsFixture.Create(modes: 4, noise: noise));
        var items = NoisySharedFixture.Create(noise).Select(m => new Measurement(
            new MeasurementDefinition(Guid.NewGuid(), m.Definition.Name, m.Definition.Response, m.Definition.Excitation), m.Data)).ToArray();
        var scan = AdvancedModalIdentifier.ScanShared(new(items, new(40, 300, 4, 20), true));
        var result = AdvancedModalIdentifier.ReconstructShared(scan, NoisySharedFixture.Frequencies.Select(f => scan.Scan.Poles.MinBy(p => Math.Abs(p.FrequencyHz - f))!.Key));
        return new(items, items[0].Definition.Id, advancedSharedModal: result);
    }
}
