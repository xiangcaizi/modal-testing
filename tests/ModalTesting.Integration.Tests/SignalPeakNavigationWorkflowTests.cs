using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public Task PeakNavigationReturnsToSelectedPeakAfterManualViewing(int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalAnalysisView { DataContext = vm }; var window = PeakTestWindow(view);
        try
        {
            var path = await files.Record(); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Assert.True(await vm.OpenSignalAsync(path), vm.ErrorMessage); await vm.AnalyzeSignalAsync(); vm.SignalCurve = vm.SignalCurves[kind];
            var result = vm.SignalResult!; var start = vm.SignalStartSeconds; var end = vm.SignalEndSeconds;
            await vm.PinSignalTimeAsync(.2, 1); var timeReading = vm.SignalTimeA;
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum"); Assert.False(vm.HasError, vm.ErrorMessage);
            window.Show(); ((TabItem)view.FindName("SignalPeaksTab")).IsSelected = true; await Idle();
            var peak = vm.SignalPeaks.Single(p => p.FrequencyHz == 320);
            ((DataGrid)view.FindName("SignalPeakTable")).SelectedItem = peak; await Idle();
            var plot = vm.SignalSpectrumPlot!;
            vm.PinSignalFrequency(128, 1); vm.PinSignalFrequency(640, 2); var b = vm.SignalFrequencyB;
            plot.Axes[0].Zoom(600, 800); plot.Axes[1].Zoom(100, 200); plot.InvalidatePlot(false); await Idle();
            var button = SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "查看峰值所在频谱"));
            Assert.True(button.IsEnabled); button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            Assert.Equal(320, vm.SignalFrequencyA!.FrequencyHz); Assert.Same(b, vm.SignalFrequencyB);
            var step = result.Header.ActualRateHz / result.Options.SegmentLength;
            CheckFrequencyRange(vm.SignalSpectrumPlot!, 320 - step * 5, 320 + step * 5);
            Assert.InRange(peak.Value, plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum);
            Assert.Equal(0, ((TabControl)view.FindName("ResultTabs")).SelectedIndex);
            Assert.Equal(3, ((ComboBox)view.FindName("PlotLayoutSelector")).SelectedIndex);
            Assert.Same(peak, vm.SelectedSignalPeak); Assert.Same(result, vm.SignalResult); Assert.Same(timeReading, vm.SignalTimeA);
            Assert.Equal(start, vm.SignalStartSeconds); Assert.Equal(end, vm.SignalEndSeconds);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum"); Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Fact]
    public Task PeakNavigationRequiresAnAvailableSelectedPeak() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = vm }; var window = PeakTestWindow(view);
        try
        {
            Assert.True(await vm.OpenSignalAsync(await files.Record()), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            window.Show(); ((TabItem)view.FindName("SignalPeaksTab")).IsSelected = true; await Idle();
            var button = SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "查看峰值所在频谱"));
            Assert.False(button.IsEnabled);
            ((DataGrid)view.FindName("SignalPeakTable")).SelectedItem = vm.SignalPeaks[0]; await Idle(); Assert.True(button.IsEnabled);
            vm.SignalPeakEnd = "invalid"; await Idle(); Assert.False(button.IsEnabled); Assert.Null(vm.SelectedSignalPeak);
            vm.SignalPeakEnd = ""; await Idle(); Assert.False(button.IsEnabled);
            vm.SelectedSignalPeak = vm.SignalPeaks[0]; await Idle(); Assert.True(button.IsEnabled);
            await File.WriteAllTextAsync(files.Path("cancel.frf"), "100 1 2\n200 3 4");
            vm.PinSignalFrequency(640, 1); var before = vm.SignalFrequencyA;
            var checkedWhileBusy = false;
            await vm.ImportAsync(files.Path("cancel.frf"), _ =>
            {
                checkedWhileBusy = true;
                button.GetBindingExpression(UIElement.IsEnabledProperty)!.UpdateTarget();
                Assert.False(button.IsEnabled); vm.LocateSelectedSignalPeak(); Assert.Same(before, vm.SignalFrequencyA);
                return null;
            });
            Assert.True(checkedWhileBusy); Assert.False(vm.HasError, vm.ErrorMessage);
            await Idle(); Assert.True(button.IsEnabled);
            vm.SignalCurve = vm.SignalCurves[1]; await Idle(); Assert.False(button.IsEnabled);
            vm.SelectedSignalPeak = vm.SignalPeaks[0]; await Idle(); Assert.True(button.IsEnabled);
            vm.SelectedSignalChannel = 1; await Idle(); Assert.False(button.IsEnabled);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    private static Window PeakTestWindow(SignalAnalysisView view) => new()
    { Content = view, Width = 1000, Height = 760, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
}
