using ModalTesting.Desktop.Reporting;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using System.IO;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Axes;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task H1BandEvidenceUsesMedianOfAllAvailableCoherenceValues(bool impact) => OnDispatcher(() =>
    {
        var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var spectrum = H1BandFixture.Spectrum(impact);
            var editor = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options);
            editor.Publish([spectrum]); editor.MinimumHz = "80"; editor.MaximumHz = "83";
            Assert.Contains("最小 0 / 中位 0.5", editor.BandEvidence);
            Assert.Contains("相干可用 4/4", editor.BandEvidence);
            editor.MaximumHz = "82"; Assert.Contains("中位 0.2", editor.BandEvidence);
            editor.MinimumHz = "79"; editor.MaximumHz = "84";
            Assert.Contains("缺口 2", editor.BandEvidence); Assert.Contains("相干可用 4/6", editor.BandEvidence);
            Assert.Contains("中位 0.5", editor.BandEvidence);
            return Task.CompletedTask;
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EmptyCoherenceReportRetainsActualFrequencyDomain(bool impact) => OnDispatcher(() =>
    {
        var project = H1BandFixture.Project(impact, true);
        foreach (var source in new[] { ExportSource.SignalH1, ExportSource.ImportedFrf })
        {
            var report = AnalysisReport.Prepare(project, source, "生成测试", "已保存", "test");
            var chart = report.Charts.Single(c => c.Unit.StartsWith("相干"));
            Assert.All(chart.Traces.Single().Values, value => Assert.Null(value));
            var plot = ReportFigures.ChartModel(chart, report);
            _ = new SvgExporter { Width = 1600, Height = 900 }.ExportToString(plot);
            var x = plot.Axes.Single(a => a.Position == AxisPosition.Bottom);
            Assert.Equal(0, x.ActualMinimum); Assert.Equal(512, x.ActualMaximum);
        }
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task H1BandStatisticsAgreeAcrossSavedViewReportAndUnchangedCsv(bool impact) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = files.Path("statistics.mtproj");
            await new ProjectStore().SaveFileAsync(path, H1BandFixture.Project(impact));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            var fingerprint = vm.CurrentSignalTransfer!.Spectrum.Fingerprint;
            async Task<string> Csv(string name)
            {
                var file = files.Path(name);
                await new ResultExportWriter().WriteFileAsync(file, ResultExport.Prepare(vm.CaptureProject(), new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv)));
                return await File.ReadAllTextAsync(file);
            }
            var before = await Csv("before.csv");
            foreach (var reopen in new[] { false, true })
            {
                if (reopen) { Assert.True(await vm.SaveProjectAsync(path), vm.ErrorMessage); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage); }
                var editor = vm.CreateSavedTransferEditor();
                var summary = vm.CurrentSignalTransfer!.Spectrum.StatisticsForBand(90, 121).Describe();
                Assert.Contains("32 点，H1 缺口 0，相干可用 32/32，最小 0 / 中位 0.5", summary);
                Assert.Contains(summary, editor.BandEvidence);
                foreach (var source in new[] { ExportSource.SignalH1, ExportSource.ImportedFrf })
                {
                    var report = AnalysisReport.Prepare(vm.CaptureProject(), source, "生成测试", "已保存", "test");
                    Assert.Contains(report.Fields, f => f.Name.EndsWith(" / 归档 H1 频段统计") && f.Value == "90—121 Hz；" + summary);
                }
                Assert.Equal(fingerprint, vm.CurrentSignalTransfer.Spectrum.Fingerprint);
            }
            Assert.Equal(before, await Csv("after.csv"));
        }
        finally { vm.DisposeSignals(); }
    });
}
