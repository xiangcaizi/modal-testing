using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class ProjectWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-project-workflow-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    private async Task<MainWindowViewModel> LoadedModel(int count = 601)
    {
        var rows = Enumerable.Range(0, count).Select(i =>
        {
            var f = 350 + 300.0 * i / (count - 1);
            var w = 2 * Math.PI * f; var wn = 2 * Math.PI * 500;
            var h = 1 / new Complex(2 * wn * wn - 2 * w * w, 2 * .02 * 2 * wn * w);
            return FormattableString.Invariant($"{f:G17} {h.Real:G17} {h.Imaginary:G17}") + (i == 0 ? " Freq Hz Real m/N Imag m/N" : "");
        });
        await File.WriteAllLinesAsync(PathFor("source.frf"), rows);
        await File.WriteAllTextAsync(PathFor("source.cmp"), "MODES 2\nPNTS 2\nREALM 1\nWN 500\nZETA .02\nWN 600\nZETA .03\nLOCNS 0\nLOCNS 20\nMODSH 1,2\nMODSH 3,4\nMETRIC");
        var model = new MainWindowViewModel();
        await model.ImportAsync(PathFor("source.frf"), _ => null);
        await model.ImportCmpAsync(PathFor("source.cmp"), _ => null);
        Assert.False(model.HasError, model.ErrorMessage);
        return model;
    }

    [Fact]
    public async Task SaveCloseReopenWithoutSourceFilesRestoresFitAndAllowsRecalculation()
    {
        var model = await LoadedModel();
        await model.FitCurrentRangeAsync();
        var fit = model.FitResult!;
        model.StartFrequency = "420"; model.EndFrequency = "580"; model.ApplyRangeCommand.Execute(null);
        model.SelectedCurve = model.Curves.Single(c => c.Kind == CurveKind.Real);
        model.SelectedMode = model.ModalRows[1];
        Assert.True(model.IsDirty);
        Assert.True(await model.SaveProjectAsync(PathFor("saved.mtproj")), model.ErrorMessage);
        Assert.False(model.IsDirty);
        File.Delete(PathFor("source.frf")); File.Delete(PathFor("source.cmp"));
        var reopened = new MainWindowViewModel();
        Assert.True(await reopened.OpenProjectAsync(PathFor("saved.mtproj")), reopened.ErrorMessage);
        Assert.False(reopened.IsDirty);
        Assert.Equal(model.Data!.Samples, reopened.Data!.Samples);
        Assert.Equal(model.FitResult!.Samples, reopened.FitResult!.Samples);
        Assert.Same(reopened.Data, reopened.FitResult.Input);
        Assert.Equal(350, reopened.FitResult.MinimumFrequencyHz);
        Assert.Equal("420", reopened.StartFrequency);
        Assert.Equal(CurveKind.Real, reopened.SelectedCurve.Kind);
        Assert.Equal(2, reopened.SelectedMode!.Number);
        Assert.Equal(2, reopened.Plot!.Series.Count);
        Assert.Equal(601, Assert.IsType<LineSeries>(reopened.ResidualPlot!.Series[0]).Points.Count);
        reopened.FullRangeCommand.Execute(null);
        await reopened.FitCurrentRangeAsync();
        Assert.Equal(fit.FrequencyHz, reopened.FitResult.FrequencyHz);
        Assert.Equal(fit.DampingRatio, reopened.FitResult.DampingRatio);
        Assert.True(reopened.IsDirty);
    }

    [Fact]
    public async Task FailedOpenSaveAndCancellationPreserveCurrentProject()
    {
        var model = await LoadedModel();
        Assert.True(await model.SaveProjectAsync(PathFor("saved.mtproj")));
        model.SelectedCurve = model.Curves[1];
        var data = model.Data; var cmp = model.ModalData; var path = model.ProjectPath;
        await File.WriteAllTextAsync(PathFor("broken.mtproj"), "{\"version\":99}");
        Assert.False(await model.OpenProjectAsync(PathFor("broken.mtproj")));
        Assert.Same(data, model.Data); Assert.Same(cmp, model.ModalData);
        Assert.Equal(path, model.ProjectPath); Assert.True(model.IsDirty);
        Assert.False(await model.SaveProjectAsync(PathFor("missing/failed.mtproj")));
        Assert.Equal(path, model.ProjectPath); Assert.True(model.IsDirty);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.False(await model.OpenProjectAsync(path!, cancellation.Token));
        Assert.False(await model.SaveProjectAsync(path!, cancellation.Token));
        Assert.Same(data, model.Data); Assert.True(model.IsDirty); Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task NewAndEmptyProjectClearEveryDatasetAndPlot()
    {
        var model = await LoadedModel();
        await model.FitCurrentRangeAsync();
        model.NewProject();
        Assert.Null(model.Data); Assert.Null(model.ModalData); Assert.Null(model.FitResult);
        Assert.Null(model.Plot); Assert.Null(model.ResidualPlot); Assert.Empty(model.ShapeRows);
        Assert.Null(model.ProjectPath); Assert.False(model.IsDirty);
        Assert.True(await model.SaveProjectAsync(PathFor("empty.mtproj")));
        var loaded = await LoadedModel();
        Assert.True(await loaded.OpenProjectAsync(PathFor("empty.mtproj")));
        Assert.False(loaded.HasData); Assert.False(loaded.HasModalData); Assert.False(loaded.HasFit);
        Assert.Null(loaded.SelectedMode); Assert.Empty(loaded.ShapeRows); Assert.False(loaded.IsDirty);
    }

    [Fact]
    public async Task SaveUsesSnapshotAndKeepsLaterEditsDirtyWhileBlockingOtherOperations()
    {
        var model = await LoadedModel(200_000);
        var data = model.Data;
        var saving = model.SaveProjectAsync(PathFor("snapshot.mtproj"));
        Assert.True(model.IsBusy);
        model.NewProject();
        Assert.False(await model.OpenProjectAsync(PathFor("missing.mtproj")));
        Assert.False(await model.SaveProjectAsync(PathFor("duplicate.mtproj")));
        model.SelectedCurve = model.Curves[1];
        await model.ImportAsync(PathFor("missing.frf"), _ => null);
        Assert.True(await saving, model.ErrorMessage);
        Assert.Same(data, model.Data); Assert.True(model.IsDirty);
        var reopened = new MainWindowViewModel();
        Assert.True(await reopened.OpenProjectAsync(PathFor("snapshot.mtproj")));
        Assert.Equal(CurveKind.Magnitude, reopened.SelectedCurve.Kind);
        Assert.Equal(CurveKind.Phase, model.SelectedCurve.Kind);
        Assert.Equal(200_000, reopened.Data!.Samples.Count);
    }

    [Fact]
    public async Task UnappliedTextAndNavigationDoNotDirtySavedProjectButPersistedEditsDo()
    {
        var model = await LoadedModel();
        await model.SaveProjectAsync(PathFor("saved.mtproj"));
        model.StartFrequency = "not-applied"; model.SelectedTab = 0; model.ResetZoomCommand.Execute(null);
        Assert.False(model.IsDirty);
        model.StartFrequency = "400"; model.ApplyRangeCommand.Execute(null);
        Assert.True(model.IsDirty);
        await model.SaveProjectAsync(PathFor("saved.mtproj"));
        model.SelectedMode = model.ModalRows[1]; Assert.True(model.IsDirty);
        await model.SaveProjectAsync(PathFor("saved.mtproj"));
        await model.FitCurrentRangeAsync(); Assert.True(model.IsDirty);
        await model.SaveProjectAsync(PathFor("saved.mtproj"));
        model.ClearFitCommand.Execute(null); Assert.True(model.IsDirty);
    }

    public void Dispose()
    {
        foreach (var path in Directory.GetFiles(directory)) File.Delete(path);
        Directory.Delete(directory);
    }
}
