using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Series;
using Xunit.Abstractions;

namespace ModalTesting.Integration.Tests;

public sealed class SpectralFittingWorkflowTests(ITestOutputHelper output) : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-spectral-fit-workflow-").FullName;
    private string FilePath => Path.Combine(directory, "fit.mtproj");
    private static async Task<MainWindowViewModel> Fitted()
    {
        var model = new MainWindowViewModel();
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
        await model.ComputeSpectraAsync(); await model.FitSpectraAsync();
        Assert.False(model.HasError, model.ErrorMessage); Assert.NotNull(model.SpectralFit); return model;
    }

    [Fact]
    public async Task SimulatedCaptureThroughFitAndSaveReopenRetainsResultsAndProvenance()
    {
        var model = await Fitted(); var result = model.SpectralFit!; var fit = result.Fit;
        output.WriteLine(FormattableString.Invariant($"Default simulation: fn={fit.FrequencyHz:G12} Hz; damping={fit.DampingPercent:G12}%; complex error={fit.RelativeErrorPercent:G12}%; warnings={string.Join(";", fit.Warnings)}"));
        // Continuous fitting of sampled, zero-order-held excitation has finite sample bias.
        Assert.InRange(fit.FrequencyHz, 119, 121); Assert.InRange(fit.DampingRatio, .018, .022);
        Assert.Equal(41, fit.Samples.Count); Assert.Equal(2, result.Input.Spectrum.AverageCount);
        Assert.Null(model.Data); Assert.Null(model.FitResult); Assert.Same(model.Spectra, result.Input.Spectrum);
        foreach (var curve in model.Curves)
        {
            model.SpectralFitCurve = curve; Assert.Equal(2, model.SpectralFitPlot!.Series.Count);
            Assert.Equal(41, Assert.IsType<LineSeries>(model.SpectralFitPlot.Series[0]).Points.Count);
        }
        Assert.Equal(41, Assert.IsType<LineSeries>(model.SpectralFitResidualPlot!.Series[0]).Points.Count);
        Assert.True(await model.SaveProjectAsync(FilePath), model.ErrorMessage);
        var restored = new MainWindowViewModel(); Assert.True(await restored.OpenProjectAsync(FilePath), restored.ErrorMessage);
        Assert.Equal(result.Fit.Samples, restored.SpectralFit!.Fit.Samples);
        Assert.Equal(result.Fit.ResidualSamples, restored.SpectralFit.Fit.ResidualSamples);
        Assert.Equal(result.Input.SourceFingerprint, restored.SpectralFit.Input.SourceFingerprint);
        Assert.Equal(fit.FrequencyHz, restored.SpectralFit.Fit.FrequencyHz);
        Assert.Equal(fit.DampingRatio, restored.SpectralFit.Fit.DampingRatio);
        Assert.False(restored.IsDirty); Assert.Equal("100", restored.SpectralFitMinimum);
        restored.NewProject(); Assert.Null(restored.SpectralFit); Assert.Null(restored.SpectralFitPlot); Assert.False(restored.CanFitSpectra);
    }

    [Theory]
    [InlineData("review")] [InlineData("window")] [InlineData("mean")] [InlineData("recompute")]
    public async Task ChangingAcceptedInputsOrProcessingAndRecomputationClearsOldFit(string change)
    {
        var model = await Fitted();
        switch (change)
        {
            case "review": model.ResetImpactReviewCommand.Execute(null); break;
            case "window": model.SelectedSpectralWindow = model.SpectralWindows[1]; break;
            case "mean": model.RemovePreTriggerMean = false; break;
            case "recompute": await model.ComputeSpectraAsync(); break;
        }
        Assert.Null(model.SpectralFit); Assert.Null(model.SpectralFitPlot); Assert.Null(model.SpectralFitResidualPlot);
        Assert.True(model.IsDirty); Assert.Null(model.CaptureProject().SpectralFit);
        Assert.False(model.ClearSpectralFitCommand.CanExecute(null));
    }

    [Fact]
    public async Task PendingCaptureReplayAndNewSetupPreserveFitUntilRecordIsAccepted()
    {
        var model = await Fitted(); var result = model.SpectralFit;
        await model.CaptureSimulationAsync(false); Assert.Same(result, model.SpectralFit);
        model.RejectImpactCommand.Execute(null); await model.ReplaySelectedImpactAsync(false); Assert.Same(result, model.SpectralFit);
        model.Setup.ResponsePoint = "R2"; model.ApplyAcquisitionSettings(); Assert.Same(result, model.SpectralFit);
        model.AcceptImpactCommand.Execute(null); Assert.Null(model.SpectralFit);
    }

    [Fact]
    public async Task CancelAndInvalidBandPreserveSavedResultAndAppliedBand()
    {
        var model = await Fitted(); Assert.True(await model.SaveProjectAsync(FilePath)); var result = model.SpectralFit;
        await model.FitSpectraAsync(new CancellationToken(true)); Assert.Same(result, model.SpectralFit); Assert.False(model.IsDirty);
        await model.ComputeSpectraAsync(new CancellationToken(true)); Assert.Same(result, model.SpectralFit);
        model.SpectralFitMinimum = "0"; await model.FitSpectraAsync(); Assert.True(model.HasError);
        Assert.Same(result, model.SpectralFit); Assert.Contains("100—140", model.SpectralFitProvenance); Assert.False(model.IsDirty);
        model.SpectralFitMinimum = "100";
        var running = model.FitSpectraAsync(); Assert.True(model.IsBusy); Assert.False(model.FitSpectraCommand.CanExecute(null));
        model.CancelSpectralFit(); await running; Assert.Same(result, model.SpectralFit); Assert.False(model.IsDirty); Assert.False(model.IsBusy);
        model.ClearSpectralFitCommand.Execute(null); Assert.Null(model.SpectralFit); Assert.True(model.IsDirty); Assert.NotNull(model.Spectra);
    }

    [Fact]
    public async Task ImportFitIsIndependentAndMissingSpectrumCannotFit()
    {
        var model = new MainWindowViewModel(); await model.FitSpectraAsync(); Assert.Contains("H1", model.ErrorMessage); Assert.False(model.IsDirty);
        await model.ImportAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "isolated-mode-clean.frf"), _ => null);
        await model.FitCurrentRangeAsync(); Assert.NotNull(model.FitResult); var imported = model.FitResult; var data = model.Data;
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
        await model.ComputeSpectraAsync(); await model.FitSpectraAsync(); Assert.False(model.HasError, model.ErrorMessage);
        Assert.NotNull(model.SpectralFit); Assert.Same(imported, model.FitResult); Assert.Same(data, model.Data);
        model.RemovePreTriggerMean = false; Assert.Null(model.SpectralFit); Assert.Same(imported, model.FitResult);
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
