using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(1024, 0)][InlineData(1024, 1)][InlineData(8192, 0)][InlineData(8192, 1)]
    public Task ImpactTrackerReadsStoredSamplesWithRelativeTimeAndCalibratedUnits(int length, int response) => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var reader = new SignalImpactFixture.Reader(count: 12000, triggers: [512]);
            // A real offset must remain in the preview; H1 subtracts the pretrigger mean separately.
            for (var i = 0; i < reader.Values[response].Length; i++) reader.Values[response][i] += .025;
            var options = SignalImpactFixture.Options(reader) with { SegmentLength = length };
            var analyzer = new SignalImpactAnalyzer(); var review = await analyzer.DetectAsync(reader, options, [response], new(10, 64));
            Assert.Single(review.Candidates); Assert.True(review.Candidates[0].CanAccept);
            review = new(review.Settings, review.Responses, review.Candidates.Select(c => c with { Decision = ModalTesting.Core.Acquisition.ImpactDecision.Accepted }).ToArray());
            var spectra = await analyzer.AnalyzeAsync(reader, options, review);
            Assert.Equal(response == 0 ? 2 : -.6, spectra[0].Bins[20].Real!.Value, 10);
            var editor = new SignalTransferEditorModel(vm, reader.Header, options); editor.RestoreImpacts(review);
            var channels = new[] { 2, response }; var raw = await SignalImpactAnalyzer.ReadAsync(reader, channels, 448, length, default);
            editor.PublishImpactWaveform(raw, channels);
            var plot = editor.ImpactPlot!; _ = new SvgExporter { Width = 800, Height = 500 }.ExportToString(plot);
            foreach (var (line, c) in plot.Series.OfType<LineSeries>().Select((s, i) => (s, i)))
            {
                var peak = line.Points.FindIndex(p => p.X == 0); Assert.True(peak > 0);
                var a = line.Points[peak - 1]; var b = line.Points[peak];
                var point = line.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2));
                var hit = line.GetNearestPoint(point, true) ?? line.GetNearestPoint(point, false);
                Assert.NotNull(hit); Assert.Contains(hit.DataPoint, line.Points);
                Assert.Contains("相对触发时间:", hit.Text); Assert.Contains(c == 0 ? " N" : " m/s²", hit.Text);
                var scale = c == 0 ? 50d : SignalCalibration.StandardGravity / .1;
                foreach (var p in line.Points)
                {
                    var sample = (int)Math.Round(p.X * reader.Header.ActualRateHz + 64);
                    Assert.Equal(raw[c][sample] * scale, p.Y, 10);
                }
                Assert.Equal(raw[c].Min() * scale, line.Points.Min(p => p.Y), 10);
                Assert.Equal(raw[c].Max() * scale, line.Points.Max(p => p.Y), 10);
            }
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory]
    [InlineData(false, false)][InlineData(false, true)][InlineData(true, false)][InlineData(true, true)]
    public Task ImpactResetZoomRestoresAllAxesWithoutReReadingOrChangingSavedResults(bool saved, bool busy) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            var raw = await ImpactRecord(files, true); var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw));
            await vm.OpenSignalAsync(raw); _ = ImpactEditor(vm); Assert.True(vm.PrepareFrequencyWorkspace());
            var editor = vm.FrequencyTransferEditor!; editor.AnalysisMode = 1; editor.ImpactThreshold = "10";
            Assert.True(await vm.DetectSignalImpactsAsync(editor)); editor.AcceptCleanImpacts(); Assert.True(await vm.ComputeSignalTransferAsync(editor));
            editor.MinimumHz = "90"; editor.MaximumHz = "150";
            Assert.True(vm.AddSignalTransferMeasurements(editor), editor.Message);
            if (saved) editor = vm.CreateSavedTransferEditor();
            editor.TabIndex = 1; editor.ImpactTabIndex = 2; view.DataContext = editor; window.Show(); await TransferIdle(window);
            var reset = Assert.IsType<Button>(view.FindName("ResetImpactZoom")); Assert.False(reset.IsEnabled);
            Assert.True(await vm.PreviewSignalImpactAsync(editor)); await TransferIdle(window); Assert.True(reset.IsEnabled);
            var plot = editor.ImpactPlot!; var review = editor.ImpactReview; var results = editor.Results;
            var axes = plot.Axes.Select(a => (a.ActualMinimum, a.ActualMaximum)).ToArray();
            foreach (var axis in plot.Axes) axis.Zoom(.1, .2);
            plot.InvalidatePlot(false); await TransferIdle(window);
            editor.Busy = busy; await TransferIdle(window); Assert.True(reset.IsEnabled);
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferIdle(window);
            foreach (var (axis, index) in plot.Axes.Select((a, i) => (a, i)))
            { Assert.Equal(axes[index].ActualMinimum, axis.ActualMinimum, 8); Assert.Equal(axes[index].ActualMaximum, axis.ActualMaximum, 8); }
            Assert.Same(plot, editor.ImpactPlot); Assert.Same(review, editor.ImpactReview); Assert.Same(results, editor.Results);
            editor.Busy = false;
            var csvPath = files.Path("before.csv");
            await new ResultExportWriter().WriteFileAsync(csvPath, ResultExport.Prepare(vm.CaptureProject(), new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv)));
            var before = await File.ReadAllTextAsync(csvPath);
            var path = files.Path("readout.mtproj"); Assert.True(await vm.SaveProjectAsync(path)); Assert.True(await vm.OpenProjectAsync(path));
            var restored = saved ? vm.CreateSavedTransferEditor() : vm.FrequencyTransferEditor!;
            Assert.Null(restored.ImpactPlot); view.DataContext = restored; await TransferIdle(window); Assert.False(reset.IsEnabled);
            Assert.True(await vm.PreviewSignalImpactAsync(restored)); await TransferIdle(window); Assert.True(reset.IsEnabled);
            var afterPath = files.Path("after.csv");
            await new ResultExportWriter().WriteFileAsync(afterPath, ResultExport.Prepare(vm.CaptureProject(), new(ExportSource.SignalH1, ExportContent.Curve, ExportFormat.Csv)));
            Assert.Equal(before, await File.ReadAllTextAsync(afterPath)); Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw)));
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });
}
