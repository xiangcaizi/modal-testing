using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0)][InlineData(1)]
    public Task SavedImpactPreviewStartsWithCurrentFrfResponse(int response) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await vm.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(vm);
            await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); await vm.ComputeSignalTransferAsync(editor);
            editor.ResultIndex = response; var source = editor.SelectedResult!.Source;
            Assert.True(vm.AddSignalTransferMeasurements(editor), editor.Message);
            var saved = vm.CreateSavedTransferEditor();
            Assert.Equal(source.ResponseChannel, saved.ImpactReview!.Responses[saved.ImpactResponseIndex]);
            Assert.True(await vm.PreviewSignalImpactAsync(saved), saved.Message);
            Assert.Equal(source.Header.Channels[source.ResponseChannel].Name, saved.ImpactPlot!.Series.OfType<LineSeries>().Last().Title);
            Assert.False(saved.CanEdit);
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task ImpactWaveformPageAndSelectionsSurviveSaveReopenWithoutReadingRawAutomatically() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var raw = await ImpactRecord(files, true); var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw));
            await vm.OpenSignalAsync(raw); _ = ImpactEditor(vm); Assert.True(vm.PrepareFrequencyWorkspace());
            var editor = vm.FrequencyTransferEditor!; editor.AnalysisMode = 1; editor.ImpactThreshold = "10";
            await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); await vm.ComputeSignalTransferAsync(editor);
            editor.ImpactIndex = 1; editor.ImpactResponseIndex = 1; await vm.PreviewSignalImpactAsync(editor);
            editor.TabIndex = 1; editor.ImpactTabIndex = 2; var fingerprints = editor.Results.Select(r => r.Fingerprint).ToArray();
            var path = files.Path("waveform.mtproj"); Assert.True(await vm.SaveProjectAsync(path)); Assert.True(await vm.OpenProjectAsync(path));
            var restored = vm.FrequencyTransferEditor!;
            Assert.Equal(1, restored.TabIndex); Assert.Equal(2, restored.ImpactTabIndex);
            Assert.Equal(1, restored.ImpactIndex); Assert.Equal(1, restored.ImpactResponseIndex); Assert.Null(restored.ImpactPlot);
            Assert.Equal(fingerprints, restored.Results.Select(r => r.Fingerprint));
            Assert.True(await vm.PreviewSignalImpactAsync(restored), restored.Message); Assert.NotNull(restored.ImpactPlot);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw)));
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory][InlineData("not-detected")][InlineData("response")][InlineData("missing-record")][InlineData("incomplete")]
    public Task ImpactWaveformExplainsEmptyStateAndKeepsCurrentContext(string state) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await vm.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(vm);
            if (state != "not-detected")
            {
                await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); await vm.ComputeSignalTransferAsync(editor);
                if (state == "response") { await vm.PreviewSignalImpactAsync(editor); editor.ImpactResponseIndex = 1; }
                else if (state == "missing-record") await vm.OpenSignalAsync(await files.Record());
                else
                {
                    var review = editor.ImpactReview!;
                    editor.RestoreImpacts(new(review.Settings, review.Responses, review.Candidates.Select(c => c with { Flags = c.Flags | SignalImpactFlags.Incomplete, Decision = ImpactDecision.Pending }).ToArray()));
                }
            }
            var results = editor.Results; var reviewBefore = editor.ImpactReview;
            editor.TabIndex = 1; editor.ImpactTabIndex = 2; view.DataContext = editor; window.Show(); await TransferIdle(window);
            var placeholder = Assert.IsType<Border>(view.FindName("ImpactWaveformPlaceholder"));
            Assert.True(placeholder.IsVisible); Assert.Null(editor.ImpactPlot);
            var hint = Assert.IsType<TextBlock>(view.FindName("ImpactWaveformHint"));
            Assert.Contains(state switch { "not-detected" => "识别", "missing-record" => "原始记录", "incomplete" => "不完整", _ => "读取波形" }, hint.Text);
            var read = Assert.IsType<Button>(view.FindName("ReadImpactWaveform"));
            Assert.Equal(state == "response", read.IsEnabled);
            if (state == "response")
            {
                var caption = Assert.IsType<TextBlock>(view.FindName("ImpactWaveformContextText"));
                var name = editor.Header.Channels[editor.ImpactReview!.Responses[1]].Name;
                Assert.Contains(name, caption.Text); Assert.Contains("01", caption.Text); Assert.Contains("已接受", caption.Text);
                read.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferFinished(vm, window);
                Assert.False(placeholder.IsVisible); Assert.NotNull(editor.ImpactPlot);
                Assert.Equal(name, editor.ImpactPlot.Series.OfType<LineSeries>().Last().Title);
                editor.DecideImpact(false); await TransferIdle(window); Assert.Contains("已排除", caption.Text);
            }
            else { Assert.Same(results, editor.Results); Assert.Same(reviewBefore, editor.ImpactReview); }
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });
}
