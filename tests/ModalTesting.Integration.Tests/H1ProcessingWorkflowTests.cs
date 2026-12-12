using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task H1AdviceFollowsActualMethodAndSurvivesSaveReopen(bool impact) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var reopened = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(impact ? await ImpactRecord(files) : await TransferRecord(files));
            model.SignalStartSeconds = "0"; model.SignalEndSeconds = impact ? "20.99609375" : "1";
            model.SignalSegmentLength = "1024"; model.SignalOverlap = 50;
            model.SignalWindow = model.SignalWindows.Single(w => w.Kind == SignalWindow.Hann);
            var editor = model.CreateSignalTransferEditor();
            if (impact)
            {
                editor.AnalysisMode = 1; editor.ImpactThreshold = "10";
                await model.DetectSignalImpactsAsync(editor); editor.DecideImpact(true);
            }
            await model.ComputeSignalTransferAsync(editor); Assert.True(editor.HasResults, editor.Message);
            Assert.All(editor.Results, r => Assert.Equal(1, r.Source.AverageCount));
            var advice = impact ? "独立敲击" : "增加选段长度";
            Assert.Contains(advice, editor.ResultSummary); Assert.Contains(advice, editor.EvidenceSummary);
            Assert.Contains(advice, editor.CoherenceNotice);
            Assert.Contains(impact ? "1 次敲击平均" : "1 段 Welch 平均", editor.ResultSummary);
            Assert.All(editor.Results.SelectMany(r => r.Bins), b => Assert.Null(b.Coherence));
            Assert.Equal(editor.Header.ActualRateHz / 2, editor.CoherencePlot!.Axes[0].Maximum);
            var view = new SignalTransferView(editor); Layout((System.Windows.FrameworkElement)view.Content);
            editor.MinimumHz = "90"; editor.MaximumHz = "150";
            Assert.True(model.AddSignalTransferMeasurements(editor), editor.Message);
            var fingerprints = editor.Results.Select(r => r.Fingerprint).ToArray();
            var projectPath = files.Path("h1-method.mtproj"); Assert.True(await model.SaveProjectAsync(projectPath), model.ErrorMessage);
            Assert.True(await reopened.OpenProjectAsync(projectPath), reopened.ErrorMessage);
            var saved = reopened.CreateSavedTransferEditor(); Assert.Contains(advice, saved.ResultSummary);
            Assert.Contains(advice, saved.CoherenceNotice);
            Assert.Equal(saved.Header.ActualRateHz / 2, saved.CoherencePlot!.Axes[0].Maximum);
            Assert.Contains(saved.Results.Single().Fingerprint, fingerprints);
            var report = AnalysisReport.Prepare(reopened.CaptureProject(), ExportSource.SignalH1, "test", "saved", "test");
            Assert.Contains(report.Fields, f => f.Name.EndsWith(" / 采样与处理") &&
                f.Value.Contains(impact ? "逐次扣除预触发 64 点均值" : "Hann 窗；重叠 50%"));
            view.DataContext = null;
            if (impact)
            {
                // A second accepted hit, rather than extra quiet samples, makes coherence available.
                var fresh = ImpactEditor(model); await model.DetectSignalImpactsAsync(fresh);
                fresh.DecideImpact(true); fresh.ImpactIndex = 1; fresh.DecideImpact(true);
                await model.ComputeSignalTransferAsync(fresh); Assert.True(fresh.HasResults, fresh.Message);
                Assert.Equal(2, fresh.SelectedResult!.Source.AverageCount);
                Assert.Contains(fresh.SelectedResult.Bins, b => b.Coherence is not null);
                Assert.DoesNotContain("只有一次", fresh.ResultSummary);
                Assert.Empty(fresh.CoherenceNotice);
            }
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });
}
