using System.Globalization;
using System.IO;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task H1PhaseTrackerReadsRealBinsAcrossWrapInsteadOfInventingZero(bool impact) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = files.Path("wrap.mtproj");
            await new ProjectStore().SaveFileAsync(path, H1ReadoutFixture.Project(impact));
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            var editor = model.CreateSavedTransferEditor(); editor.Curve = 1;
            var plot = editor.H1Plot!; _ = new SvgExporter { Width = 800, Height = 500 }.ExportToString(plot);
            var line = (LineSeries)plot.Series[0];
            var hit = line.GetNearestPoint(line.Transform(new DataPoint(100.5, 0)), true)
                ?? line.GetNearestPoint(line.Transform(new DataPoint(100.5, 0)), false);
            Assert.NotNull(hit); Assert.Contains(hit.DataPoint, line.Points);
            Assert.Equal(179, Math.Abs(hit.DataPoint.Y), 10);
            Assert.Contains("相位:", hit.Text); Assert.Contains("°", hit.Text);
            Assert.True(double.IsNaN(line.Points[10].Y)); Assert.True(double.IsNaN(line.Points[60].Y));
        }
        finally { model.DisposeSignals(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task H1TrackerQuantitiesMatchSavedBinsAndCsvAcrossAllForms(bool impact) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = files.Path("tracker.mtproj"); var store = new ProjectStore();
            await store.SaveFileAsync(path, H1ReadoutFixture.Project(impact));
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            var spectrum = model.CurrentSignalTransfer!.Spectrum;
            async Task<string> Csv(string name)
            {
                var file = files.Path(name);
                await new ResultExportWriter().WriteFileAsync(file, ResultExport.Prepare(model.CaptureProject(),
                    new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv)));
                return await File.ReadAllTextAsync(file);
            }
            var before = await Csv("before.csv"); var rows = ExportCsv.Read(before);
            foreach (var reopen in new[] { false, true })
            {
                if (reopen)
                {
                    Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage);
                    Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
                }
                var editor = model.CreateSavedTransferEditor();
                for (var curve = 0; curve < 4; curve++)
                {
                    editor.Curve = curve;
                    Check(editor.H1Plot!, editor.Curves[curve], curve == 1 ? "°" : "m/s²/N", curve switch
                    { 1 => "phase_deg", 2 => "real", 3 => "imaginary", _ => "magnitude" });
                }
                Check(editor.CoherencePlot!, "相干", "无量纲", "coherence");
                Check(editor.ForceSpectrumPlot!, "力 PSD", "N²/Hz", null);
                Check(editor.ResponseSpectrumPlot!, "响应 PSD", "(m/s²)²/Hz", null);
                Assert.Equal(spectrum.Fingerprint, editor.SelectedResult!.Fingerprint);
            }
            Assert.Equal(before, await Csv("after.csv"));
            void Check(PlotModel plot, string quantity, string unit, string? csvField)
            {
                _ = new SvgExporter { Width = 800, Height = 500 }.ExportToString(plot);
                var line = (LineSeries)plot.Series[0]; var a = line.Points[120]; var b = line.Points[121];
                var point = line.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2));
                var hit = line.GetNearestPoint(point, true) ?? line.GetNearestPoint(point, false);
                Assert.NotNull(hit); Assert.Contains(hit.DataPoint, line.Points);
                Assert.Contains(quantity + ":", hit.Text); Assert.Contains(unit, hit.Text);
                var k = (int)hit.DataPoint.X; var bin = spectrum.Bins[k];
                var expected = csvField is not null ? double.Parse(rows[k][csvField], CultureInfo.InvariantCulture)
                    : quantity == "力 PSD" ? bin.Density.Force : bin.Density.Response;
                Assert.Equal(expected, hit.DataPoint.Y, 12);
            }
        }
        finally { model.DisposeSignals(); }
    });
}
