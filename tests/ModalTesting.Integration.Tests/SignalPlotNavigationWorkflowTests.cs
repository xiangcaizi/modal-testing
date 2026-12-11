using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Wpf;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("peak", 760)][InlineData("peak", 1200)]
    [InlineData("overload", 760)][InlineData("overload", 1200)]
    public Task SignalPlotNavigationRevealsTargetAfterReadingDetails(string target, int width) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalAnalysisView { DataContext = vm }; var window = PeakTestWindow(view);
        window.Width = width; window.Height = width == 760 ? 600 : 820;
        try
        {
            var raw = await RegionRecording(files); var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw));
            Assert.True(await vm.OpenSignalAsync(raw), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            var result = vm.SignalResult!;
            await vm.PinSignalTimeAsync(.2, 2); vm.PinSignalFrequency(256, 2);
            var timeB = vm.SignalTimeB; var frequencyB = vm.SignalFrequencyB;
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum"); Assert.False(vm.HasError, vm.ErrorMessage);
            window.Show(); await Idle();
            ((ComboBox)view.FindName("PlotLayoutSelector")).SelectedIndex = 1;
            ((Button)view.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            var scroll = (ScrollViewer)view.FindName("SignalContentScroll");
            scroll.ScrollToBottom(); await Idle(); Assert.True(scroll.VerticalOffset > 0);
            ((TabItem)view.FindName(target == "peak" ? "SignalPeaksTab" : "SignalQualityTab")).IsSelected = true; await Idle();
            if (target == "peak") vm.SelectedSignalPeak = vm.SignalPeaks.OrderBy(p => Math.Abs(p.FrequencyHz - 128)).First();
            var button = target == "peak" ? (Button)view.FindName("LocateSignalPeakButton")
                : SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "定位首个疑似削顶点"));
            Assert.True(button.IsEnabled); button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (target == "overload")
                for (var i = 0; vm.SignalTimeA is null && i < 200; i++) { await Task.Delay(10); await Idle(); }
            await Idle();
            var plot = (PlotView)view.FindName(target == "peak" ? "FrequencyPlot" : "TimePlot");
            Assert.True(plot.IsVisible);
            var presenter = SortChildren(scroll).OfType<ScrollContentPresenter>().First();
            var bounds = plot.TransformToAncestor(presenter).TransformBounds(new Rect(plot.RenderSize));
            Assert.True(bounds.Top >= -1 && bounds.Bottom <= presenter.ActualHeight + 1,
                $"{target}: plot {bounds.Top:G6}..{bounds.Bottom:G6}, visible height {presenter.ActualHeight:G6}");
            Assert.Equal(0, ((TabControl)view.FindName("ResultTabs")).SelectedIndex);
            Assert.Same(result, vm.SignalResult); Assert.Same(timeB, vm.SignalTimeB); Assert.Same(frequencyB, vm.SignalFrequencyB);
            Assert.Equal("0", vm.SignalStartSeconds); Assert.Equal("8", vm.SignalEndSeconds);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum"); Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Fact]
    public Task SignalOverloadNavigationResetsVerticalZoomToRevealSample() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            Assert.True(await vm.OpenSignalAsync(await RegionRecording(files)), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            var result = vm.SignalResult!; var plot = vm.SignalTimePlot!;
            plot.Axes[1].Zoom(100, 200); ((IPlotModel)plot).Update(true);
            await vm.LocateSignalOverloadAsync(); ((IPlotModel)plot).Update(true);
            Assert.Equal(result.Quality!.FirstOverloadSample, vm.SignalTimeA!.Sample);
            Assert.InRange(vm.SignalTimeA.Value, plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum);
            Assert.Same(result, vm.SignalResult);
        }
        finally { vm.DisposeSignals(); }
    });
}
