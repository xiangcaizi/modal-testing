using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

public static class SharedRealFixture
{
    public static AdvancedSharedModalResult Create(bool driving = true, bool signed = false, bool flipForce = false)
    {
        var matrix = MatrixDynamicsFixture.Create(signed: signed);
        var source = matrix.Scan.Input.Measurements.Where(m => m.Definition.Excitation.Direction == MeasurementDirection.PositiveX).ToArray();
        var items = source.Select((m, i) => new Measurement(new(m.Definition.Id, m.Definition.Name,
            !driving && i == 0 ? m.Definition.Response with { Code = "Remote" } : m.Definition.Response,
            m.Definition.Excitation with { Direction = flipForce ? MeasurementDirection.NegativeX : MeasurementDirection.PositiveX }),
            new(flipForce ? new FrequencyResponse(m.Data.Frf!.Samples.Select(s => new FrfSample(s.FrequencyHz, -s.Value)), ModalTesting.Core.Units.FrfUnit.MetresPerNewton, m.Data.Frf.UnitOrigin, "Reversed force fixture") : m.Data.Frf, view: new(15, 60, CurveKind.Magnitude)))).ToArray();
        var options = new ModalScanOptions(15, 60, 4, 8);
        var input = new AdvancedSharedModalInput(items, options, true);
        var poles = Enumerable.Range(0, 2).Select(i => new ModalPole(4, i, MatrixDynamicsFixture.Frequencies[i] * 1.004,
            MatrixDynamicsFixture.Damping(i) * 1.2, PoleStability.New, 0, null, null, null)).ToArray();
        ModalOrderResult[] orders = [new(4, 4, 0, null, poles), new(6, 6, 0, null, []), new(8, 8, 0, null, [])];
        return new(input, input.Channels.Select((c, i) => new AdvancedModalResult(c.Response, options, orders,
            poles.Select((p, j) => new ModalResidue(p.Key, 0, -(flipForce ? -1 : 1) * (signed && i == 1 ? -1 : 1) *
                MatrixDynamicsFixture.Shape(j, i) * MatrixDynamicsFixture.Shape(j, 0) / (MatrixDynamicsFixture.Masses[j] * 2 * p.Pole.Imaginary))), 0, 0)));
    }
    public static ComplexModalSearchSettings Settings(AdvancedSharedModalResult r, bool previous = false) => new(
        previous ? ComplexModalSeedSource.PreviousComplex : ComplexModalSeedSource.Original, 20, .0001, .199,
        r.Scan.SelectedPoles.Select(p => new RealModalBounds(p.Key, p.FrequencyHz * .8, p.FrequencyHz * 1.2, .0001, .199)).ToArray());
    public static ModalProject Project(AdvancedSharedModalResult r) => new(r.Input.Channels.Select(c => new Measurement(c.Definition, new(c.Response, view: new(15, 60, CurveKind.Magnitude)))),
        r.Input.Channels[0].Definition.Id, advancedSharedModal: r);
}
