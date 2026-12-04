using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot.Axes;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("MinimumHz", "9,0", "频段下限")]
    [InlineData("MaximumHz", "1,50", "频段上限")]
    [InlineData("MinimumHz", "", "频段下限")]
    [InlineData("MaximumHz", "bad", "频段上限")]
    [InlineData("MinimumHz", "NaN", "频段下限")]
    [InlineData("MaximumHz", "1e999", "频段上限")]
    public Task TransferInvalidNumbersAreRejectedConsistentlyAndRecover(string property, string text, string field) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var oldCulture = CultureInfo.CurrentCulture; CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await vm.OpenSignalAsync(await TransferRecord(files)); TransferOptions(vm);
            var editor = vm.CreateSignalTransferEditor(); await vm.ComputeSignalTransferAsync(editor);
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; editor.TabIndex = 2; view.DataContext = editor;
            window.Show(); await TransferIdle(window); var results = editor.Results;
            var box = SortChildren(view).OfType<TextBox>().Single(b => BindingOperations.GetBinding(b, TextBox.TextProperty)?.Path.Path == property);
            box.Text = text; await TransferIdle(window);
            Assert.False(editor.CanAdd); Assert.Contains(field, editor.BandError);
            Assert.Contains(field, Assert.Throws<ArgumentException>(() => editor.Inputs()).Message);
            Assert.Contains(SortChildren(view).OfType<TextBlock>(), b => b.IsVisible && b.Text.Contains(field));
            Assert.False(vm.AddSignalTransferMeasurements(editor)); Assert.Single(vm.Measurements); Assert.Same(results, editor.Results);
            box.Text = property == "MinimumHz" ? "9e1" : "1.5e2"; await TransferIdle(window);
            Assert.True(editor.CanAdd, editor.BandError); Assert.Equal(90, editor.Inputs()[0].MinimumHz); Assert.Equal(150, editor.Inputs()[0].MaximumHz);
            Assert.Same(results, editor.Results); Assert.True(vm.AddSignalTransferMeasurements(editor));
            Assert.Equal(90, vm.CurrentSignalTransfer!.MinimumHz); Assert.Equal(150, vm.CurrentSignalTransfer.MaximumHz);
            var project = files.Path("valid-input.mtproj"); Assert.True(await vm.SaveProjectAsync(project)); Assert.True(await vm.OpenProjectAsync(project));
            Assert.Equal(90, vm.CurrentSignalTransfer!.MinimumHz); Assert.Equal(150, vm.CurrentSignalTransfer.MaximumHz);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); CultureInfo.CurrentCulture = oldCulture; }
    });

    [Theory]
    [InlineData("ImpactThreshold", "1,0", "正向触发阈值", "1e1")]
    [InlineData("ImpactPreTrigger", "6.4", "预触发点数", "64")]
    [InlineData("ImpactTail", "0,05", "尾部 RMS/峰值上限", "5e-2")]
    [InlineData("ImpactPreLimit", "NaN", "触发前 RMS/峰值上限", "0.05")]
    public Task ImpactInvalidNumbersNameTheFieldAndDisableDetection(string property, string text, string field, string corrected) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            await vm.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(vm); view.DataContext = editor; editor.TabIndex = 1;
            window.Show(); await TransferIdle(window);
            foreach (var expander in SortChildren(view).OfType<Expander>()) expander.IsExpanded = true;
            await TransferIdle(window);
            var box = SortChildren(view).OfType<TextBox>().Single(b => BindingOperations.GetBinding(b, TextBox.TextProperty)?.Path.Path == property);
            box.Text = text; await TransferIdle(window);
            Assert.False(((Button)view.FindName("DetectImpacts")).IsEnabled); Assert.Contains(field, editor.ImpactError);
            Assert.Contains(field, Assert.Throws<ArgumentException>(() => editor.ImpactSettings()).Message);
            Assert.False(await vm.DetectSignalImpactsAsync(editor)); Assert.Null(editor.ImpactReview);
            box.Text = corrected; await TransferIdle(window); Assert.True(editor.CanDetectImpacts, editor.ImpactError);
            Assert.True(await vm.DetectSignalImpactsAsync(editor)); editor.AcceptCleanImpacts(); Assert.True(await vm.ComputeSignalTransferAsync(editor));
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Theory][InlineData("full")][InlineData("visible")][InlineData("drag")]
    public Task ReapplyingSameSampleRangePreservesResultsReadoutsZoomAndExport(string action) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = await files.Record(); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            await vm.OpenSignalAsync(path); if (action != "full") vm.SelectSignalRange(.25, 1.75);
            await vm.AnalyzeSignalAsync(); Assert.NotNull(vm.SignalResult); await vm.PinSignalTimeAsync(.5, 1); vm.PinSignalFrequency(128, 1);
            var result = vm.SignalResult; var time = vm.SignalTimePlot; var spectrum = vm.SignalSpectrumPlot; var reading = vm.SignalTimeA;
            var axis = time!.Axes.Single(a => a.Position == AxisPosition.Bottom); axis.Zoom(.25, 1.75);
            var csv = files.Path("before.csv"); await vm.SaveSignalOutputAsync(csv, "spectrum"); var before = await File.ReadAllTextAsync(csv);
            var project = files.Path("unchanged.mtproj"); Assert.True(await vm.SaveProjectAsync(project)); Assert.False(vm.IsDirty);
            if (action == "full") vm.FullSignalRangeCommand.Execute(null);
            else if (action == "visible") vm.UseVisibleSignalRangeCommand.Execute(null);
            else vm.SelectSignalRange(1.750001, .250001); // Same samples, reversed drag with sub-sample differences.
            Assert.Same(result, vm.SignalResult); Assert.Same(time, vm.SignalTimePlot); Assert.Same(spectrum, vm.SignalSpectrumPlot); Assert.Same(reading, vm.SignalTimeA);
            ((OxyPlot.IPlotModel)time).Update(true);
            Assert.False(vm.IsDirty); Assert.True(vm.CanExportSignal); Assert.Equal(.25, axis.ActualMinimum); Assert.Equal(1.75, axis.ActualMaximum);
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum"); Assert.Equal(before, await File.ReadAllTextAsync(files.Path("after.csv")));
            vm.SelectSignalRange(.5, 1.5); Assert.Null(vm.SignalResult); Assert.False(vm.CanExportSignal); Assert.True(vm.IsDirty);
            vm.SignalStartSeconds = "bad"; vm.SelectSignalRange(0, 2); Assert.True(vm.SignalParametersValid);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task RestoreUnchangedCalibrationPreservesAnalysisAndInvalidEditCanRecover() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = vm };
        var window = new Window { Content = view, Width = 1200, Height = 820, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await vm.OpenSignalAsync(await TransferRecord(files)); TransferOptions(vm); await vm.AnalyzeSignalAsync();
            window.Show(); await TransferIdle(window);
            foreach (var expander in SortChildren(view).OfType<Expander>().ToArray()) expander.IsExpanded = true;
            await TransferIdle(window);
            var restore = SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "恢复采集时设置"));
            Assert.False(restore.IsEnabled); var result = vm.SignalResult; var calibration = vm.SignalCalibration; var original = calibration!.Snapshot();
            vm.UseRecordedSignalCalibration(); Assert.Same(result, vm.SignalResult); Assert.Same(calibration, vm.SignalCalibration);
            vm.SignalCalibration!.SensitivityText = "bad"; await TransferIdle(window); Assert.True(restore.IsEnabled); Assert.Null(vm.SignalResult);
            restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await TransferIdle(window);
            Assert.False(restore.IsEnabled); Assert.False(vm.SignalCalibration!.HasErrors); await vm.AnalyzeSignalAsync(); Assert.NotNull(vm.SignalResult);
            vm.SelectedSignalChannel = 1; vm.SignalCalibration!.SensitivityText = "200"; vm.SelectedSignalChannel = 0;
            Assert.Equal(original, vm.SignalCalibration!.Snapshot()); vm.UseRecordedSignalCalibration();
            vm.SelectedSignalChannel = 1; Assert.Equal("200", vm.SignalCalibration!.SensitivityText); vm.UseRecordedSignalCalibration();
            Assert.NotEqual("200", vm.SignalCalibration!.SensitivityText);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });
}
