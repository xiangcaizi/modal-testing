using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("ImpactThreshold")]
    [InlineData("ImpactPreTrigger")]
    [InlineData("ImpactTail")]
    [InlineData("ImpactPreLimit")]
    public Task ReviewSameParameterPreservesResultsUntilValueActuallyChanges(string property) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = await ImpactRecord(files, true); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            await vm.OpenSignalAsync(path); var editor = ImpactEditor(vm);
            await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); await vm.ComputeSignalTransferAsync(editor); await vm.PreviewSignalImpactAsync(editor);
            var review = editor.ImpactReview; var results = editor.Results; var plot = editor.ImpactPlot;
            var changes = 0; editor.DraftChanged += () => changes++;
            var setting = typeof(SignalTransferEditorModel).GetProperty(property)!; setting.SetValue(editor, setting.GetValue(editor));
            Assert.Same(review, editor.ImpactReview); Assert.Same(results, editor.Results); Assert.Same(plot, editor.ImpactPlot); Assert.Equal(0, changes);
            setting.SetValue(editor, property == "ImpactThreshold" ? "11" : property == "ImpactPreTrigger" ? "65" : "0.06");
            Assert.Null(editor.ImpactReview); Assert.Empty(editor.Results); Assert.Null(editor.ImpactPlot); Assert.True(changes > 0);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        }
        finally { vm.DisposeSignals(); }
    });

    [Theory][InlineData(0)][InlineData(1)]
    public Task ReviewSameResponsePreservesWaveformAndRealSwitchClearsIt(int response) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await vm.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(vm); view.DataContext = editor;
            await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); editor.TabIndex = 1; editor.ImpactTabIndex = 2;
            window.Show(); await TransferIdle(window); editor.ImpactResponseIndex = response;
            await vm.PreviewSignalImpactAsync(editor); await TransferIdle(window);
            var plot = editor.ImpactPlot!; var changes = 0; editor.DraftChanged += () => changes++;
            editor.ImpactResponseIndex = response; await TransferIdle(window);
            Assert.Same(plot, editor.ImpactPlot); Assert.Equal(0, changes);
            Assert.Equal(-editor.ImpactReview!.Settings.PreTriggerSamples / editor.Header.ActualRateHz, ((LineSeries)plot.Series[0]).Points[0].X);
            editor.ImpactResponseIndex = 1 - response; await TransferIdle(window); Assert.Null(editor.ImpactPlot); Assert.True(changes > 0);
            await vm.PreviewSignalImpactAsync(editor); Assert.NotSame(plot, editor.ImpactPlot);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Fact]
    public Task ReviewRepeatedRejectionKeepsH1ButChangedReasonRequiresRecompute() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await vm.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(vm); view.DataContext = editor;
            await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); editor.ImpactIndex = 1;
            editor.RejectReason = "不采用这次敲击"; editor.DecideImpact(false); await vm.ComputeSignalTransferAsync(editor);
            editor.TabIndex = 1; editor.ImpactTabIndex = 1; window.Show(); await TransferIdle(window);
            var reject = SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "排除所选"));
            Assert.False(reject.IsEnabled); var results = editor.Results; var review = editor.ImpactReview; var changes = 0; editor.DraftChanged += () => changes++;
            editor.DecideImpact(false); Assert.Same(results, editor.Results); Assert.Same(review, editor.ImpactReview); Assert.Equal(0, changes);
            editor.RejectReason = editor.RejectReason; Assert.Equal(0, changes);
            editor.RejectReason = "  不采用这次敲击  "; await TransferIdle(window); Assert.False(reject.IsEnabled);
            editor.RejectReason = "补充复核原因"; await TransferIdle(window); Assert.True(reject.IsEnabled);
            reject.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferIdle(window);
            Assert.Equal("补充复核原因", editor.SelectedImpact!.Reason); Assert.Empty(editor.Results); Assert.False(reject.IsEnabled);
            await vm.ComputeSignalTransferAsync(editor); Assert.Equal(results.Select(r => r.Bins.ToArray()), editor.Results.Select(r => r.Bins.ToArray()));
            editor.DecideImpact(true); Assert.Equal(ImpactDecision.Accepted, editor.SelectedImpact.Decision); Assert.Empty(editor.Results);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)]
    public Task ReviewRejectedBandDragIsVisibleAndClearsAfterCorrection(int chart) => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware()); var spectrum = SignalTransferFixture.Spectrum();
        var editor = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options);
        editor.Publish([spectrum], 90, 150); editor.TabIndex = 2; editor.ChartTabIndex = chart;
        var view = new SignalTransferView(editor); var window = TransferTestWindow(view);
        try
        {
            window.Show(); await TransferIdle(window); var changes = 0; editor.DraftChanged += () => changes++;
            editor.SetBandFromPlot(120.01, 120.02); await TransferIdle(window);
            Assert.Equal("90", editor.MinimumHz); Assert.Equal("150", editor.MaximumHz); Assert.Same(spectrum, editor.SelectedResult); Assert.Equal(0, changes);
            var notice = Assert.IsType<TextBlock>(view.FindName("BandSelectionErrorText")); Assert.True(notice.IsVisible); Assert.Contains("未更改", notice.Text);
            editor.Curve = 1; await TransferIdle(window); Assert.True(notice.IsVisible);
            editor.SetBandFromPlot(130, 100); await TransferIdle(window); Assert.False(notice.IsVisible); Assert.Equal("100", editor.MinimumHz); Assert.Equal("130", editor.MaximumHz);
            editor.SetBandFromPlot(120.01, 120.02); editor.MinimumHz = "101"; await TransferIdle(window); Assert.False(notice.IsVisible);
            editor.SetBandFromPlot(120.01, 120.02); editor.ResetInitialBand(); await TransferIdle(window); Assert.False(notice.IsVisible);
            editor.SetBandFromPlot(120.01, 120.02); editor.Publish([spectrum], 90, 150); await TransferIdle(window); Assert.False(notice.IsVisible);
            var saved = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options, true, 0); saved.Publish([spectrum], 90, 150);
            view.DataContext = saved; saved.SetBandFromPlot(120.01, 120.02); await TransferIdle(window); Assert.False(notice.IsVisible); Assert.Equal("90", saved.MinimumHz);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Fact]
    public Task ReviewUnchangedInputsAndFailedDragKeepSavedDraftClean() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await vm.OpenSignalAsync(await ImpactRecord(files, true)); _ = ImpactEditor(vm);
            Assert.True(vm.OpenFrequencyForCurrentRecord()); var editor = vm.FrequencyTransferEditor!;
            editor.AnalysisMode = 1; editor.ImpactThreshold = "10";
            await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); await vm.ComputeSignalTransferAsync(editor);
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; editor.TabIndex = 2;
            var file = files.Path("review.mtproj"); Assert.True(await vm.SaveProjectAsync(file), vm.ErrorMessage); Assert.False(vm.IsDirty);
            var results = editor.Results; var review = editor.ImpactReview;
            editor.ImpactThreshold = editor.ImpactThreshold; editor.ImpactPreTrigger = editor.ImpactPreTrigger;
            editor.ImpactTail = editor.ImpactTail; editor.ImpactPreLimit = editor.ImpactPreLimit;
            editor.ImpactResponseIndex = editor.ImpactResponseIndex; editor.RejectReason = editor.RejectReason;
            editor.SetBandFromPlot(120.01, 120.02);
            Assert.False(vm.IsDirty); Assert.Same(results, editor.Results); Assert.Same(review, editor.ImpactReview);
            Assert.True(await vm.OpenProjectAsync(file), vm.ErrorMessage); editor = vm.FrequencyTransferEditor!;
            Assert.Equal(results.Select(r => r.Fingerprint), editor.Results.Select(r => r.Fingerprint));
            Assert.Equal(review!.Candidates, editor.ImpactReview!.Candidates);
            Assert.Equal("90", editor.MinimumHz); Assert.Equal("150", editor.MaximumHz);
            Assert.Equal(2, editor.TabIndex); Assert.Empty(editor.BandSelectionError);
            editor.ImpactThreshold = "11"; Assert.True(vm.IsDirty); Assert.Empty(editor.Results); Assert.Null(editor.ImpactReview);
        }
        finally { vm.DisposeSignals(); }
    });
}
