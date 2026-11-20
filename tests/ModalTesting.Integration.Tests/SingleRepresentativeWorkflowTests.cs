using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;
public sealed class SingleRepresentativeWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("single-representative-").FullName;
    private async Task<MainWindowViewModel> Prepare()
    {
        var m = NoisySharedFixture.Create(.001, 7)[1]; var path = Path.Combine(directory, "test.mtproj");
        await new ProjectStore().SaveFileAsync(path, new([m], m.Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(path));
        vm.AnalysisMethod = vm.AnalysisMethods.Single(a => a.Kind == AnalysisFitKind.Advanced); await vm.RunAnalysisAsync();
        vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage); return vm;
    }
    [Fact]
    public async Task AlternativeOnlyChangesDraftSelectionAndCanRoundTripCommittedKeys()
    {
        var vm = await Prepare(); var original = vm.AdvancedModal!; Assert.True(vm.SaveSingleAnalysisVersion()); var history = vm.VersionA;
        Assert.True(vm.SuggestCentralRepresentativesCommand.CanExecute(null)); vm.SuggestCentralRepresentativesCommand.Execute(null);
        Assert.Same(original, vm.AdvancedModal); Assert.Same(history, vm.VersionA);
        var keys = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToHashSet();
        Assert.True(keys.SetEquals(vm.SingleRepresentatives!.CentralKeys));
        Assert.Equal(keys.Count, vm.AdvancedRows.Where(r => r.Included).Select(r => r.ChainKey).Distinct().Count());
        await vm.ReconstructAdvancedAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var path = Path.Combine(directory, "chosen.mtproj"); Assert.True(await vm.SaveProjectAsync(path)); Assert.True(await vm.OpenProjectAsync(path));
        Assert.True(keys.SetEquals(vm.AdvancedModal!.Selected.Select(p => p.PoleKey))); Assert.Equal(30, ProjectStore.FormatVersion);
    }
    [Fact]
    public async Task ChainSelectionKeepsOtherChainsAndLinkedPlotsFollowTheFocusedOrder()
    {
        var vm = await Prepare(); var original = vm.AdvancedModal!;
        var chain = vm.AdvancedRows.GroupBy(r => r.ChainKey).First(g => g.Count() > 3 && g.Any(r => r.Included));
        var row = chain.First(r => !r.Included); var others = vm.AdvancedRows.Where(r => r.ChainKey != row.ChainKey && r.Included).Select(r => r.Pole.Key).ToArray();
        vm.AdvancedCandidate = row;
        Assert.All(vm.SingleChainRows, r => Assert.Equal(row.ChainKey, r.ChainKey));
        Assert.NotSame(vm.SingleChainLocalPlot, vm.SingleCandidateLocalPlot);
        Assert.All(vm.SingleChainTrendPlot!.Series.OfType<ScatterSeries>(), s => Assert.Equal(row.Pole.Order, Assert.Single(s.Points).X));
        vm.SelectOnlyCurrentChainPoleCommand.Execute(null); Assert.Equal(row, Assert.Single(chain, r => r.Included));
        Assert.Equal(others, vm.AdvancedRows.Where(r => r.ChainKey != row.ChainKey && r.Included).Select(r => r.Pole.Key)); Assert.Same(original, vm.AdvancedModal);
        var next = vm.SingleChainOptions.First(c => c.Key != row.ChainKey); vm.SingleChainKey = next.Key; Assert.Equal(next.Key, vm.AdvancedCandidate!.ChainKey);
    }
    [Fact]
    public async Task PendingScanOrPolicyCannotApplyAlternativeSelection()
    {
        var vm = await Prepare(); var keys = vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        vm.AnalysisMinimum = "30"; Assert.False(vm.SuggestCentralRepresentativesCommand.CanExecute(null)); vm.SuggestCentralRepresentativesCommand.Execute(null);
        Assert.Equal(keys, vm.AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key));
        vm.AnalysisMinimum = "20"; vm.SingleCandidateNoiseConfirmed = true; Assert.False(vm.SelectOnlyCurrentChainPoleCommand.CanExecute(null));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
