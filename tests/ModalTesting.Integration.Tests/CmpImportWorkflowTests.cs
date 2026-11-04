using System.IO;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Integration.Tests;

public class CmpImportWorkflowTests : IDisposable
{
    private const string Cmp = "MODES 2\nPNTS 2\nREALM 1\nWN 100\nZETA 0.02\nWN 200\nZETA 0.03\nLOCNS 0\nLOCNS 20\nMODSH 1,2\nMODSH -3,4\nMETRIC";
    private readonly List<string> files = [];
    private string FileWith(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"modal-cmp-test-{Guid.NewGuid():N}.cmp");
        files.Add(path);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task LoadsReferenceRowsAndSwitchesModeShapeWithoutReplacingFrf()
    {
        var model = new MainWindowViewModel();
        await model.ImportAsync(FileWith("0 1 0 Freq Hz Real m/N Imag m/N\n1 2 0"), _ => null);
        var frf = model.Data;
        var plot = model.Plot;
        var path = FileWith(Cmp);
        await model.ImportCmpAsync(path, _ => throw new InvalidOperationException("Unit is declared."));
        Assert.True(model.HasModalData);
        Assert.False(model.HasError);
        Assert.Equal(3, model.SelectedTab);
        Assert.Equal(2, model.ModalRows.Count);
        Assert.Equal(2, model.ModalRows[0].Si.DampingPercent);
        Assert.Equal(0.02, model.ShapeRows[1].LocationMetres);
        Assert.Null(model.ModalRows[0].Si.Mass);
        Assert.Equal(2, model.ShapeRows[1].Coefficient);
        model.SelectedMode = model.ModalRows[1];
        Assert.Equal(-3, model.ShapeRows[0].Coefficient);
        Assert.Equal(path, model.ModalSourcePath);
        Assert.Contains("参考结果", model.ModalSummary);
        Assert.Same(frf, model.Data);
        Assert.Same(plot, model.Plot);
        var modal = model.ModalData;
        await model.ImportAsync(FileWith("0 3 0 Freq Hz Real m/N Imag m/N\n1 4 0"), _ => null);
        Assert.Same(modal, model.ModalData);
    }

    [Fact]
    public async Task InvalidImportPreservesExistingParametersSelectionAndFrf()
    {
        var model = new MainWindowViewModel();
        await model.ImportCmpAsync(FileWith(Cmp), _ => null);
        model.SelectedMode = model.ModalRows[1];
        var data = model.ModalData;
        var mode = model.SelectedMode;
        var shapes = model.ShapeRows;
        await model.ImportCmpAsync(FileWith(Cmp.Replace("WN 100", "WN broken")), _ => null);
        Assert.Same(data, model.ModalData);
        Assert.Same(mode, model.SelectedMode);
        Assert.Same(shapes, model.ShapeRows);
        Assert.Contains("第 4 行", model.ErrorMessage);
        Assert.True(model.CanImport);
    }

    [Fact]
    public async Task LegacyUnitCancellationAndExplicitSelectionWork()
    {
        var model = new MainWindowViewModel();
        await model.ImportCmpAsync(FileWith(Cmp), _ => null);
        var original = model.ModalData;
        var legacy = FileWith(Cmp.Replace("METRIC", ""));
        await model.ImportCmpAsync(legacy, _ => null);
        Assert.Same(original, model.ModalData);
        Assert.False(model.HasError);
        await model.ImportCmpAsync(legacy, _ => CmpUnitSystem.Imperial);
        Assert.Equal(CmpUnitSystem.Imperial, model.ModalData!.SourceUnit);
        Assert.Contains("用户指定", model.ModalUnitSummary);
        Assert.Equal(0.508, model.ShapeRows[1].LocationMetres, 10);
    }

    [Fact]
    public async Task CancellationDuringUnitChoiceAndBeforeReadPreservesState()
    {
        var model = new MainWindowViewModel();
        await model.ImportCmpAsync(FileWith(Cmp), _ => null);
        var original = model.ModalData;
        using var cancellation = new CancellationTokenSource();
        await model.ImportCmpAsync(FileWith(Cmp.Replace("METRIC", "")), _ =>
        {
            cancellation.Cancel();
            return CmpUnitSystem.Metric;
        }, cancellation.Token);
        Assert.Same(original, model.ModalData);
        await model.ImportCmpAsync(FileWith(Cmp), _ => null, cancellation.Token);
        Assert.Same(original, model.ModalData);
        Assert.False(model.IsBusy);
        Assert.False(model.HasError);
        Assert.Contains("已取消", model.StatusText);
    }

    public void Dispose()
    {
        foreach (var path in files) File.Delete(path);
    }
}
