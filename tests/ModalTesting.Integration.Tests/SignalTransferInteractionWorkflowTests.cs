using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public Task TransferReviewDecisionsKeepCurrentCandidateVisible(int selected) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await model.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(model); view.DataContext = editor;
            await model.DetectSignalImpactsAsync(editor); editor.TabIndex = 1; editor.ImpactTabIndex = 1; editor.ImpactIndex = selected;
            window.Show(); await TransferIdle(window); var choices = (ComboBox)view.FindName("ImpactList");
            editor.AcceptCleanImpacts(); await TransferIdle(window); Check("已接受");
            await model.PreviewSignalImpactAsync(editor); var plot = editor.ImpactPlot;
            editor.ImpactIndex = selected; await TransferIdle(window); Assert.Same(plot, editor.ImpactPlot);
            editor.RejectReason = "复核不采用"; editor.DecideImpact(false); await TransferIdle(window); Check("已排除");
            editor.DecideImpact(true); await TransferIdle(window); Check("已接受");
            choices.SetCurrentValue(Selector.SelectedIndexProperty, (selected + 1) % 3); await TransferIdle(window);
            Assert.Equal((selected + 1) % 3, editor.ImpactIndex); Assert.Null(editor.ImpactPlot);
            editor.ImpactThreshold = "11"; await TransferIdle(window); Assert.Equal(-1, choices.SelectedIndex); Assert.Null(choices.SelectedItem);
            await model.DetectSignalImpactsAsync(editor); await TransferIdle(window); Assert.Equal(0, choices.SelectedIndex);
            void Check(string decision)
            {
                Assert.Equal(selected, editor.ImpactIndex); Assert.Equal(selected, choices.SelectedIndex);
                Assert.Same(editor.ImpactRows[selected], choices.SelectedItem); Assert.Contains(decision, choices.Text);
                Assert.True(BindingOperations.IsDataBound(choices, Selector.SelectedIndexProperty));
            }
        }
        finally { view.DataContext = null; window.Close(); model.DisposeSignals(); }
    });

    [Theory]
    [InlineData("detect", false)]
    [InlineData("detect", true)]
    [InlineData("preview", false)]
    [InlineData("preview", true)]
    public Task TransferCancellationKeepsPageAndVisibleNotice(string operation, bool withH1) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            var path = await ImpactRecord(files, true); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            await model.OpenSignalAsync(path); var editor = ImpactEditor(model); view.DataContext = editor;
            await model.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts();
            if (withH1) await model.ComputeSignalTransferAsync(editor);
            await model.PreviewSignalImpactAsync(editor);
            var results = editor.Results; var review = editor.ImpactReview; var waveform = editor.ImpactPlot;
            editor.TabIndex = 1; editor.ImpactTabIndex = operation == "detect" ? 0 : 1;
            window.Show(); await TransferIdle(window);
            var tabs = (TabControl)view.FindName("ImpactTabs"); var before = tabs.SelectedIndex;
            var button = operation == "detect" ? (Button)view.FindName("DetectImpacts") : SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "查看所选波形"));
            Assert.True(button.IsEnabled && button.IsVisible); button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(model.IsBusy); model.StopSignalOperation(); await TransferFinished(model, window);
            Assert.Equal(before, tabs.SelectedIndex); Assert.Equal(before, editor.ImpactTabIndex);
            var message = (TextBlock)view.FindName("TransferMessage"); Assert.True(message.IsVisible); Assert.Contains("已取消", message.Text);
            Assert.Same(results, editor.Results); Assert.Same(review, editor.ImpactReview); Assert.Same(waveform, editor.ImpactPlot);
            Assert.True(button.IsEnabled); Assert.False(editor.Busy); Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferFinished(model, window);
            Assert.DoesNotContain("已取消", editor.Message); Assert.Equal(operation == "detect" ? 1 : 2, tabs.SelectedIndex);
            Assert.True(BindingOperations.IsDataBound(tabs, Selector.SelectedIndexProperty));
        }
        finally { view.DataContext = null; window.Close(); model.DisposeSignals(); }
    });

    [Fact]
    public Task TransferSuccessNavigationKeepsBindingsAndSavedLocation() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var model = new MainWindowViewModel(hardware);
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await model.OpenSignalAsync(await ImpactRecord(files, true)); _ = ImpactEditor(model);
            Assert.True(model.PrepareFrequencyWorkspace()); var editor = model.FrequencyTransferEditor!;
            editor.AnalysisMode = 1; editor.ImpactThreshold = "10"; editor.TabIndex = 1; view.DataContext = editor;
            window.Show(); await TransferIdle(window);
            ((Button)view.FindName("DetectImpacts")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferFinished(model, window);
            var tabs = (TabControl)view.FindName("TransferTabs"); var impacts = (TabControl)view.FindName("ImpactTabs");
            Assert.Equal(1, impacts.SelectedIndex); Assert.True(BindingOperations.IsDataBound(impacts, Selector.SelectedIndexProperty)); Assert.Equal(1, editor.ImpactTabIndex);
            editor.ImpactTabIndex = 0; await TransferIdle(window); Assert.Equal(0, impacts.SelectedIndex);
            impacts.SetCurrentValue(Selector.SelectedIndexProperty, 1); await TransferIdle(window); Assert.Equal(1, editor.ImpactTabIndex);
            editor.AcceptCleanImpacts();
            ((Button)view.FindName("ComputeTransfer")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferFinished(model, window);
            Assert.True(editor.HasResults, editor.Message); Assert.Equal(2, tabs.SelectedIndex);
            Assert.True(BindingOperations.IsDataBound(tabs, Selector.SelectedIndexProperty)); Assert.Equal(2, editor.TabIndex);
            tabs.SetCurrentValue(Selector.SelectedIndexProperty, 1); await TransferIdle(window); Assert.Equal(1, editor.TabIndex);
            SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "查看所选波形")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferFinished(model, window);
            Assert.NotNull(editor.ImpactPlot); Assert.Equal(2, editor.ImpactTabIndex); Assert.True(BindingOperations.IsDataBound(impacts, Selector.SelectedIndexProperty));
            var fingerprints = editor.Results.Select(r => r.Fingerprint).ToArray();
            impacts.SetCurrentValue(Selector.SelectedIndexProperty, 1); await TransferIdle(window);
            Assert.True(await model.SaveProjectAsync(files.Path("navigation.mtproj")), model.ErrorMessage);
            Assert.True(await model.OpenProjectAsync(files.Path("navigation.mtproj")), model.ErrorMessage);
            var restored = model.FrequencyTransferEditor!; Assert.Equal(1, restored.TabIndex); Assert.Equal(1, restored.ImpactTabIndex);
            Assert.Equal(fingerprints, restored.Results.Select(r => r.Fingerprint)); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); model.DisposeSignals(); }
    });

    [Fact]
    public Task TransferPreviewFailureShowsNoticeWithoutNavigatingToOldWaveform() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await model.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(model); view.DataContext = editor;
            await model.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); await model.ComputeSignalTransferAsync(editor); await model.PreviewSignalImpactAsync(editor);
            var good = editor.ImpactReview!; var results = editor.Results; var plot = editor.ImpactPlot;
            // Fault injection changes only the generated review fingerprint, never a user recording.
            editor.RestoreImpacts(new(good.Settings, good.Responses, good.Candidates.Select(c => c with { SampleFingerprint = new string('0', 64) }).ToArray()));
            editor.TabIndex = 1; editor.ImpactTabIndex = 1; window.Show(); await TransferIdle(window);
            var preview = SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "查看所选波形"));
            preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferFinished(model, window);
            Assert.Equal(1, ((TabControl)view.FindName("ImpactTabs")).SelectedIndex);
            Assert.True(((TextBlock)view.FindName("TransferMessage")).IsVisible); Assert.Contains("波形读取失败", editor.Message);
            Assert.Same(results, editor.Results); Assert.Same(plot, editor.ImpactPlot);
            editor.RestoreImpacts(good); preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferFinished(model, window);
            Assert.DoesNotContain("失败", editor.Message); Assert.Equal(2, editor.ImpactTabIndex);
        }
        finally { view.DataContext = null; window.Close(); model.DisposeSignals(); }
    });

    private static Window TransferTestWindow(SignalTransferView view) => new() { Content = view, Width = 1100, Height = 750, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };

    [Fact]
    public Task TransferComputeCancellationAndFailureKeepPriorH1UntilSuccessfulRetry() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(model);
            Assert.True(await model.DetectSignalImpactsAsync(editor)); editor.AcceptCleanImpacts();
            Assert.True(await model.ComputeSignalTransferAsync(editor)); var results = editor.Results; var plot = editor.H1Plot;
            var task = model.ComputeSignalTransferAsync(editor); model.StopSignalOperation(); Assert.False(await task);
            Assert.True(editor.HasOperationNotice); Assert.Same(results, editor.Results); Assert.Same(plot, editor.H1Plot);
            var good = editor.ImpactReview!;
            editor.RestoreImpacts(new(good.Settings, good.Responses, good.Candidates.Select(c => c with { SampleFingerprint = new string('0', 64) }).ToArray()));
            Assert.False(await model.ComputeSignalTransferAsync(editor)); Assert.Contains("H1 计算失败", editor.Message);
            Assert.True(editor.HasOperationNotice); Assert.Same(results, editor.Results); Assert.Same(plot, editor.H1Plot);
            editor.RestoreImpacts(good); Assert.True(await model.ComputeSignalTransferAsync(editor)); Assert.False(editor.HasOperationNotice);
            Assert.Equal(results.Select(r => r.Fingerprint), editor.Results.Select(r => r.Fingerprint));
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task TransferArchiveLimitFailureRemainsVisibleAlongsideExistingH1() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); var editor = model.CreateSignalTransferEditor();
            Assert.True(await model.ComputeSignalTransferAsync(editor)); editor.MinimumHz = "90"; editor.MaximumHz = "150";
            for (var i = 1; i < 128; i++) Assert.True(model.AddMeasurement());
            view.DataContext = editor; editor.TabIndex = 3; window.Show(); await TransferIdle(window);
            var result = editor.Results; var add = (Button)view.FindName("AddTransfer"); Assert.True(add.IsEnabled && add.IsVisible);
            add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferIdle(window);
            Assert.Equal(128, model.Measurements.Count); Assert.Same(result, editor.Results); Assert.Equal(3, editor.TabIndex);
            Assert.Contains("128", editor.Message); Assert.True(editor.HasOperationNotice);
            Assert.True(((TextBlock)view.FindName("TransferMessage")).IsVisible);
            Assert.True(BindingOperations.IsDataBound((TabControl)view.FindName("TransferTabs"), Selector.SelectedIndexProperty));
        }
        finally { view.DataContext = null; window.Close(); model.DisposeSignals(); }
    });

    private static async Task TransferIdle(Window window) { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    private static async Task TransferFinished(MainWindowViewModel model, Window window)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (model.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(5);
        Assert.False(model.IsBusy); await TransferIdle(window);
    }
}
