using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.TestSupport;

public static class ModalSelectionFixture
{
    // Display/scroll fixture: deliberately many stored modes, not an identification-accuracy benchmark.
    public static ModalProject ManyResults(bool shared)
    {
        var project = SingleOrShared(shared, "many");
        if (shared)
        {
            var scan = project.AdvancedSharedModal!;
            var fit = AdvancedModalIdentifier.ReconstructShared(scan, scan.Channels[0].Orders[0].Poles.Select(p => p.Key));
            return new(project.Measurements, project.SelectedMeasurementId, advancedSharedModal: fit);
        }
        var item = project.SelectedMeasurement;
        var single = item.Data.AdvancedModal!;
        var result = AdvancedModalIdentifier.Reconstruct(single, single.Orders[0].Poles.Select(p => p.Key));
        return new([new(item.Definition, new(result.Input, view: item.Data.View, advancedModal: result))], item.Definition.Id);
    }

    public static ModalProject SingleOrShared(bool shared, string selection)
    {
        var items = NoisySharedFixture.Create(.0001);
        var many = selection == "many";
        var firstOrder = many ? 28 : 4;
        var options = new ModalScanOptions(40, 300, firstOrder, firstOrder + 4);
        var first = Enumerable.Range(0, many ? 14 : 2).Select(i =>
            new ModalPole(firstOrder, i, many ? 60 + 10 * i : i == 0 ? 100 : selection == "near" ? 100.0001 : 100.1,
                .02, PoleStability.New, 0, null, null, null)).ToArray();
        var second = many ? Enumerable.Range(0, 3).Select(i => new ModalPole(30, i, 205 + 10 * i, .02, PoleStability.New, 0, null, null, null)).ToArray() : [];
        ModalOrderResult[] orders = [new(firstOrder, firstOrder, 0, null, first), new(firstOrder + 2, firstOrder + 2, 0, null, second), new(firstOrder + 4, firstOrder + 4, 0, null, [])];
        if (shared)
        {
            var input = new AdvancedSharedModalInput(items, options, true);
            var scan = new AdvancedSharedModalResult(input, input.Channels.Select(c => new AdvancedModalResult(c.Response, options, orders)));
            var result = AdvancedModalIdentifier.ReconstructShared(scan, [first[0].Key]);
            return new(items, items[0].Definition.Id, advancedSharedModal: result);
        }
        else
        {
            var item = items[1]; var scan = new AdvancedModalResult(item.Data.Frf!, options, orders);
            var result = AdvancedModalIdentifier.Reconstruct(scan, [first[0].Key]);
            return new([new(item.Definition, new(result.Input, view: new(40, 300, CurveKind.Magnitude), advancedModal: result))], item.Definition.Id);
        }
    }

    private static readonly Lazy<PolyreferenceModalResult> MatrixScan = new(() =>
        PolyreferenceModalIdentifier.Scan(PolyreferenceFixture.ThreeReferences(middleSpacing: 0), new(2, 12)));
    public static ModalProject Matrix()
    {
        var scan = MatrixScan.Value;
        var fit = PolyreferenceReconstructor.Reconstruct(scan, scan.Orders.Single(o => o.Degree == 8).Poles.Select(p => p.Key));
        return MatrixDynamicsFixture.Project(new(scan, fit));
    }
    public static string[] MatrixConflictKeys(PolyreferenceModalResult scan, bool group)
    {
        if (group)
        {
            var selected = scan.Groups.Last(g => g.PreviousKey is not null);
            var previous = scan.Groups.Single(g => g.Key == selected.PreviousKey);
            return [selected.Members[0], previous.Members[1]];
        }
        var pole = scan.Poles.First(p => p.PreviousIndex is not null);
        return [pole.Key, $"{pole.Degree - 2}:{pole.PreviousIndex}"];
    }
}
