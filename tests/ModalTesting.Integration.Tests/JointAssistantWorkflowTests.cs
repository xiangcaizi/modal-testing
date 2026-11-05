using System.IO;
using ModalTesting.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using Xunit.Abstractions;

namespace ModalTesting.Integration.Tests;

public sealed class JointAssistantWorkflowTests(ITestOutputHelper output) : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"assistant-workflow-{Guid.NewGuid():N}.mtproj");
    private static string Fixture(string file) => Path.Combine(AppContext.BaseDirectory, "Fixtures", file);
    private static async Task<MainWindowViewModel> Automatic()
    {
        var vm = new MainWindowViewModel(); await vm.ImportAsync(Fixture("overlapping-modes.frf"), _ => null);
        vm.MultiSeeds = "不提供真值"; await vm.AssistMultiModeAsync();
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.NotNull(vm.MultiMode?.Assessment); return vm;
    }
    [Fact]
    public async Task AutomaticImportAnalyzeSaveReopenRecomputeAndInvalidate()
    {
        var vm = await Automatic(); var result = vm.MultiMode!;
        Assert.True(result.Assessment!.IsStable); Assert.Equal(4, vm.MultiChecks.Count);
        Assert.True(await vm.SaveProjectAsync(path)); var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(path));
        Assert.Equal(result.Assessment.Metrics, copy.MultiMode!.Assessment!.Metrics); Assert.Equal(result.Fit.Samples, copy.MultiMode.Fit.Samples);
        Assert.False(copy.IsDirty); await copy.AssistMultiModeAsync(); Assert.False(copy.HasError, copy.ErrorMessage);
        Assert.Equal(result.Fit.Modes, copy.MultiMode!.Fit.Modes);
        copy.MultiSeeds = "1, 2"; copy.MultiSource = copy.MultiSources[1];
        Assert.Contains("自动推荐", copy.MultiAssessmentSummary); Assert.Equal(4, copy.MultiChecks.Count);
        await copy.ImportAsync(Fixture("isolated-mode-clean.frf"), _ => null); Assert.Empty(copy.MultiChecks);
    }
    [Fact]
    public async Task FailedOrCancelledAssistancePreservesSavedResultAndPendingFields()
    {
        var vm = await Automatic(); Assert.True(await vm.SaveProjectAsync(path)); var original = vm.MultiMode;
        vm.MultiMinimum = "0"; await vm.AssistMultiModeAsync(); Assert.True(vm.HasError); Assert.Same(original, vm.MultiMode); Assert.False(vm.IsDirty);
        vm.MultiMinimum = "350"; vm.MultiSeeds = "manual pending";
        var work = vm.AssistMultiModeAsync(); Assert.True(vm.IsBusy); Assert.False(vm.AutoMultiModeCommand.CanExecute(null));
        vm.CancelMultiMode(); await work; Assert.Same(original, vm.MultiMode); Assert.Equal("manual pending", vm.MultiSeeds); Assert.False(vm.IsDirty);
        await vm.AssessMultiModeAsync(new(true)); Assert.Same(original, vm.MultiMode); Assert.False(vm.IsBusy);
        vm.NewProject(); Assert.Empty(vm.MultiChecks); Assert.False(vm.AssessMultiModeCommand.CanExecute(null));
    }
    [Fact]
    public async Task ManualResultCanBeAssessedUsingItsCommittedInputs()
    {
        var vm = new MainWindowViewModel(); await vm.ImportAsync(Fixture("overlapping-modes.frf"), _ => null); await vm.FitMultiModeAsync();
        var fit = vm.MultiMode!.Fit; vm.MultiMinimum = "invalid"; vm.MultiSeeds = "bad"; vm.MultiSource = vm.MultiSources[1];
        await vm.AssessMultiModeAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.Same(fit, vm.MultiMode!.Fit);
        Assert.False(vm.MultiMode.Assessment!.AutomaticSeeds); Assert.True(vm.MultiMode.Assessment.IsStable);
    }
    [Fact]
    public async Task TwoModeTimeRecordsThroughFftAutomaticFitAndPersistence()
    {
        var vm = new MainWindowViewModel(); vm.SelectedScenario = vm.Scenarios.Single(s => s.Kind == SimulationScenario.TwoModes);
        vm.Setup.SampleRate = "16384"; vm.Setup.SampleCount = "32768";
        await vm.CaptureSimulationAsync(false); vm.AcceptImpactCommand.Execute(null);
        await vm.CaptureSimulationAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
        vm.MultiSource = vm.MultiSources[1]; vm.MultiMinimum = "90"; vm.MultiMaximum = "210"; vm.MultiSeeds = "";
        await vm.AssistMultiModeAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var result = vm.MultiMode!; Assert.Equal(MultiModeSource.ImpactSpectra, result.Source); Assert.Equal(2, vm.Spectra!.AverageCount);
        Assert.Contains("simulated-two-mode-v1", vm.ImpactRows[0].Entry.Record.Source);
        var truth = new[] { 120d, 180 }; var damping = new[] { .02, .015 };
        for (var i = 0; i < 2; i++)
        {
            Assert.InRange(Math.Abs(result.Fit.Modes[i].FrequencyHz / truth[i] - 1), 0, .005);
            Assert.InRange(Math.Abs(result.Fit.Modes[i].DampingRatio / damping[i] - 1), 0, .05);
        }
        Assert.InRange(result.Fit.RelativeError, 0, .05); Assert.True(result.Assessment!.IsStable);
        output.WriteLine($"Time-domain two modes: {string.Join(",", result.Fit.Modes.Select(m => $"{m.FrequencyHz:G10}Hz/{m.DampingPercent:G8}%"))}; error={result.Fit.RelativeErrorPercent:G8}%; stable={result.Assessment.IsStable}");
        Assert.True(await vm.SaveProjectAsync(path)); var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(path));
        Assert.Equal(result.Assessment.Metrics, copy.MultiMode!.Assessment!.Metrics);
        Assert.Equal(result.SourceFingerprint, copy.MultiMode.SourceFingerprint);
        await copy.ComputeSpectraAsync(); Assert.Null(copy.MultiMode); await copy.AssistMultiModeAsync(); Assert.False(copy.HasError, copy.ErrorMessage);
        Assert.Equal(result.Fit.Modes, copy.MultiMode!.Fit.Modes);
        copy.ResetImpactReviewCommand.Execute(null); Assert.Null(copy.MultiMode); Assert.Empty(copy.MultiChecks);
    }
    public void Dispose() { if (File.Exists(path)) File.Delete(path); }
}
