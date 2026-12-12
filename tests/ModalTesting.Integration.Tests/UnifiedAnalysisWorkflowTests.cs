using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class UnifiedAnalysisWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("unified-analysis-").FullName;
    private string ProjectPath => Path.Combine(directory, "analysis.mtproj");
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".frf");
    private async Task<MainWindowViewModel> Open(ModalProject project)
    {
        await new ProjectStore().SaveFileAsync(ProjectPath, project);
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage); return vm;
    }

    [Fact]
    public async Task SingleFitUsesEditedBandWithoutRequiringPreviewAndExportsTheDisplayedResult()
    {
        var vm = new MainWindowViewModel(); await vm.ImportAsync(Fixture("isolated-mode-clean"), _ => null);
        Assert.NotNull(vm.AnalysisInputPlot); Assert.Equal(601, vm.AnalysisInputRows.Count);
        vm.AnalysisMinimum = "450"; vm.AnalysisMaximum = "550";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(450, vm.FitResult!.MinimumFrequencyHz); Assert.Equal(550, vm.FitResult.MaximumFrequencyHz);
        Assert.InRange(Assert.Single(vm.AnalysisRows).FrequencyHz, 503.249, 503.251);
        Assert.Equal(2, vm.AnalysisResultPlot!.Series.Count); Assert.NotNull(vm.AnalysisResidualPlot);
        Assert.Equal(2, vm.SelectedTab); Assert.False(vm.AnalysisPreviewExpanded);
        vm.ExportAnalysisCommand.Execute(null);
        Assert.Equal(6, vm.SelectedTab); Assert.Equal(ExportSource.ImportedFit, vm.SelectedExportSource!.Kind);
        Assert.Equal(ExportContent.Parameters, vm.SelectedExportContent.Kind);
        Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(ProjectPath));
        Assert.Equal("450", copy.AnalysisMinimum); Assert.Equal("550", copy.AnalysisMaximum);
        Assert.Equal(vm.AnalysisRows, copy.AnalysisRows); Assert.False(copy.IsDirty);
    }

    [Fact]
    public async Task MethodAndSourceSwitchesKeepDraftsAndHideUnrelatedResults()
    {
        var vm = await Open(AnalyticSpectrum.AssessedProject(true)); var joint = vm.MultiMode;
        Assert.True(vm.HasAnalysisResult); Assert.Equal(4, vm.AnalysisChecks.Count);
        await vm.ImportAsync(Fixture("isolated-mode-clean"), _ => null);
        Assert.False(vm.HasAnalysisResult); Assert.Empty(vm.AnalysisRows); Assert.Empty(vm.AnalysisChecks);
        Assert.Null(vm.AnalysisResultPlot); Assert.False(vm.AssessAnalysisCommand.CanExecute(null));
        Assert.False(vm.ExportAnalysisCommand.CanExecute(null)); Assert.Contains("敲击 H1", vm.AnalysisOtherResult);
        vm.AnalysisMinimum = "450"; vm.AnalysisMaximum = "550"; vm.AnalysisSeeds = "480, 520";
        vm.AnalysisMethod = vm.AnalysisMethods[0]; Assert.Equal("450", vm.AnalysisMinimum);
        await vm.RunAnalysisAsync(); var single = vm.FitResult;
        Assert.True(vm.HasAnalysisResult); Assert.Same(joint, vm.MultiMode);
        vm.AnalysisSource = vm.MultiSources[1]; Assert.False(vm.HasAnalysisResult); Assert.Equal("100", vm.AnalysisMinimum);
        vm.AnalysisMethod = vm.AnalysisMethods[1]; Assert.True(vm.HasAnalysisResult); Assert.Equal(2, vm.AnalysisRows.Count);
        vm.ClearAnalysisCommand.Execute(null); Assert.Null(vm.MultiMode); Assert.Same(single, vm.FitResult);
        vm.AnalysisSource = vm.MultiSources[0]; Assert.Equal("450", vm.AnalysisMinimum); Assert.Equal("480, 520", vm.AnalysisSeeds);
        vm.AnalysisMethod = vm.AnalysisMethods[0]; Assert.True(vm.HasAnalysisResult);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task H1RoutesToSelectedSolverAndRetainsConversionAndSource(bool joint)
    {
        var vm = await Open(AnalyticSpectrum.CreateProject(secondMode: joint));
        vm.OpenSpectralAnalysisCommand.Execute(null); Assert.Equal(2, vm.SelectedTab);
        Assert.Equal(MultiModeSource.ImpactSpectra, vm.AnalysisSource.Kind);
        vm.AnalysisMethod = vm.AnalysisMethods[joint ? 1 : 0];
        vm.AnalysisMinimum = "100"; vm.AnalysisMaximum = joint ? "180" : "140"; vm.AnalysisSeeds = "120, 160";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(joint ? 2 : 1, vm.AnalysisRows.Count); Assert.InRange(vm.AnalysisRows[0].FrequencyHz, 119.999, 120.001);
        Assert.Same(vm.Spectra, joint ? vm.MultiMode!.SpectralInput!.Spectrum : vm.SpectralFit!.Input.Spectrum);
        var row = vm.AnalysisInputRows.Single(p => p.FrequencyHz == 120);
        Assert.Equal(-vm.Spectra!.Bins.Single(b => b.FrequencyHz == 120).H1!.Value / Math.Pow(2 * Math.PI * 120, 2), row.Value);
        Assert.DoesNotContain(vm.AnalysisInputRows, p => p.FrequencyHz == 0);
        vm.ExportAnalysisCommand.Execute(null);
        Assert.Equal(joint ? ExportSource.JointFit : ExportSource.ImpactFit, vm.SelectedExportSource!.Kind);
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(ProjectPath));
        Assert.Equal(MultiModeSource.ImpactSpectra, copy.AnalysisSource.Kind); Assert.Equal(vm.AnalysisMethod.Kind, copy.AnalysisMethod.Kind);
        Assert.Equal(vm.AnalysisRows, copy.AnalysisRows); Assert.False(copy.IsDirty);
        copy.RemovePreTriggerMean = !copy.RemovePreTriggerMean;
        Assert.False(copy.HasAnalysisResult); Assert.Null(copy.AnalysisResultPlot); Assert.Null(copy.AnalysisInputPlot);
        Assert.False(copy.RunAnalysisCommand.CanExecute(null));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task ImportedJointFitSupportsManualAndAutomaticRoutes(bool automatic)
    {
        var vm = new MainWindowViewModel(); await vm.ImportAsync(Fixture("overlapping-modes"), _ => null);
        vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisSeeds = automatic ? "" : "470, 530";
        await vm.RunAnalysisAsync(automatic: automatic); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(2, vm.AnalysisRows.Count); Assert.InRange(vm.AnalysisRows[0].FrequencyHz, 479.999, 480.001);
        Assert.InRange(vm.AnalysisRows[1].FrequencyHz, 519.999, 520.001);
        Assert.Equal(automatic ? 4 : 0, vm.AnalysisChecks.Count); Assert.NotEmpty(vm.AnalysisSeeds);
        Assert.Equal(MultiModeSource.ImportedFrf, vm.MultiMode!.Source); Assert.Null(vm.FitResult);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task FailedAndCancelledRunsKeepSavedResultWhileBusyControlsAreLocked(bool joint)
    {
        var vm = new MainWindowViewModel(); await vm.ImportAsync(Fixture(joint ? "overlapping-modes" : "isolated-mode-clean"), _ => null);
        vm.AnalysisMethod = vm.AnalysisMethods[joint ? 1 : 0]; vm.AnalysisSeeds = "470, 530";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var singleResult = vm.FitResult; var jointResult = vm.MultiMode; var rows = vm.AnalysisRows;
        foreach (var invalid in new[] { "bad", "NaN", "700" })
        {
            vm.AnalysisMinimum = invalid; await vm.RunAnalysisAsync(); Assert.True(vm.HasError);
            Assert.Equal(rows, vm.AnalysisRows); Assert.False(vm.IsDirty);
        }
        vm.AnalysisMinimum = "350"; using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await vm.RunAnalysisAsync(cancel.Token);
        Assert.Same(singleResult, vm.FitResult); Assert.Same(jointResult, vm.MultiMode); Assert.False(vm.IsDirty);
        var work = vm.RunAnalysisAsync(); Assert.True(vm.IsBusy); Assert.False(vm.RunAnalysisCommand.CanExecute(null));
        vm.AnalysisSource = vm.MultiSources[1]; vm.AnalysisMethod = vm.AnalysisMethods[joint ? 0 : 1]; vm.AnalysisMinimum = "changed";
        Assert.Equal(MultiModeSource.ImportedFrf, vm.AnalysisSource.Kind); Assert.Equal(joint, vm.IsJointAnalysis); Assert.Equal("350", vm.AnalysisMinimum);
        if (joint) vm.CancelMultiMode(); else vm.CancelFit(); await work;
        Assert.Same(singleResult, vm.FitResult); Assert.Same(jointResult, vm.MultiMode); Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task H1GapStaysEmptyInPreviewAndIsRejectedByBothFittingModes()
    {
        var vm = await Open(AnalyticSpectrum.CreateProject(gap: 121, secondMode: true));
        Assert.Null(vm.AnalysisInputRows.Single(p => p.FrequencyHz == 121).Value);
        vm.AnalysisMinimum = "100"; vm.AnalysisMaximum = "180"; Assert.True(vm.PreviewAnalysisRange());
        var preview = Assert.IsAssignableFrom<LineSeries>(vm.AnalysisInputPlot!.Series[0]);
        Assert.True(double.IsNaN(preview.Points.Single(p => p.X == 121).Y));
        foreach (var method in vm.AnalysisMethods.Where(m => m.Kind != AnalysisFitKind.Advanced))
        {
            vm.AnalysisMethod = method; vm.AnalysisSeeds = "120, 160"; var dirtyBeforeFit = vm.IsDirty; await vm.RunAnalysisAsync();
            Assert.True(vm.HasError); Assert.Contains("缺口", vm.ErrorMessage); Assert.False(vm.HasAnalysisResult); Assert.Equal(dirtyBeforeFit, vm.IsDirty);
        }
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
        Assert.False(vm.CanRunAnalysis); Assert.Null(vm.AdvancedModal);
    }

    [Fact]
    public async Task RawQuantityIsLabelledAndUnsupportedImportedFitRemainsDisabled()
    {
        var input = new FrequencyResponse([new(10, Complex.One), new(20, 2 * Complex.One)], FrfUnit.AccelerationPerNewton, UnitOrigin.FileHeader, "acceleration-input");
        var vm = await Open(new(input, null, null, new(10, 20, CurveKind.Magnitude), null));
        Assert.Equal("m/s²/N", vm.AnalysisTableUnit); Assert.NotNull(vm.AnalysisInputPlot);
        foreach (var method in vm.AnalysisMethods)
        {
            vm.AnalysisMethod = method; Assert.False(vm.RunAnalysisCommand.CanExecute(null));
            await vm.RunAnalysisAsync(); Assert.True(vm.HasError); Assert.False(vm.HasAnalysisResult);
        }
        vm.NewProject(); Assert.Empty(vm.AnalysisInputRows); Assert.Null(vm.AnalysisInputPlot); Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task ThreeStoredResultKindsRoundTripAndCanBeSelectedWithoutLoss()
    {
        var vm = await Open(AnalyticSpectrum.CreateProject());
        await vm.ImportAsync(Fixture("overlapping-modes"), _ => null);
        await vm.RunAnalysisAsync(); Assert.NotNull(vm.FitResult);
        vm.AnalysisSource = vm.MultiSources[1]; await vm.RunAnalysisAsync(); Assert.NotNull(vm.SpectralFit);
        vm.AnalysisSource = vm.MultiSources[0]; vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisSeeds = "470, 530";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); var copy = new MainWindowViewModel(); Assert.True(await copy.OpenProjectAsync(ProjectPath));
        Assert.Equal(vm.FitResult!.Samples, copy.FitResult!.Samples); Assert.Equal(vm.SpectralFit!.Fit.Samples, copy.SpectralFit!.Fit.Samples);
        Assert.Equal(vm.MultiMode!.Fit.Samples, copy.MultiMode!.Fit.Samples); Assert.Equal(2, copy.AnalysisRows.Count);
        copy.AnalysisMethod = copy.AnalysisMethods[0]; Assert.Single(copy.AnalysisRows);
        copy.AnalysisSource = copy.MultiSources[1]; Assert.InRange(Assert.Single(copy.AnalysisRows).FrequencyHz, 119.999, 120.001);
        Assert.True(copy.IsDirty); // The selected source and method now form part of the saved work position.
    }

    [Fact]
    public async Task AssessmentUsesSavedResultAndPreservesUnsubmittedDraft()
    {
        var vm = await Open(AnalyticSpectrum.AssessedProject(false)); var modes = vm.MultiMode!.Fit.Modes;
        vm.AnalysisMinimum = "unsubmitted"; vm.AnalysisMaximum = "190"; vm.AnalysisSeeds = "draft";
        await vm.AssessMultiModeAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal("unsubmitted", vm.AnalysisMinimum); Assert.Equal("190", vm.AnalysisMaximum); Assert.Equal("draft", vm.AnalysisSeeds);
        Assert.Equal(modes, vm.MultiMode!.Fit.Modes); Assert.Equal(100, vm.MultiMode.Fit.MinimumFrequencyHz);
        Assert.Equal(4, vm.AnalysisChecks.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnavailablePerturbationPreservesResultDraftAndExportAfterReopening(bool highCluster)
    {
        var fit = AnalyticSpectrum.GappedMultiFit(highCluster);
        var vm = await Open(new(fit.Input, null, null,
            new(fit.MinimumFrequencyHz, fit.MaximumFrequencyHz, CurveKind.Magnitude), null, multiMode: new(fit)));
        vm.AnalysisMethod = vm.AnalysisMethods[1];
        vm.AnalysisMinimum = "pending"; vm.AnalysisSeeds = "draft";
        var modes = vm.MultiMode!.Fit.Modes;
        await vm.AssessMultiModeAsync();
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.False(vm.IsBusy);
        Assert.Equal(modes, vm.MultiMode!.Fit.Modes);
        Assert.Equal("pending", vm.AnalysisMinimum); Assert.Equal("draft", vm.AnalysisSeeds);
        Assert.Contains("未完成", vm.AnalysisAssessmentSummary);
        Assert.Contains(vm.AnalysisChecks, row => row.Outcome == "未完成");
        Assert.Contains(vm.AnalysisCheckNotes, note => note.Contains("频点"));
        var metrics = vm.MultiMode.Assessment!.Metrics;
        var request = new ResultExportRequest(ExportSource.JointFit, ExportContent.Stability, ExportFormat.Csv);
        var before = Path.Combine(directory, "before.csv"); var after = Path.Combine(directory, "after.csv");
        await new ResultExportWriter().WriteFileAsync(before, ResultExport.Prepare(vm.CaptureProject(), request));
        Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.Equal(metrics, vm.MultiMode!.Assessment!.Metrics);
        Assert.Equal(modes, vm.MultiMode.Fit.Modes);
        await new ResultExportWriter().WriteFileAsync(after, ResultExport.Prepare(vm.CaptureProject(), request));
        Assert.Equal(await File.ReadAllTextAsync(before), await File.ReadAllTextAsync(after));
        Assert.Contains("未完成", await File.ReadAllTextAsync(after));
        var report = AnalysisReport.Prepare(vm.CaptureProject(), ExportSource.JointFit, "检查恢复", "已保存", "0.79.4");
        var table = Assert.Single(report.Tables, t => t.Title == "固定阶数扰动检查");
        Assert.Contains("状态", table.Columns);
        Assert.Contains(table.Rows, r => r.Contains("未完成"));
        vm.DisposeSignals();
    }

    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
