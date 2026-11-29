using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

public static class ModalPlotFixture
{
    private static FrequencyResponse WithZeroPoints(FrequencyResponse input) => new(input.Samples.Select((s, i) =>
        new FrfSample(s.FrequencyHz, i is >= 250 and <= 270 ? Complex.Zero : i == 271 ? new Complex(1e-200, -1e-200) : s.Value)),
        input.SourceUnit, input.UnitOrigin, "phase-gap fixture");

    public static ModalProject Create(int path, bool longLabels = false)
    {
        if (path == 2)
        {
            var original = MatrixDynamicsFixture.Create();
            var items = original.Scan.Input.Measurements.Select(m => new Measurement(Define(m.Definition),
                new(WithZeroPoints(m.Data.Frf!), view: m.Data.View))).ToArray();
            var input = new FrfMatrixInput(items, original.Scan.Input.MinimumHz, original.Scan.Input.MaximumHz, true);
            var scan = new PolyreferenceModalResult(input, original.Scan.Options, original.Scan.Orders, original.Scan.ReferenceSingularRatio);
            var before = original.Reconstruction!;
            var components = before.Components.Select((row, i) => i == 0 ? row.Select(_ => Complex.Zero) : row);
            var fit = new PolyreferenceReconstruction(scan, before.Selected, components, new double[input.Values.Count], new double[input.Values.Count]);
            return MatrixDynamicsFixture.Project(new(scan, fit));
        }
        var baseline = RealModalFixture.Create(true);
        var response = WithZeroPoints(baseline.Input);
        var zero = new AdvancedModalResult(response, baseline.Options, baseline.Orders, baseline.Selected.Select(r => r with { Real = 0, Imaginary = 0 }));
        if (path == 0)
        {
            var single = RealModalFixture.Project(zero).Measurements.Single();
            return new([new(Define(single.Definition), single.Data)], single.Definition.Id);
        }
        var itemsShared = Enumerable.Range(0, 2).Select(i => new Measurement(
            Define(new(Guid.NewGuid(), "响应 " + (i + 1), new("P" + (i + 1), MeasurementDirection.PositiveZ), new("F", MeasurementDirection.PositiveZ))),
            new(response, view: new(15, 60, CurveKind.Magnitude)))).ToArray();
        var shared = new AdvancedSharedModalResult(new(itemsShared, baseline.Options, true),
            [zero, new(response, baseline.Options, baseline.Orders, baseline.Selected, baseline.UpperResidual, baseline.LowerResidual)]);
        return new(itemsShared, itemsShared[0].Definition.Id, advancedSharedModal: shared);

        // The same physical point must keep the same label on both sides of a matrix FRF.
        MeasurementDefinition Define(MeasurementDefinition d) => !longLabels ? d : new(d.Id, d.Name.PadRight(80, '测'),
            d.Response with { Code = d.Response.Code.PadRight(80, '点') }, d.Excitation with { Code = d.Excitation.Code.PadRight(80, '点') });
    }
}
