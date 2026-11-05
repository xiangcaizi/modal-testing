using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public class FittingWorkflowTests : IDisposable
{
    private readonly List<string> temporaryFiles = [];
    private string FileWith(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"modal-fit-test-{Guid.NewGuid():N}.frf");
        temporaryFiles.Add(path);
        File.WriteAllText(path, content);
        return path;
    }

    private string SpringFile(string unit = "m/N", int count = 601)
    {
        var wn = 2 * Math.PI * 500;
        var stiffness = 2 * wn * wn;
        var damping = 2 * 0.02 * 2 * wn;
        var rows = Enumerable.Range(0, count).Select(i =>
        {
            var f = 350.0 + 300.0 * i / (count - 1);
            var w = 2 * Math.PI * f;
            var h = 1 / new Complex(stiffness - 2 * w * w, damping * w);
            return FormattableString.Invariant($"{f:G17} {h.Real:G17} {h.Imaginary:G17}") + (i == 0 ? $" Freq Hz Real {unit} Imag {unit}" : "");
        });
        return FileWith(string.Join('\n', rows));
    }

    [Fact]
    public async Task FitUsesAppliedRangeAndDisplaysAllFourOverlaysAndResiduals()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(SpringFile(), _ => null);
        model.StartFrequency = "420";
        model.EndFrequency = "580";
        model.ApplyRangeCommand.Execute(null);
        // Unapplied edits must not silently change the range named by the fit button.
        model.StartFrequency = "490";
        await model.FitCurrentRangeAsync();
        var fit = Assert.Single(model.FitRows);
        Assert.Equal(420, fit.MinimumFrequencyHz);
        Assert.Equal(580, fit.MaximumFrequencyHz);
        Assert.InRange(fit.FrequencyHz, 499.999, 500.001);
        Assert.Equal(321, fit.Samples.Count);
        Assert.Contains("420", model.FitBandLabel);
        Assert.Contains("本软件拟合", model.FitSummary);
        foreach (var curve in model.Curves)
        {
            model.SelectedCurve = curve;
            Assert.Equal(2, model.Plot!.Series.Count);
            var points = Assert.IsType<LineSeries>(model.Plot.Series[1]).Points;
            var expected = curve.Kind switch
            {
                CurveKind.Real => fit.Samples[0].Value.Real,
                CurveKind.Imaginary => fit.Samples[0].Value.Imaginary,
                CurveKind.Phase => fit.Samples[0].PhaseDegrees,
                _ => fit.Samples[0].Magnitude
            };
            Assert.Equal(expected, points[0].Y);
        }
        Assert.Equal(321, Assert.IsType<LineSeries>(model.ResidualPlot!.Series[0]).Points.Count);
        Assert.Equal(601, model.DataRows.Count);
        Assert.True(model.CanFit);
    }

    [Fact]
    public async Task FailureOrCancellationKeepsExistingResultAndProvenance()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(SpringFile(), _ => null);
        await model.FitCurrentRangeAsync();
        var fit = model.FitResult;
        model.StartFrequency = "420";
        model.EndFrequency = "421";
        model.ApplyRangeCommand.Execute(null);
        await model.FitCurrentRangeAsync();
        Assert.True(model.HasError);
        Assert.Same(fit, model.FitResult);
        Assert.Contains("保留", model.StatusText);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await model.FitCurrentRangeAsync(cancellation.Token);
        Assert.Same(fit, model.FitResult);
        Assert.False(model.IsBusy);
        Assert.False(model.HasError);
    }

    [Fact]
    public async Task SuccessfulFrfReplacementInvalidatesFitButFailedImportAndCmpDoNot()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(SpringFile(), _ => null);
        await model.FitCurrentRangeAsync();
        var fit = model.FitResult;
        await model.ImportAsync(FileWith("broken"), _ => null);
        Assert.Same(fit, model.FitResult);
        await model.ImportCmpAsync(FileWith("MODES 1\nPNTS 1\nREALM 1\nWN 10\nZETA 0.02\nLOCNS 0\nMODSH 1\nMETRIC"), _ => null);
        Assert.Same(fit, model.FitResult);
        var cmp = model.ModalData;
        await model.ImportAsync(SpringFile(), _ => null);
        Assert.False(model.HasFit);
        Assert.Null(model.ResidualPlot);
        Assert.Single(model.Plot!.Series);
        Assert.Same(cmp, model.ModalData);
    }

    [Fact]
    public async Task BusyFitCanBeCancelledAndBlocksReentrantWork()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(SpringFile(count: 20_000), _ => null);
        var original = model.Data;
        var work = model.FitCurrentRangeAsync();
        Assert.True(model.IsBusy);
        Assert.False(model.CanImport);
        Assert.False(model.CanFit);
        await model.ImportAsync(FileWith("bad"), _ => null);
        await model.FitCurrentRangeAsync();
        model.CancelFit();
        await work;
        Assert.Same(original, model.Data);
        Assert.False(model.HasFit);
        Assert.False(model.IsBusy);
        Assert.Contains("已取消", model.StatusText);
    }

    [Fact]
    public async Task UnsupportedResponseQuantityDisablesFitAndClearRemovesOverlay()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(SpringFile(), _ => null);
        await model.FitCurrentRangeAsync();
        model.ClearFitCommand.Execute(null);
        Assert.False(model.HasFit);
        Assert.Single(model.Plot!.Series);
        await model.ImportAsync(SpringFile("m/s²/N"), _ => null);
        Assert.False(model.CanFit);
        Assert.False(model.FitCommand.CanExecute(null));
        Assert.Contains("位移/力", model.FitHelp);
    }

    public void Dispose()
    {
        foreach (var file in temporaryFiles) File.Delete(file);
    }
}
