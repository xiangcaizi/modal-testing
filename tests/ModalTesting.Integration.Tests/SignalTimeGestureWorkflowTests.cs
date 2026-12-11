using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Core.Signals;
using OxyPlot;
using OxyPlot.Wpf;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData("off")][InlineData("cursor")][InlineData("layout")][InlineData("tab")]
    [InlineData("hide")][InlineData("unload")][InlineData("context")][InlineData("channel")]
    [InlineData("busy")][InlineData("zoom")][InlineData("resize")][InlineData("scroll")]
    public Task SignalTimeGestureCancelsWhenItsContextChanges(string change) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalAnalysisView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 760, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            var path = await files.Record(); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Assert.True(await vm.OpenSignalAsync(path), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            window.Show(); ((ComboBox)view.FindName("PlotLayoutSelector")).SelectedIndex = 2;
            vm.SelectSignalOnChart = true; await Idle();
            var plot = vm.SignalTimePlot!; var annotations = plot.Annotations.ToArray(); var result = vm.SignalResult;
            var start = vm.SignalStartSeconds; var end = vm.SignalEndSeconds;
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum");
            Assert.True(view.BeginTimeSelection(TimePosition(plot, .2)));
            Assert.Equal(annotations.Length + 1, plot.Annotations.Count);
            switch (change)
            {
                case "off": ((CheckBox)view.FindName("SelectRangeToggle")).IsChecked = false; vm.SelectSignalOnChart = true; break;
                case "cursor": ((ComboBox)view.FindName("CursorModeSelector")).SelectedIndex = 1; vm.SelectSignalOnChart = true; break;
                case "layout": var layout = (ComboBox)view.FindName("PlotLayoutSelector"); layout.SelectedIndex = 3; layout.SelectedIndex = 2; break;
                case "tab": var tabs = (TabControl)view.FindName("ResultTabs"); tabs.SelectedIndex = 1; tabs.SelectedIndex = 0; break;
                case "hide": view.Visibility = Visibility.Collapsed; view.Visibility = Visibility.Visible; break;
                case "unload": window.Content = null; await Idle(); window.Content = view; break;
                case "context": view.DataContext = null; view.DataContext = vm; break;
                case "channel": vm.SelectedSignalChannel = 1; break;
                case "zoom": plot.Axes[0].Zoom(.1, 1.8); break;
                case "resize": window.Width = 1100; break;
                case "scroll":
                    window.Height = 400; await Idle();
                    // Begin again after resizing, then cancel only through scrolling.
                    Assert.True(view.BeginTimeSelection(TimePosition(plot, .2)));
                    var contentScroll = (ScrollViewer)view.FindName("SignalContentScroll");
                    Assert.True(contentScroll.ScrollableHeight > 0); contentScroll.ScrollToEnd(); break;
                case "busy":
                    await File.WriteAllTextAsync(files.Path("cancel.frf"), "100 1 2\n200 3 4");
                    await vm.ImportAsync(files.Path("cancel.frf"), _ => { Assert.True(vm.IsBusy); return null; });
                    break;
            }
            await Idle();
            var finished = view.FinishTimeSelection(TimePosition(vm.SignalTimePlot!, 1.5));
            Assert.Equal(start, vm.SignalStartSeconds); Assert.Equal(end, vm.SignalEndSeconds);
            Assert.False(finished); Assert.Equal(annotations, plot.Annotations);
            if (change == "channel") { Assert.Null(vm.SignalResult); await vm.AnalyzeSignalAsync(); }
            else
            {
                Assert.Same(result, vm.SignalResult);
                await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum");
                Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            }
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            Assert.Equal(start, vm.SignalStartSeconds); Assert.Equal(end, vm.SignalEndSeconds);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Theory][InlineData(760, 600)][InlineData(1200, 820)]
    public Task SignalTimeGesturePlotsStayReadableAcrossLayouts(int width, int height) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = vm };
        var window = new Window { Content = view, Width = width, Height = height, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            Assert.True(await vm.OpenSignalAsync(await files.Record()), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            window.Show(); await Idle(); var result = vm.SignalResult;
            var layout = (ComboBox)view.FindName("PlotLayoutSelector"); var scroll = (ScrollViewer)view.FindName("SignalContentScroll");
            foreach (var mode in new[] { 1, 2, 3, 0 })
            {
                layout.SelectedIndex = mode; await Idle();
                foreach (var name in new[] { "TimePlot", "FrequencyPlot" })
                {
                    var plot = (PlotView)view.FindName(name); if (!plot.IsVisible) continue;
                    Assert.True(plot.ActualHeight >= 228, name + " was compressed");
                    Assert.True(plot.Model.PlotArea.Height >= 100, name + " drawing area was compressed");
                    plot.BringIntoView(); await Idle();
                    var bounds = plot.TransformToAncestor(scroll).TransformBounds(new Rect(new Point(), plot.RenderSize));
                    Assert.True(bounds.Bottom > 0 && bounds.Top < scroll.ActualHeight, name + " is unreachable");
                }
                Assert.Same(result, vm.SignalResult);
            }
            var compute = SortChildren(view).OfType<Button>().Single(b => b.Command == vm.AnalyzeSignalCommand);
            var buttonBounds = compute.TransformToAncestor(window).TransformBounds(new Rect(new Point(), compute.RenderSize));
            Assert.True(compute.IsEnabled && buttonBounds.Top >= 0 && buttonBounds.Bottom <= window.ActualHeight);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    [Theory][InlineData(false, false)][InlineData(false, true)][InlineData(true, false)][InlineData(true, true)]
    public Task SignalTimeGestureCanRestartCommitAndIgnoreClick(bool shift, bool reverse) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalAnalysisView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 760, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            var path = await files.Record(); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Assert.True(await vm.OpenSignalAsync(path), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            window.Show(); ((ComboBox)view.FindName("PlotLayoutSelector")).SelectedIndex = 2;
            vm.SelectSignalOnChart = !shift; await Idle();
            var plot = vm.SignalTimePlot!;
            Assert.True(view.BeginTimeSelection(TimePosition(plot, .3), shift));
            ((ComboBox)view.FindName("CursorModeSelector")).SelectedIndex = 1;
            vm.SignalCursorMode = vm.SignalCursorModes[0]; vm.SelectSignalOnChart = !shift; await Idle();
            Assert.False(view.FinishTimeSelection(TimePosition(plot, 1.5)));
            var result = vm.SignalResult; Assert.NotNull(result);
            var annotations = plot.Annotations.ToArray();
            Assert.True(view.BeginTimeSelection(TimePosition(plot, .5), shift));
            Assert.True(view.FinishTimeSelection(TimePosition(plot, .5)));
            Assert.Same(result, vm.SignalResult); Assert.Equal(annotations, plot.Annotations);
            Assert.True(view.BeginTimeSelection(TimePosition(plot, reverse ? 1.5 : .25), shift));
            Assert.True(view.FinishTimeSelection(TimePosition(plot, reverse ? .25 : 1.5)));
            Assert.Null(vm.SignalResult); Assert.Equal(annotations, plot.Annotations);
            var actual = SignalSampleRange.FromSeconds(double.Parse(vm.SignalStartSeconds, System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(vm.SignalEndSeconds, System.Globalization.CultureInfo.InvariantCulture), 4096, 8192);
            Assert.Equal(SignalSampleRange.FromSeconds(.25, 1.5, 4096, 8192), actual);
            await vm.AnalyzeSignalAsync(); Assert.NotNull(vm.SignalResult);
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum");
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum");
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Equal(actual.Start, vm.SignalResult!.Options.StartSample); Assert.Equal(actual.Count, vm.SignalResult.Options.SampleCount);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    private static Point TimePosition(PlotModel plot, double seconds) =>
        new(plot.Axes[0].Transform(seconds), plot.PlotArea.Top + plot.PlotArea.Height / 2);
}
