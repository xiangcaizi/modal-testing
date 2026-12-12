using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task SignalSpectrumViewportEmptyGuidanceFollowsRecordAndLayout() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 760, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            window.Show(); await Idle();
            var hint = (StackPanel)view.FindName("SignalPlotPlaceholder"); var title = (TextBlock)view.FindName("SignalPlotPlaceholderTitle");
            var layout = (ComboBox)view.FindName("PlotLayoutSelector");
            Assert.True(hint.IsVisible); Assert.Equal("先打开信号记录", title.Text);
            Assert.True(await vm.OpenSignalAsync(await files.Record())); layout.SelectedIndex = 2; await Idle(); Assert.False(hint.IsVisible);
            layout.SelectedIndex = 3; await Idle(); Assert.True(hint.IsVisible); Assert.Equal("尚未计算频谱", title.Text);
            await vm.AnalyzeSignalAsync(); await Idle(); Assert.False(hint.IsVisible);
            vm.SelectedSignalChannel = 1; await Idle(); Assert.True(hint.IsVisible); Assert.Equal("尚未计算频谱", title.Text);
            layout.SelectedIndex = 1; await Idle(); Assert.False(hint.IsVisible); // Do not cover the raw waveform in a combined layout.
            vm.NewProject(); await Idle(); Assert.True(hint.IsVisible); Assert.Equal("先打开信号记录", title.Text);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public Task SignalSpectrumViewportKeepsFrequencyAcrossActualSelectors(int initialKind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalAnalysisView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 760, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            var path = await files.Record(); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Assert.True(await vm.OpenSignalAsync(path), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            var result = vm.SignalResult!; var start = vm.SignalStartSeconds; var end = vm.SignalEndSeconds;
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum");
            window.Show(); await Idle();
            var selector = SortChildren(view).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "信号频谱显示类型");
            selector.SelectedIndex = initialKind; await Idle();
            var old = vm.SignalSpectrumPlot!; old.Axes[0].Zoom(110, 350); old.Axes[1].Zoom(123, 456);
            var time = vm.SignalTimePlot!; time.Axes[0].Zoom(.1, .4);
            await vm.PinSignalTimeAsync(.2, 1); vm.PinSignalFrequency(128, 1);
            for (var offset = 1; offset <= 3; offset++)
            {
                var kind = (initialKind + offset) % 3; selector.SelectedIndex = kind; await Idle();
                var plot = vm.SignalSpectrumPlot!; CheckFrequencyRange(plot, 110, 350);
                var minimumY = plot.Axes[1].ActualMinimum; var maximumY = plot.Axes[1].ActualMaximum;
                plot.Axes[1].Reset(); ((IPlotModel)plot).Update(true);
                Assert.Equal(minimumY, plot.Axes[1].ActualMinimum); Assert.Equal(maximumY, plot.Axes[1].ActualMaximum);
                var line = Assert.IsAssignableFrom<LineSeries>(Assert.Single(plot.Series));
                Assert.Equal(result.Spectrum.Select(b => b.FrequencyHz), line.Points.Select(p => p.X));
                Assert.Equal(result.Spectrum.Select(b => kind == 0 ? b.FftPeakAmplitude : kind == 1 ? b.PowerSpectrum : b.PowerDensity), line.Points.Select(p => p.Y));
                Assert.Contains(vm.SignalSpectrumUnit, plot.Axes[1].Title);
                Assert.Same(result, vm.SignalResult); Assert.Same(time, vm.SignalTimePlot); CheckFrequencyRange(time, .1, .4);
                Assert.NotNull(vm.SignalTimeA); Assert.Equal(128, vm.SignalFrequencyA!.FrequencyHz);
                var point = result.Spectrum[vm.SignalFrequencyA.Bin];
                Assert.Equal(kind == 0 ? point.FftPeakAmplitude : kind == 1 ? point.PowerSpectrum : point.PowerDensity, vm.SignalFrequencyA.Value);
            }
            old.Axes[0].Zoom(1, 2); CheckFrequencyRange(vm.SignalSpectrumPlot!, 110, 350);
            vm.SelectedTab = 1; vm.SelectedTab = 10; CheckFrequencyRange(vm.SignalSpectrumPlot!, 110, 350);
            Assert.Equal(start, vm.SignalStartSeconds); Assert.Equal(end, vm.SignalEndSeconds);
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum");
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            CheckFrequencyRange(vm.SignalSpectrumPlot!, 110, 350);
            vm.SignalCurve = vm.SignalCurves[(initialKind + 1) % 3]; CheckFrequencyRange(vm.SignalSpectrumPlot!, 110, 350);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Fact]
    public Task SignalSpectrumViewportResetsWithNewResultsAndHonorsPeakNavigation() => OnDispatcher(async () =>
    {
        using var files = new Files(); using var other = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            Assert.True(await vm.OpenSignalAsync(await files.Record()), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            vm.SelectedSignalPeak = vm.SignalPeaks.Single(p => p.FrequencyHz == 320);
            ((IPlotModel)vm.SignalSpectrumPlot!).Update(true);
            var low = vm.SignalSpectrumPlot.Axes[0].ActualMinimum; var high = vm.SignalSpectrumPlot.Axes[0].ActualMaximum;
            vm.SignalCurve = vm.SignalCurves[2]; CheckFrequencyRange(vm.SignalSpectrumPlot, low, high);
            vm.ResetSignalZoomCommand.Execute(null); vm.SignalCurve = vm.SignalCurves[0]; CheckAutomaticFrequency(vm.SignalSpectrumPlot!);
            vm.SignalSpectrumPlot!.Axes[0].Zoom(110, 350); await vm.AnalyzeSignalAsync(); CheckAutomaticFrequency(vm.SignalSpectrumPlot!);
            var old = vm.SignalSpectrumPlot!; old.Axes[0].Zoom(110, 350);
            vm.SelectedSignalChannel = 1; Assert.Null(vm.SignalSpectrumPlot); old.Axes[0].Zoom(5, 10);
            await vm.AnalyzeSignalAsync(); vm.SignalCurve = vm.SignalCurves[1]; CheckAutomaticFrequency(vm.SignalSpectrumPlot!);
            vm.SignalSpectrumPlot!.Axes[0].Zoom(10, 20);
            Assert.True(await vm.OpenSignalAsync(await other.Record()), vm.ErrorMessage); await vm.AnalyzeSignalAsync(); CheckAutomaticFrequency(vm.SignalSpectrumPlot!);
            vm.SignalSpectrumPlot!.Axes[0].Zoom(110, 350);
            await File.WriteAllTextAsync(files.Path("invalid.mtsignal"), "invalid");
            Assert.False(await vm.OpenSignalAsync(files.Path("invalid.mtsignal"))); CheckFrequencyRange(vm.SignalSpectrumPlot, 110, 350);
            vm.SignalCurve = vm.SignalCurves[2]; CheckFrequencyRange(vm.SignalSpectrumPlot!, 110, 350);
            vm.NewProject(); Assert.Null(vm.SignalSpectrumPlot); Assert.False(vm.ResetSignalZoomCommand.CanExecute(null));
        }
        finally { vm.DisposeSignals(); }
    });
}
