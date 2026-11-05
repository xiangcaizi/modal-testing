using System.IO;
using ModalTesting.Acquisition;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class SpectralWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-spectra-workflow-").FullName;
    private string FilePath => Path.Combine(directory, "spectra.mtproj");
    private static async Task<MainWindowViewModel> OneAccepted()
    {
        var model = new MainWindowViewModel(); await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null); return model;
    }

    [Fact]
    public async Task CaptureAverageSaveReopenAndRecomputeRetainsExactNumericalResults()
    {
        var model = await OneAccepted(); await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
        await model.ComputeSpectraAsync(); Assert.False(model.HasError, model.ErrorMessage);
        var result = Assert.IsType<SpectralAnalysis>(model.Spectra);
        Assert.Equal(2, result.AverageCount); Assert.Equal(2049, result.Bins.Count); Assert.Equal(1, result.ResolutionHz);
        var resonance = result.Bins.Where(b => b.FrequencyHz is > 90 and < 150).MaxBy(b => b.Magnitude)!.FrequencyHz;
        Assert.InRange(resonance, 117, 123);
        Assert.Equal(4, model.SelectedTab); Assert.Null(model.Data); Assert.False(model.CanFit);
        Assert.Equal(result.Bins.Count, Assert.IsType<LineSeries>(model.H1Plot!.Series[0]).Points.Count);
        var coherenceAxis = model.CoherencePlot!.Axes[1];
        Assert.True(coherenceAxis.Minimum < 0 && coherenceAxis.Maximum > 1, "Exact 0/1 coherence must remain inside the visible frame.");
        model.SpectralCurve = model.Curves.Single(c => c.Kind == CurveKind.Imaginary);
        Assert.Equal(result.Bins[120].Imaginary, Assert.IsType<LineSeries>(model.H1Plot!.Series[0]).Points[120].Y);
        Assert.True(await model.SaveProjectAsync(FilePath), model.ErrorMessage);
        var restored = new MainWindowViewModel(); Assert.True(await restored.OpenProjectAsync(FilePath), restored.ErrorMessage);
        Assert.Equal(result.Bins, restored.Spectra!.Bins); Assert.False(restored.IsDirty); Assert.Equal(4, restored.SelectedTab);
        await restored.ComputeSpectraAsync(); Assert.Equal(result.Bins, restored.Spectra!.Bins);
        Assert.Equal(result.InputFingerprint, restored.Spectra.InputFingerprint);
        restored.NewProject(); Assert.Null(restored.Spectra); Assert.Null(restored.H1Plot); Assert.Null(restored.CoherencePlot);
        Assert.Empty(restored.SpectralRows); Assert.False(restored.ComputeSpectraCommand.CanExecute(null));
    }

    [Fact]
    public async Task AcceptedSetChangesInvalidateResultsWhilePendingCapturesAndReplaysKeepThem()
    {
        var model = await OneAccepted(); await model.ComputeSpectraAsync(); var first = model.Spectra;
        await model.CaptureSimulationAsync(false); Assert.Same(first, model.Spectra);
        model.RejectImpactCommand.Execute(null); Assert.Same(first, model.Spectra);
        await model.ReplaySelectedImpactAsync(false); Assert.Same(first, model.Spectra);
        model.AcceptImpactCommand.Execute(null); Assert.Null(model.Spectra); Assert.Null(model.H1Plot);
        await model.ComputeSpectraAsync(); Assert.Equal(2, model.Spectra!.AverageCount);
        model.ResetImpactReviewCommand.Execute(null); Assert.Null(model.Spectra); Assert.Empty(model.SpectralRows);
        await model.ComputeSpectraAsync(); Assert.Equal(1, model.Spectra!.AverageCount);
        Assert.All(model.Spectra.Bins, b => Assert.Null(b.Coherence));
        Assert.All(Assert.IsType<LineSeries>(model.CoherencePlot!.Series[0]).Points, p => Assert.True(double.IsNaN(p.Y)));
    }

    [Fact]
    public async Task ProcessingChangesInvalidateAndPersistEvenWithoutResultButNewCaptureSettingsDoNot()
    {
        var model = await OneAccepted(); await model.ComputeSpectraAsync(); var original = model.Spectra;
        model.Setup.ResponsePoint = "R2"; model.ApplyAcquisitionSettings(); Assert.Same(original, model.Spectra);
        model.SelectedSpectralWindow = model.SpectralWindows[1]; Assert.Null(model.Spectra); Assert.True(model.IsDirty);
        model.RemovePreTriggerMean = false;
        Assert.True(await model.SaveProjectAsync(FilePath));
        var restored = new MainWindowViewModel(); Assert.True(await restored.OpenProjectAsync(FilePath));
        Assert.Equal(SpectralWindow.PeriodicHann, restored.SelectedSpectralWindow.Kind); Assert.False(restored.RemovePreTriggerMean);
        Assert.Null(restored.Spectra); await restored.ComputeSpectraAsync(); Assert.False(restored.HasError, restored.ErrorMessage);
        Assert.Contains(restored.Spectra!.Warnings, w => w.Contains("Hann"));
    }

    [Fact]
    public async Task OverloadedOrMixedMeasurementInputsGiveActionableErrorsAndCanBeCorrected()
    {
        var model = await OneAccepted(); model.SelectedScenario = model.Scenarios.Single(s => s.Kind == SimulationScenario.Overload);
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
        await model.ComputeSpectraAsync(); Assert.Contains("过载", model.ErrorMessage); Assert.Null(model.Spectra);
        model.RejectImpactCommand.Execute(null); await model.ComputeSpectraAsync(); Assert.False(model.HasError, model.ErrorMessage);
        model.SelectedScenario = model.Scenarios[0]; model.Setup.ResponsePoint = "R2";
        await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null); await model.ComputeSpectraAsync();
        Assert.Contains("不一致", model.ErrorMessage); Assert.Null(model.Spectra);
        model.ResetImpactReviewCommand.Execute(null); await model.ComputeSpectraAsync(); Assert.False(model.HasError, model.ErrorMessage);
        Assert.Equal(1, model.Spectra!.AverageCount);
    }

    [Fact]
    public async Task CancelledComputationAndFailedOpenPreserveValidResultAndSavedState()
    {
        var model = await OneAccepted(); await model.ComputeSpectraAsync(); await model.SaveProjectAsync(FilePath);
        var result = model.Spectra;
        await model.ComputeSpectraAsync(new CancellationToken(true)); Assert.Same(result, model.Spectra);
        Assert.False(model.IsBusy); Assert.False(model.IsDirty);
        var bad = Path.Combine(directory, "bad.mtproj"); await File.WriteAllTextAsync(bad, "{}");
        Assert.False(await model.OpenProjectAsync(bad)); Assert.Same(result, model.Spectra); Assert.False(model.IsDirty);
    }

    [Fact]
    public async Task ComputingWithoutAcceptedRecordsDoesNotCreateAResult()
    {
        var model = new MainWindowViewModel(); await model.ComputeSpectraAsync();
        Assert.Contains("接受", model.ErrorMessage); Assert.Null(model.Spectra); Assert.False(model.IsDirty);
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
