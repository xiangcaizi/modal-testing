using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.Reporting;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact] public Task DraftContinuesIntoItsOwnModalInputAndNeverFitsAnUnrelatedItem() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model);
            Assert.True(model.PrepareFrequencyWorkspace()); var draft = model.FrequencyTransferEditor!;
            Assert.False(model.CanEnterModalFromFrequency); Assert.True(model.ShowSignalContext); Assert.False(model.ShowMeasurementContext);
            Assert.Equal("频响草稿", model.SignalContextLabel);
            await model.ComputeSignalTransferAsync(draft); draft.MinimumHz = "90"; draft.MaximumHz = "150";
            Assert.True(model.CanEnterModalFromFrequency); Assert.Equal("下一步：模态分析 →", model.EnterModalFromFrequencyLabel); draft.ResultIndex = 1;
            model.EnterModalFromFrequency(); Assert.Equal(2, model.SelectedTab); Assert.True(model.ShowMeasurementContext);
            Assert.Equal(2, model.Measurements.Count); Assert.False(model.HasFit); Assert.Single(model.AnalysisSources);
            Assert.Equal(draft.Results[1].Fingerprint, model.CurrentSignalTransfer!.Spectrum.Fingerprint);
            Assert.Contains("模拟连续记录 H1", model.FileName); Assert.DoesNotContain(draft.Header.Id.ToString(), model.FileName);
            Assert.Contains("原始 H1：加速度/力", model.UnitSummary);
            Assert.True(await model.SaveProjectAsync(files.Path("continue.mtproj")), model.ErrorMessage);
            Assert.True(model.AddMeasurement()); var emptyId = model.CurrentMeasurement!.Id;
            Assert.True(model.OpenFrequencyForCurrentRecord()); draft.ResultIndex = 0;
            Assert.True(model.CanEnterModalFromFrequency); Assert.Equal("下一步：模态分析 →", model.EnterModalFromFrequencyLabel);
            model.EnterModalFromFrequency(); Assert.Equal(3, model.Measurements.Count); Assert.NotEqual(emptyId, model.CurrentMeasurement!.Id);
            Assert.Equal(draft.Results[0].Fingerprint, model.CurrentSignalTransfer!.Spectrum.Fingerprint);
            Assert.True(await model.OpenProjectAsync(files.Path("continue.mtproj")), model.ErrorMessage);
            Assert.Equal(2, model.SharedSelections.Count); Assert.All(model.SharedSelections, s => Assert.True(s.IsSelected));
            var selectedIds = model.SharedSelections.Select(s => s.Id).ToArray();
            Assert.True(model.AddMeasurement());
            model.SelectedMeasurement = model.Measurements.Single(m => m.Id == selectedIds[0]);
            Assert.Equal(selectedIds, model.SharedSelections.Where(s => s.IsSelected).Select(s => s.Id));
            model.SharedSource = model.MultiSources[1]; model.SharedReferenceConfirmed = true;
            Assert.Empty(model.SharedSelections); Assert.False(model.CanFitShared);
        }
        finally { model.DisposeSignals(); }
    });

    [Theory] [InlineData(false)] [InlineData(true)]
    public Task AddingH1PreservesNamedOrUnappliedPointWork(bool applied) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            model.MeasurementSetup.ResponsePoint = "手工测点"; if (applied) Assert.True(model.ApplyMeasurement());
            var original = model.CurrentMeasurement!.Id;
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); var draft = model.CreateSignalTransferEditor();
            await model.ComputeSignalTransferAsync(draft); draft.MinimumHz = "90"; draft.MaximumHz = "150";
            Assert.True(model.AddSignalTransferMeasurements(draft)); Assert.Equal(3, model.Measurements.Count);
            Assert.DoesNotContain(model.SharedSelections, s => s.Id == original);
            model.SelectedMeasurement = model.Measurements.Single(m => m.Id == original);
            Assert.Equal("手工测点", model.MeasurementSetup.ResponsePoint);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact] public Task RecordedImpactSourcesRemainConsistentThroughFitExportAndReport() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await ImpactRecord(files, true)); var draft = ImpactEditor(model);
            await model.DetectSignalImpactsAsync(draft); draft.AcceptCleanImpacts(); await model.ComputeSignalTransferAsync(draft);
            draft.MinimumHz = "90"; draft.MaximumHz = "150"; Assert.True(model.AddSignalTransferMeasurements(draft));
            Assert.Contains("模拟敲击分段 H1", model.AnalysisInputSummary); Assert.Contains("已接受 3/3 次敲击", model.ProjectContents);
            Assert.DoesNotContain("硬件电压：无", model.ProjectContents); Assert.Equal(2, model.SharedSelections.Count);
            Assert.All(model.SharedSelections, s => Assert.Contains("模拟敲击分段 H1", s.Detail));
            model.AnalysisMinimum = "90"; model.AnalysisMaximum = "150"; await model.RunAnalysisAsync();
            Assert.True(model.HasFit, model.ErrorMessage); Assert.Contains("敲击分段 H1", model.AnalysisResultProvenance);
            model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
            Assert.True(await model.ExportResultsAsync(files.Path("h1.csv")), model.ErrorMessage);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(files.Path("h1.csv")));
            Assert.All(rows, r => Assert.Equal("RecordedImpactH1", r["source_kind"])); Assert.Contains(rows, r => r["coherence"] != "");
            var snapshot = model.CaptureProject(); var report = AnalysisReport.Prepare(snapshot, ExportSource.ImportedFit, "test", "test", "test");
            Assert.Contains("模拟敲击分段 H1", ReportFigures.Model("test", report).Subtitle);
            Assert.DoesNotContain("回放", ReportFigures.Model("test", report).Subtitle);
            model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == ExportSource.ImportedFit);
            Assert.True(await model.ExportResultsAsync(files.Path("fit.csv")), model.ErrorMessage);
            Assert.All(ExportCsv.Read(await File.ReadAllTextAsync(files.Path("fit.csv"))), r => Assert.Equal("", r["coherence"]));
        }
        finally { model.DisposeSignals(); }
    });

    [Theory] [InlineData(SignalOrigin.Hardware, "硬件连续记录 H1")] [InlineData(SignalOrigin.Simulation, "模拟连续记录 H1")]
    public void ReportFiguresUseTheSameRecordedOriginAsTheBody(SignalOrigin origin, string expected)
    {
        // Synthetic label probe; no hardware acquisition or user data is involved.
        var spectrum = SignalTransferFixture.Spectrum(); var h = spectrum.Source.Header;
        var header = new SignalHeader(h.Id, h.StartedUtc, origin, "LABEL TEST", h.SerialNumber, h.RequestedRateHz, h.ActualRateHz, h.Channels, h.Configuration);
        var input = new SignalTransferInput(new(spectrum.Source with { Header = header }, spectrum.Bins.Select(b => b.Density)), 90, 150);
        var measurement = new Measurement(MeasurementDefinition.Unspecified(), new(input.Response, view: new(90, 150, CurveKind.Magnitude), signalTransfer: input));
        var report = AnalysisReport.Prepare(new([measurement], measurement.Definition.Id), ExportSource.SignalH1, "test", "test", "test");
        Assert.Contains(report.Fields, f => f.Value == expected); Assert.Contains(expected, ReportFigures.Model("test", report).Subtitle);
        Assert.DoesNotContain("回放", ReportFigures.Model("test", report).Subtitle);
    }
}
