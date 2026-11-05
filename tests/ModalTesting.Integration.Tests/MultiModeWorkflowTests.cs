using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class MultiModeWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("multi-workflow-").FullName;
    private string FilePath => Path.Combine(directory, "joint.mtproj");
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf");
    private static async Task<MainWindowViewModel> Fitted()
    {
        var model = new MainWindowViewModel(); await model.ImportAsync(Fixture, _ => null); await model.FitMultiModeAsync();
        Assert.False(model.HasError, model.ErrorMessage); Assert.NotNull(model.MultiMode); return model;
    }
    [Fact]
    public async Task ImportJointFitPlotsSaveReopenAndNewProjectWork()
    {
        var model = await Fitted(); var fit = model.MultiMode!.Fit;
        Assert.Equal(2, model.MultiRows.Count); Assert.InRange(fit.Modes[0].FrequencyHz, 479.999, 480.001);
        Assert.InRange(fit.Modes[1].FrequencyHz, 519.999, 520.001); Assert.Equal(2, model.SelectedTab);
        foreach (var curve in model.Curves) { model.MultiCurve = curve; Assert.Equal(2, model.MultiPlot!.Series.Count); }
        Assert.Equal(fit.Samples.Count, Assert.IsType<LineSeries>(model.MultiResidualPlot!.Series[0]).Points.Count);
        Assert.True(await model.SaveProjectAsync(FilePath), model.ErrorMessage); var copy = new MainWindowViewModel();
        Assert.True(await copy.OpenProjectAsync(FilePath), copy.ErrorMessage); Assert.Equal(2, copy.SelectedTab);
        Assert.Equal(fit.Modes, copy.MultiMode!.Fit.Modes); Assert.Equal(fit.Samples, copy.MultiMode.Fit.Samples); Assert.False(copy.IsDirty);
        copy.NewProject(); Assert.Null(copy.MultiMode); Assert.Null(copy.MultiPlot); Assert.Empty(copy.MultiRows);
    }
    [Fact]
    public async Task InvalidOrCancelledFitAndFailedOpenKeepSavedResult()
    {
        var model = await Fitted(); Assert.True(await model.SaveProjectAsync(FilePath)); var result = model.MultiMode;
        model.MultiSeeds = "520, 480"; await model.FitMultiModeAsync(); Assert.True(model.HasError); Assert.Same(result, model.MultiMode); Assert.False(model.IsDirty);
        model.MultiSeeds = "480, 520"; var work = model.FitMultiModeAsync(); Assert.True(model.IsBusy); Assert.False(model.FitMultiModeCommand.CanExecute(null));
        model.CancelMultiMode(); await work; Assert.Same(result, model.MultiMode); Assert.False(model.IsDirty);
        Assert.False(await model.OpenProjectAsync(Path.Combine(directory, "missing.mtproj"))); Assert.Same(result, model.MultiMode);
        await model.ImportAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "isolated-mode-clean.frf"), _ => null);
        Assert.Null(model.MultiMode); Assert.Null(model.MultiPlot);
    }
    [Fact]
    public async Task ImportedJointResultIsNotInvalidatedByUnrelatedSpectra()
    {
        var model = await Fitted(); var result = model.MultiMode;
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null); await model.ComputeSpectraAsync();
        model.RemovePreTriggerMean = false; Assert.Same(result, model.MultiMode);
        model.ClearMultiModeCommand.Execute(null); Assert.Null(model.MultiMode); Assert.NotNull(model.Data);
    }
    [Theory] [InlineData("review")] [InlineData("window")] [InlineData("recompute")]
    public async Task SpectralSourceFitsConvertsAndInvalidatesOnlyOnItsOwnInputChanges(string change)
    {
        await new ProjectStore().SaveFileAsync(FilePath, AnalyticSpectrum.MultiProject(true));
        var model = new MainWindowViewModel(); Assert.True(await model.OpenProjectAsync(FilePath));
        // Independent analytic spectral fixture tests conversion and lifecycle, not physical acquisition accuracy.
        await model.FitMultiModeAsync(); Assert.False(model.HasError, model.ErrorMessage);
        var result = model.MultiMode!; Assert.Same(model.Spectra, result.SpectralInput!.Spectrum);
        Assert.InRange(result.Fit.Modes[0].FrequencyHz, 119.999, 120.001);
        await model.ImportAsync(Fixture, _ => null); Assert.Same(result, model.MultiMode);
        await model.CaptureSimulationAsync(false); Assert.Same(result, model.MultiMode);
        if (change == "review") model.AcceptImpactCommand.Execute(null);
        if (change == "window") model.SelectedSpectralWindow = model.SpectralWindows[1];
        if (change == "recompute") await model.ComputeSpectraAsync();
        Assert.Null(model.MultiMode); Assert.Null(model.MultiPlot); Assert.Null(model.CaptureProject().MultiMode);
    }
    public void Dispose() { foreach (var path in Directory.GetFiles(directory)) File.Delete(path); Directory.Delete(directory); }
}
