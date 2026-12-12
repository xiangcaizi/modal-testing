using System.Globalization;
using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory] [InlineData(false)] [InlineData(true)]
    public Task CmifReadoutAndCsvMatchIndependentMatrixEnergy(bool singleReference) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var items = CmifReadoutItems(singleReference, "normal"); var path = files.Path("cmif.mtproj");
            await new ProjectStore().SaveFileAsync(path, new(items, items[0].Definition.Id));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            vm.SharedMinimum = "80"; vm.SharedMaximum = "120"; vm.MatrixConditionsConfirmed = true;
            await vm.CalculateCmifAsync(); Assert.False(vm.HasError, vm.ErrorMessage); var result = vm.Cmif!;
            // Unitary invariance: sum(sigma^2) equals the squared Frobenius norm, also for a rectangular matrix.
            for (var k = 0; k < result.Input.Frequencies.Count; k++)
            {
                var expected = result.Input.Values.Sum(v => v[k].Real * v[k].Real + v[k].Imaginary * v[k].Imaginary);
                var actual = result.SingularValues[k].Sum(s => s * s);
                Assert.InRange(Math.Abs(actual / expected - 1), 0, 2e-13);
            }
            var csv = await CmifCsv(vm, files.Path("before.csv"));
            var records = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(l => l.TrimEnd('\r').Split(',')).ToArray();
            var curves = result.SingularValues[0].Count;
            Assert.Equal(result.Input.Frequencies.Count * curves, records.Length);
            for (var k = 0; k < result.Input.Frequencies.Count; k++)
                for (var j = 0; j < curves; j++)
                {
                    var row = records[k * curves + j]; var s = result.SingularValues[k][j];
                    Assert.Equal(result.Input.Frequencies[k], double.Parse(row[8], CultureInfo.InvariantCulture));
                    Assert.Equal(s, double.Parse(row[10], CultureInfo.InvariantCulture));
                    Assert.Equal(s * s, double.Parse(row[11], CultureInfo.InvariantCulture));
                }
            var plot = vm.CmifPlot!; _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
            foreach (var line in plot.Series.Cast<LineSeries>())
            {
                var a = line.Points[199]; var b = line.Points[200];
                var screen = line.Transform(new DataPoint((a.X + b.X) / 2, Math.Sqrt(a.Y * b.Y)));
                var hit = line.GetNearestPoint(screen, true) ?? line.GetNearestPoint(screen, false);
                Assert.NotNull(hit); Assert.Contains(hit.DataPoint, line.Points);
                Assert.Contains("Hz", hit.Text); Assert.Contains("(m/N)²", hit.Text);
            }
            CheckSignalAxisTicks(plot, 0, 100, 100.00001);
            Assert.Empty(vm.CmifPlotNotice);
            vm.SharedMaximum = "110"; Assert.True(vm.CmifNeedsRecalculation);
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, true);
            Assert.True(vm.ResetCmifZoomCommand.CanExecute(null)); vm.ResetCmifZoomCommand.Execute(null);
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false);
            _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
            Assert.Equal(80, plot.Axes[0].ActualMinimum); Assert.Equal(120, plot.Axes[0].ActualMaximum);
            Assert.Equal("110", vm.SharedMaximum); Assert.Same(result, vm.Cmif);
            Assert.Same(result, vm.Cmif); Assert.True(await vm.SaveProjectAsync(path), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Assert.Equal(csv, await CmifCsv(vm, files.Path("after.csv"))); Assert.Equal(0, hardware.OpenCalls);
            vm.ClearCmifCommand.Execute(null); Assert.False(vm.ResetCmifZoomCommand.CanExecute(null)); Assert.Empty(vm.CmifPlotNotice);
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory] [InlineData(false, false)] [InlineData(false, true)] [InlineData(true, false)] [InlineData(true, true)]
    public Task CmifZeroRegionsDoNotInventAFrequencyRange(bool singleReference, bool partial) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var items = CmifReadoutItems(singleReference, partial ? "partial" : "zero"); var path = files.Path("zero.mtproj");
            await new ProjectStore().SaveFileAsync(path, new(items, items[0].Definition.Id));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            vm.SharedMinimum = "80"; vm.SharedMaximum = "120"; vm.MatrixConditionsConfirmed = true;
            await vm.CalculateCmifAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            var plot = vm.CmifPlot!; _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
            Assert.Equal(80, plot.Axes[0].ActualMinimum); Assert.Equal(120, plot.Axes[0].ActualMaximum);
            Assert.Equal(!partial, vm.CmifPlotNotice.Length > 0);
            Assert.Equal(partial, plot.Axes[1].IsAxisVisible);
            foreach (var line in plot.Series.Cast<LineSeries>())
                for (var k = 0; k < line.Points.Count; k++)
                    if (!partial || k <= 200) Assert.True(double.IsNaN(line.Points[k].Y));
            var csv = await CmifCsv(vm, files.Path("before.csv"));
            var zeroRows = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(l => l.TrimEnd('\r').Split(','))
                .Where(r => double.Parse(r[8], CultureInfo.InvariantCulture) <= 100);
            Assert.All(zeroRows, row => { Assert.Equal("0", row[10]); Assert.Equal("0", row[11]); Assert.Empty(row[12]); });
            plot.Axes[0].Zoom(101, 105); vm.ResetCmifZoomCommand.Execute(null);
            Assert.False(vm.IsBusy);
            Assert.True(await vm.SaveProjectAsync(path)); Assert.True(await vm.OpenProjectAsync(path));
            Assert.Equal(!partial, vm.CmifPlotNotice.Length > 0);
            Assert.Equal(csv, await CmifCsv(vm, files.Path("after.csv"))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });

    private static Measurement[] CmifReadoutItems(bool singleReference, string kind) => CmifFixture.Create(secondHz: 102)
        .Where(m => !singleReference || m.Definition.Excitation.Code == "F1")
        .Select(m => new Measurement(new(m.Definition.Id, m.Definition.Name,
            m.Definition.Response with { Direction = MeasurementDirection.NegativeZ }, m.Definition.Excitation),
            new(new FrequencyResponse(m.Data.Frf!.Samples.Select(p => new FrfSample(p.FrequencyHz,
                kind == "zero" || kind == "partial" && p.FrequencyHz <= 100 ? Complex.Zero : -p.Value)),
                FrfUnit.MetresPerNewton, UnitOrigin.Derived, "CMIF readout fixture"), view: m.Data.View))).ToArray();

    private static async Task<string> CmifCsv(MainWindowViewModel vm, string file)
    {
        await new ResultExportWriter().WriteFileAsync(file, ResultExport.Prepare(vm.CaptureProject(), new(ExportSource.Cmif, ExportContent.Curve, ExportFormat.Csv)));
        return await File.ReadAllTextAsync(file);
    }
}
