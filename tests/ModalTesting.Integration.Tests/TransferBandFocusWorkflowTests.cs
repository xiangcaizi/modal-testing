using System.IO;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;
using OxyPlot;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public Task TransferBandFocusKeepsCompactChartsReadable(bool busy) => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware()); var spectrum = SignalTransferFixture.Spectrum();
        var editor = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options);
        editor.Publish([spectrum], 90, 150); editor.TabIndex = 2; editor.Busy = busy;
        var view = new SignalTransferView(editor); var window = TransferTestWindow(view); window.Width = 730; window.Height = 350;
        try
        {
            window.Show(); await TransferIdle(window);
            foreach (var chart in new[] { "TransferPlot", "CoherencePlot", "ForcePlot", "ResponsePlot" }.Select((name, index) => (name, index)))
            {
                editor.ChartTabIndex = chart.index; await TransferIdle(window);
                var plot = (FrameworkElement)view.FindName(chart.name); plot.BringIntoView(); await TransferIdle(window);
                Assert.True(plot.ActualHeight >= 180, $"{chart.name} is compressed to {plot.ActualHeight:G6} DIP");
                Assert.True(TransferFocusPlots(editor)[chart.index].PlotArea.Height >= 80);
            }
            if (!busy)
            {
                editor.ChartTabIndex = 0; editor.SelectBand = true; await TransferIdle(window);
                var scroll = (ScrollViewer)view.FindName("FrequencyContentScroll"); scroll.ScrollToTop(); await TransferIdle(window);
                Assert.True(scroll.ScrollableHeight > 0);
                var plot = (OxyPlot.Wpf.PlotView)view.FindName("TransferPlot");
                Assert.True(view.BeginBandSelection(plot, Position(plot.Model, 105)));
                scroll.ScrollToBottom(); await TransferIdle(window);
                Assert.False(view.FinishBandSelection(Position(plot.Model, 125)));
                Assert.Equal("90", editor.MinimumHz); Assert.Equal("150", editor.MaximumHz);
            }
        }
        finally { editor.Busy = false; view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Theory]
    [InlineData("", "150")][InlineData("NaN", "150")][InlineData("90", "Infinity")]
    [InlineData("150", "90")][InlineData("90", "90")][InlineData("-10", "150")]
    [InlineData("90", "600")][InlineData("600", "700")]
    public Task TransferBandFocusRejectsInvalidRangesWithoutMovingPlots(string low, string high) => OnDispatcher(async () =>
    {
        var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var spectrum = SignalTransferFixture.Spectrum();
        var editor = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options);
        foreach (var response in editor.Responses) response.Included = response.Index == spectrum.Source.ResponseChannel;
        editor.Publish([spectrum], 90, 150); editor.TabIndex = 2;
        var view = new SignalTransferView(editor); var window = TransferTestWindow(view);
        try
        {
            window.Show(); await TransferIdle(window);
            editor.FocusBand(); var before = TransferFocusRanges(editor);
            editor.MinimumHz = low; editor.MaximumHz = high; await TransferIdle(window);
            editor.FocusBand();
            Assert.Equal(before, TransferFocusRanges(editor));
            var button = SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "定位"));
            Assert.False(button.IsEnabled, "Invalid viewing range still enables the focus button.");
            Assert.NotEmpty(editor.BandError); Assert.Equal(low, editor.MinimumHz); Assert.Equal(high, editor.MaximumHz);
            Assert.Same(spectrum, editor.SelectedResult);
            var restored = SignalTransferEditorModel.RestoreDraft(vm, editor.CaptureDraft(spectrum.Source.Footer.SampleCount));
            Assert.Equal(low, restored.MinimumHz); Assert.Equal(high, restored.MaximumHz);
            CheckFrequencyRange(restored.H1Plot!, 90, 150);
            editor.MinimumHz = "100"; editor.MaximumHz = "130"; await TransferIdle(window);
            Assert.True(button.IsEnabled); button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (var plot in TransferFocusPlots(editor)) CheckFrequencyRange(plot, 100, 130);
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Theory][InlineData(false)][InlineData(true)]
    public Task TransferBandFocusWorksForSavedAndBusyViewsWithoutChangingExport(bool saved) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalTransferView(); var window = TransferTestWindow(view);
        try
        {
            Assert.True(await vm.OpenSignalAsync(await TransferRecord(files)), vm.ErrorMessage); TransferOptions(vm);
            var editor = vm.CreateSignalTransferEditor(); await vm.ComputeSignalTransferAsync(editor);
            editor.MinimumHz = "90"; editor.MaximumHz = "150";
            Assert.True(vm.AddSignalTransferMeasurements(editor), editor.Message);
            vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            if (saved) editor = vm.CreateSavedTransferEditor();
            editor.TabIndex = 2; view.DataContext = editor; window.Show(); await TransferIdle(window);
            var button = SortChildren(view).OfType<Button>().Single(b => Equals(b.Content, "定位"));
            var results = editor.Results; var input = editor.CaptureDraft(editor.SelectedResult!.Source.Footer.SampleCount).Settings;
            editor.Busy = true; await TransferIdle(window); Assert.True(button.IsEnabled);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (var plot in TransferFocusPlots(editor)) CheckFrequencyRange(plot, 90, 150);
            editor.Busy = false; Assert.Same(results, editor.Results);
            Assert.Equal(input.MinimumHz, editor.MinimumHz); Assert.Equal(input.MaximumHz, editor.MaximumHz);
            if (!saved)
            {
                // A spectral gap prevents archiving, but remains legitimate data to inspect.
                editor.MinimumHz = "0"; editor.MaximumHz = "512"; await TransferIdle(window);
                Assert.NotEmpty(editor.BandError); Assert.True(button.IsEnabled);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                foreach (var plot in TransferFocusPlots(editor)) CheckFrequencyRange(plot, 0, 512);
                editor.MinimumHz = "90"; editor.MaximumHz = "150";
            }
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    private static PlotModel[] TransferFocusPlots(SignalTransferEditorModel editor) =>
        [editor.H1Plot!, editor.CoherencePlot!, editor.ForceSpectrumPlot!, editor.ResponseSpectrumPlot!];
    private static (double, double, double, double)[] TransferFocusRanges(SignalTransferEditorModel editor) => TransferFocusPlots(editor).Select(p =>
    {
        ((IPlotModel)p).Update(true); return (p.Axes[0].ActualMinimum, p.Axes[0].ActualMaximum, p.Axes[1].ActualMinimum, p.Axes[1].ActualMaximum);
    }).ToArray();
}
