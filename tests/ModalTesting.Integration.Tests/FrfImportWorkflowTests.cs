using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public class FrfImportWorkflowTests : IDisposable
{
    private const string MetricData = "0 3 4 Freq Hz Real m/N Imag m/N\n1 0 1\n2 0 0";
    private readonly List<string> temporaryFiles = [];
    private string WriteFile(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"modal-frf-test-{Guid.NewGuid():N}.frf");
        temporaryFiles.Add(path);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task ImportUpdatesMetadataAndAllFourViewsUseTheLoadedValues()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(WriteFile(MetricData), _ => throw new InvalidOperationException("Header should supply the unit."));
        Assert.True(model.HasData);
        Assert.False(model.IsBusy);
        Assert.False(model.HasError);
        Assert.Equal(4, model.SelectedTab);
        Assert.Equal(FrequencySourceKind.ImportedFrf, model.SelectedFrequencySource!.Kind);
        Assert.Equal(3, model.DataRows.Count);
        Assert.Equal(5, Assert.IsType<LineSeries>(model.Plot!.Series[0]).Points[0].Y);
        model.SelectedCurve = model.Curves.Single(c => c.Kind == CurveKind.Real);
        Assert.Equal(3, Assert.IsType<LineSeries>(model.Plot.Series[0]).Points[0].Y);
        model.SelectedCurve = model.Curves.Single(c => c.Kind == CurveKind.Imaginary);
        Assert.Equal(4, Assert.IsType<LineSeries>(model.Plot.Series[0]).Points[0].Y);
        model.SelectedCurve = model.Curves.Single(c => c.Kind == CurveKind.Phase);
        var phase = Assert.IsType<LineSeries>(model.Plot.Series[0]);
        Assert.Equal(53.130102354156, phase.Points[0].Y, 10);
        Assert.True(double.IsNaN(phase.Points[2].Y));
    }

    [Fact]
    public async Task FailedImportPreservesCurrentDataAndChart()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(WriteFile(MetricData), _ => null);
        var data = model.Data;
        var plot = model.Plot;
        await model.ImportAsync(WriteFile("0 1 2\n1 broken 0"), _ => null);
        Assert.Same(data, model.Data);
        Assert.Same(plot, model.Plot);
        Assert.True(model.HasError);
        Assert.Contains("第 2 行", model.ErrorMessage);
        Assert.Contains("仍显示", model.StatusText);
        Assert.True(model.CanImport);
    }

    [Fact]
    public async Task MissingUnitCancellationDoesNotReplaceExistingData()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(WriteFile(MetricData), _ => null);
        var data = model.Data;
        var legacy = WriteFile("0 1 2\n1 3 4");
        await model.ImportAsync(legacy, _ => null);
        Assert.Same(data, model.Data);
        Assert.False(model.HasError);
        await model.ImportAsync(legacy, _ => FrfUnit.MicrometresPerNewton);
        Assert.Equal(UnitOrigin.UserSelection, model.Data!.UnitOrigin);
        Assert.Equal(1e-6, model.Data.Samples[0].Value.Real);
    }

    [Fact]
    public async Task FrequencyRangeChangesOnlyViewAndRejectsInvalidOrSparseRanges()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(WriteFile(MetricData), _ => null);
        var original = model.Plot;
        foreach (var range in new[] { ("bad", "2"), ("NaN", "2"), ("-1", "2"), ("2", "1"), ("0.5", "1.5") })
        {
            model.StartFrequency = range.Item1;
            model.EndFrequency = range.Item2;
            model.ApplyRangeCommand.Execute(null);
            Assert.True(model.HasError);
            Assert.Same(original, model.Plot);
        }
        model.StartFrequency = "1";
        model.EndFrequency = "2";
        model.ApplyRangeCommand.Execute(null);
        Assert.False(model.HasError);
        Assert.Equal(2, Assert.IsType<LineSeries>(model.Plot!.Series[0]).Points.Count);
        Assert.Equal(3, model.Data!.Samples.Count);
        model.FullRangeCommand.Execute(null);
        Assert.Equal(3, Assert.IsType<LineSeries>(model.Plot.Series[0]).Points.Count);
        Assert.Equal("0", model.StartFrequency);
        Assert.Equal("2", model.EndFrequency);
    }

    [Fact]
    public async Task CancellationLeavesStateUsable()
    {
        var model = new MainWindowViewModel();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await model.ImportAsync(WriteFile(MetricData), _ => null, cancellation.Token);
        Assert.False(model.HasData);
        Assert.False(model.IsBusy);
        Assert.False(model.HasError);
        Assert.Contains("已取消", model.StatusText);
    }

    public void Dispose()
    {
        foreach (var file in temporaryFiles) File.Delete(file);
    }
}
