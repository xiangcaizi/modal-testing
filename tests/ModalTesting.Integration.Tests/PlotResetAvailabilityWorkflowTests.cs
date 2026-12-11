using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using ModalTesting.Desktop;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public Task LegacyPlotsRemainReachableInCompactMainWindow(bool busy) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm) { Width = 760, Height = 600, Left = -10000, Top = -10000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
            vm.SelectedFrequencySourceKind = FrequencySourceKind.LegacyImpacts; vm.SelectedTab = 4;
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
            if (!busy) Check();
            else
            {
                await File.WriteAllTextAsync(files.Path("cancel.frf"), "100 1 2\n200 3 4");
                await vm.ImportAsync(files.Path("cancel.frf"), _ => { Assert.True(vm.IsBusy); Check(); return null; });
            }
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.NewProject(); window.DataContext = null; vm.DisposeSignals(); window.Close(); }
        void Check()
        {
            Drain(); var view = SortChildren(window).OfType<SpectraView>().Single(v => v.IsVisible);
            foreach (var name in new[] { "H1View", "CoherenceView" })
            {
                var plot = (FrameworkElement)view.FindName(name); plot.BringIntoView(); Drain();
                var visible = plot.TransformToAncestor(window).TransformBounds(new Rect(new Point(), plot.RenderSize));
                visible.Intersect(new Rect(new Point(), window.RenderSize));
                for (var parent = VisualTreeHelper.GetParent(plot); parent is not null; parent = VisualTreeHelper.GetParent(parent))
                    if (parent is ScrollViewer scroll)
                        visible.Intersect(scroll.TransformToAncestor(window).TransformBounds(new Rect(new Point(), scroll.RenderSize)));
                Assert.True(visible.Height >= 150, $"{name} has only {visible.Height:G6} visible pixels");
            }
            var reset = SortChildren(view).OfType<Button>().Single(b => ReferenceEquals(b.Command, vm.ResetSpectralZoomCommand));
            reset.BringIntoView(); Drain(); Assert.True(reset.IsEnabled);
            var tabs = (TabControl)view.FindName("SpectralTabs"); tabs.SelectedIndex = 1; Drain();
            var table = (DataGrid)view.FindName("SpectralTable");
            Assert.InRange(table.ActualHeight, 150, 560);
            Assert.InRange(((ScrollViewer)view.FindName("SpectraContentScroll")).ScrollableHeight, 0, 560);
        }
        void Drain() { Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); window.UpdateLayout(); }
    });

    [Theory][InlineData("signal")][InlineData("raw-signal")][InlineData("imported")][InlineData("legacy")]
    public Task PlotResetRemainsAvailableDuringPendingWorkWithoutChangingResults(string kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        FrameworkElement? view = null; Window? window = null; string? recording = null; byte[]? hash = null;
        try
        {
            if (kind is "signal" or "raw-signal")
            {
                recording = await files.Record(); hash = SHA256.HashData(await File.ReadAllBytesAsync(recording));
                Assert.True(await vm.OpenSignalAsync(recording), vm.ErrorMessage);
                if (kind == "signal") await vm.AnalyzeSignalAsync();
                view = new SignalAnalysisView { DataContext = vm };
                ((ComboBox)view.FindName("PlotLayoutSelector")).SelectedIndex = 1;
            }
            else
            {
                if (kind == "imported")
                {
                    await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(0));
                    Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
                    vm.SelectedFrequencySourceKind = FrequencySourceKind.ImportedFrf;
                }
                else
                {
                    await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
                    Assert.NotNull(vm.Spectra); vm.SelectedFrequencySourceKind = FrequencySourceKind.LegacyImpacts;
                }
                vm.SelectedTab = 4; view = new FrequencyWorkspaceView { DataContext = vm };
            }
            window = new Window { Content = view, Width = 1200, Height = 820, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
            window.Show(); await Idle();
            var command = kind == "imported" ? vm.ResetZoomCommand : kind == "legacy" ? vm.ResetSpectralZoomCommand : vm.ResetSignalZoomCommand;
            var reset = SortChildren(view).OfType<Button>().Single(b => ReferenceEquals(b.Command, command));
            Assert.True(reset.IsEnabled); command.Execute(null); await Idle();
            var plots = kind == "imported" ? new[] { vm.Plot! } : kind == "legacy" ? new[] { vm.H1Plot!, vm.CoherencePlot! }
                : new[] { vm.SignalTimePlot, vm.SignalSpectrumPlot }.OfType<PlotModel>().ToArray();
            var ranges = plots.Select(Range).ToArray();
            var signalResult = vm.SignalResult; var data = vm.Data; var spectra = vm.Spectra;
            var inputs = Inputs();
            if (kind != "raw-signal") await Export("before.csv");
            await File.WriteAllTextAsync(files.Path("cancel.frf"), "100 1 2\n200 3 4");
            var checkedBusy = false;
            await vm.ImportAsync(files.Path("cancel.frf"), _ =>
            {
                Drain(); Assert.True(vm.IsBusy);
                Assert.False(vm.CanImport); Assert.False(vm.AnalyzeSignalCommand.CanExecute(null)); Assert.False(vm.ApplyRangeCommand.CanExecute(null));
                foreach (var (plot, i) in plots.Select((p, i) => (p, i)))
                {
                    var (low, high, _, _) = ranges[i]; var width = high - low;
                    plot.Axes[0].Zoom(low + width * .2, high - width * .2); plot.Axes[1].Zoom(-13, 47);
                }
                Drain(); Assert.True(reset.IsEnabled, "Viewing reset is disabled during pending work.");
                reset.Command.Execute(null); Drain();
                Assert.Equal(ranges, plots.Select(Range)); Assert.Equal(inputs, Inputs());
                Assert.Same(signalResult, vm.SignalResult); Assert.Same(data, vm.Data); Assert.Same(spectra, vm.Spectra);
                checkedBusy = true; return null;
            });
            Assert.True(checkedBusy); Assert.False(vm.IsBusy); await Idle();
            Assert.Equal(inputs, Inputs());
            if (kind != "raw-signal")
            {
                await Export("after.csv");
                Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            }
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            if (kind != "raw-signal")
            {
                await Export("reopened.csv");
                Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("reopened.csv")));
            }
            if (recording is not null) Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(recording)));
            vm.NewProject(); await Idle();
            Assert.False(vm.ResetSignalZoomCommand.CanExecute(null)); Assert.False(vm.ResetZoomCommand.CanExecute(null)); Assert.False(vm.ResetSpectralZoomCommand.CanExecute(null));
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { if (view is not null) view.DataContext = null; window?.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window?.UpdateLayout(); }
        void Drain() { Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); window!.UpdateLayout(); }
        object Inputs() => (vm.SignalStartSeconds, vm.SignalEndSeconds, vm.SignalSegmentLength, vm.SelectedSignalChannel,
            vm.StartFrequency, vm.EndFrequency, vm.SelectedSpectralWindow, vm.RemovePreTriggerMean);
        async Task Export(string name)
        {
            if (kind == "signal") { await vm.SaveSignalOutputAsync(files.Path(name), "spectrum"); Assert.False(vm.HasError, vm.ErrorMessage); }
            else
            {
                vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == (kind == "imported" ? ExportSource.ImportedFrf : ExportSource.ImpactH1));
                Assert.True(await vm.ExportResultsAsync(files.Path(name)), vm.ErrorMessage);
            }
        }
        static (double, double, double, double) Range(PlotModel plot)
        { ((IPlotModel)plot).Update(true); return (plot.Axes[0].ActualMinimum, plot.Axes[0].ActualMaximum, plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum); }
    });
}
