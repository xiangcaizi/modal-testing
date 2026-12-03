using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class ModalSelectionInteractionTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-selection-interaction-").FullName;
    private string PathOf(string name) => Path.Combine(directory, name);
    private static readonly Lazy<ModalProject> Shared = new(() => ModalFocusFixture.Common(false));
    private static ModalProject Project(int module)
    {
        if (module == 2) return ModalSelectionFixture.Matrix();
        if (module == 1) return Shared.Value;
        var channel = Shared.Value.AdvancedSharedModal!.Channels[0];
        var item = Shared.Value.Measurements[0];
        return new([new(item.Definition, new(channel.Input, view: new(40, 300, CurveKind.Magnitude), advancedModal: channel))], item.Definition.Id);
    }
    private sealed record Row(string Key, string? Previous, bool Repeated, Func<bool> Included, Action<bool> Set);
    private static Row[] Rows(MainWindowViewModel vm, int module) => module == 2
        ? vm.PolyCandidates.Select(r => new Row(r.Pole.Key, r.Pole.PreviousIndex is { } p ? $"{r.Pole.Degree - 2}:{p}" : null,
            r.Pole.RepeatedCluster, () => r.Included, v => r.Included = v)).ToArray()
        : (module == 1 ? vm.SharedAdvancedRows : vm.AdvancedRows).Select(r => new Row(r.Pole.Key,
            r.Pole.PreviousIndex is { } p ? $"{r.Pole.Order - 2}:{p}" : null, false, () => r.Included, v => r.Included = v)).ToArray();
    private static string[] Keys(MainWindowViewModel vm, int module) => Rows(vm, module).Where(r => r.Included()).Select(r => r.Key).Order().ToArray();
    private static object Result(MainWindowViewModel vm, int module) => module == 2 ? vm.Polyreference! : module == 1 ? vm.AdvancedSharedModal! : vm.AdvancedModal!;
    private static void Toggle(MainWindowViewModel vm, int module, string key)
    { if (module == 2) vm.TogglePolyreferencePole(key); else if (module == 1) vm.ToggleSharedPole(key); else vm.ToggleSinglePole(key); }
    private static void Focus(MainWindowViewModel vm, int module, string key)
    { if (module == 2) vm.SelectPolyreferencePole(key); else vm.SelectPole(key, module == 1); }
    private static PlotModel Plot(MainWindowViewModel vm, int module) => (module == 2 ? vm.PolyStabilityPlot : module == 1 ? vm.SharedAdvancedStabilityPlot : vm.AdvancedStabilityPlot)!;

    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public async Task GraphAndCheckboxReplaceOrdinaryRepresentativesWithoutChangingResultsOrExports(int module)
    {
        await new ProjectStore().SaveFileAsync(PathOf("input.mtproj"), Project(module));
        var vm = new MainWindowViewModel();
        try
        {
            Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")), vm.ErrorMessage);
            var result = Result(vm, module); var committedKeys = Keys(vm, module); var plot = Plot(vm, module);
            var rows = Rows(vm, module); var map = rows.ToDictionary(r => r.Key);
            var child = rows.First(r => !r.Repeated && r.Previous is { } p && map.TryGetValue(p, out var parent) && !parent.Repeated);
            var parent = map[child.Previous!];
            await Export("before.csv");
            Focus(vm, module, child.Key);
            Assert.Equal(committedKeys, Keys(vm, module)); // Looking at a row is not selection for computation.
            var legend = Assert.Single(plot.Legends);
            Assert.True(plot.IsLegendVisible); Assert.Equal(LegendPlacement.Outside, legend.LegendPlacement);
            Assert.Equal(LegendOrientation.Horizontal, legend.LegendOrientation);
            Assert.Equal("当前查看的链", Assert.Single(plot.Series, s => Equals(s.Tag, "candidate-chain")).Title);
            if (module < 2)
                Assert.Equal(new[] { "新候选", "仅频率稳定", "频率与阻尼稳定" }, plot.Series.Take(3).Select(s => s.Title));
            var legendTitles = plot.Series.Select(s => s.Title).ToArray();
            foreach (var row in rows) row.Set(false);
            parent.Set(true); Toggle(vm, module, child.Key);
            Assert.False(parent.Included()); Assert.True(child.Included()); Assert.Single(Keys(vm, module));
            var markers = Assert.Single(plot.Series.OfType<ScatterSeries>(), s => Equals(s.Tag, "included-poles"));
            Assert.Single(markers.Points); Assert.Equal(OxyColor.Parse("#2458A6"), markers.MarkerStroke);
            Assert.Equal(MarkerType.Square, markers.MarkerType);
            Toggle(vm, module, child.Key); Assert.False(child.Included());
            parent.Set(true); child.Set(true); Assert.False(parent.Included()); Assert.True(child.Included());
            Toggle(vm, module, "missing-key"); Assert.True(child.Included());
            Assert.Single(plot.Legends);
            Assert.Equal(legendTitles, plot.Series.Select(s => s.Title));
            Assert.Same(plot, Plot(vm, module)); Assert.Same(result, Result(vm, module)); Assert.False(vm.IsDirty);
            await Export("after.csv"); Assert.Equal(await File.ReadAllTextAsync(PathOf("before.csv")), await File.ReadAllTextAsync(PathOf("after.csv")));
            Assert.True(await vm.SaveProjectAsync(PathOf("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(PathOf("saved.mtproj")), vm.ErrorMessage);
            Assert.Equal(committedKeys, Keys(vm, module));

            async Task Export(string name)
            {
                if (module == 0) Assert.True(await vm.ExportCurrentModalParametersAsync(PathOf(name)), vm.ErrorMessage);
                else { Assert.True(vm.PrepareCommonExport()); Assert.True(await vm.ExportResultsAsync(PathOf(name)), vm.ErrorMessage); }
            }
        }
        finally { vm.DisposeSignals(); }
    }

    [Fact]
    public async Task RepeatedGroupMembersRemainIndependentAndExplicitWholeGroupReplacesTheOldGroup()
    {
        await new ProjectStore().SaveFileAsync(PathOf("input.mtproj"), Project(2));
        var vm = new MainWindowViewModel();
        try
        {
            Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")), vm.ErrorMessage);
            foreach (var row in vm.PolyCandidates) row.Included = false;
            var group = vm.PolyGroups.Last(g => g.PreviousKey is not null && g.Members.Count > 1);
            foreach (var key in group.Members) vm.TogglePolyreferencePole(key);
            Assert.Equal(group.Members.Order(), Keys(vm, 2)); // Same-frequency vectors are not replaced as one ordinary pole.
            var previous = vm.PolyGroups.Single(g => g.Key == group.PreviousKey);
            vm.PolyGroup = previous; vm.SelectPolyGroupCommand.Execute(null);
            Assert.Equal(previous.Members.Order(), Keys(vm, 2));
            Assert.Empty(vm.PolyReconstructionError);
        }
        finally { vm.DisposeSignals(); }
    }

    public void Dispose() => Directory.Delete(directory, true);
}
