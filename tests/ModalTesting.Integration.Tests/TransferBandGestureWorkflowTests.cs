using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Wpf;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(0, "editor")][InlineData(1, "editor")][InlineData(2, "editor")][InlineData(3, "editor")]
    [InlineData(0, "curve")][InlineData(1, "curve")][InlineData(2, "curve")][InlineData(3, "curve")]
    [InlineData(0, "busy")][InlineData(1, "busy")][InlineData(2, "busy")][InlineData(3, "busy")]
    [InlineData(0, "off")][InlineData(0, "tab")][InlineData(0, "hide")][InlineData(0, "unload")]
    [InlineData(0, "publish")]
    [InlineData(0, "zoom")][InlineData(1, "zoom")][InlineData(2, "zoom")][InlineData(3, "zoom")]
    [InlineData(0, "reset")][InlineData(1, "reset")][InlineData(2, "reset")][InlineData(3, "reset")]
    [InlineData(0, "resize")][InlineData(1, "resize")][InlineData(2, "resize")][InlineData(3, "resize")]
    public Task TransferBandGestureCannotSurviveContextChange(int chart, string change) => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware()); var spectrum = SignalTransferFixture.Spectrum();
        var editor = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options);
        editor.Publish([spectrum], 90, 150); editor.TabIndex = 2; editor.ChartTabIndex = chart; editor.SelectBand = true;
        var replacement = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options);
        replacement.Publish([spectrum], 95, 145); replacement.TabIndex = 2; replacement.ChartTabIndex = chart;
        var view = new SignalTransferView(editor); var window = TransferTestWindow(view);
        try
        {
            window.Show(); await TransferIdle(window);
            var plot = (PlotView)view.FindName(new[] { "TransferPlot", "CoherencePlot", "ForcePlot", "ResponsePlot" }[chart]);
            if (change == "reset") { editor.FocusBand(); await TransferIdle(window); }
            var original = plot.Model; var annotations = original.Annotations.ToArray();
            Assert.True(view.BeginBandSelection(plot, Position(original, 105)));
            Assert.Equal(annotations.Length + 1, original.Annotations.Count);
            switch (change)
            {
                case "editor": view.DataContext = replacement; break;
                case "curve": editor.Curve = 1; break;
                case "busy": editor.Busy = true; editor.Busy = false; break;
                case "off": editor.SelectBand = false; editor.SelectBand = true; break;
                case "tab": editor.ChartTabIndex = 1; editor.ChartTabIndex = 0; break;
                case "hide": view.Visibility = Visibility.Collapsed; view.Visibility = Visibility.Visible; break;
                case "unload": window.Content = null; await TransferIdle(window); window.Content = view; break;
                case "publish": editor.Publish([spectrum], 90, 150); break;
                case "zoom": original.Axes[0].Zoom(95, 135); original.InvalidatePlot(false); break;
                case "reset": editor.ResetFrequencyZoom(); break;
                case "resize": window.Width += 150; break;
            }
            await TransferIdle(window);
            // Cancelling must remove the temporary rectangle from the plot where the gesture began,
            // even when WPF has already replaced PlotView.Model. No system mouse input is used.
            var afterChange = original.Annotations.ToArray();
            var finished = view.FinishBandSelection(Position(plot.Model, 125));
            Assert.Equal("90", editor.MinimumHz); Assert.Equal("150", editor.MaximumHz);
            Assert.False(finished); Assert.Equal(annotations, afterChange);
            Assert.Equal("95", replacement.MinimumHz); Assert.Equal("145", replacement.MaximumHz);
            Assert.Same(spectrum, editor.SelectedResult); Assert.Same(spectrum, replacement.SelectedResult);
            view.DataContext = editor; await TransferIdle(window);
            Assert.DoesNotContain(original.Annotations.OfType<RectangleAnnotation>(), a => a.Tag is null);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)]
    public Task TransferBandGestureCanRestartAndCommitWithoutChangingH1(int chart) => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware()); var spectrum = SignalTransferFixture.Spectrum();
        var editor = new SignalTransferEditorModel(vm, spectrum.Source.Header, spectrum.Source.Options);
        foreach (var response in editor.Responses) response.Included = response.Index == spectrum.Source.ResponseChannel;
        editor.Publish([spectrum], 90, 150); editor.TabIndex = 2; editor.ChartTabIndex = chart; editor.SelectBand = true;
        var view = new SignalTransferView(editor); var window = TransferTestWindow(view);
        try
        {
            window.Show(); await TransferIdle(window);
            var plot = (PlotView)view.FindName(new[] { "TransferPlot", "CoherencePlot", "ForcePlot", "ResponsePlot" }[chart]);
            Assert.True(view.BeginBandSelection(plot, Position(plot.Model, 105)));
            editor.Busy = true; editor.Busy = false; await TransferIdle(window);
            Assert.True(view.BeginBandSelection(plot, Position(plot.Model, 130.1)));
            Assert.True(view.FinishBandSelection(Position(plot.Model, 100.1)));
            Assert.Equal("101", editor.MinimumHz); Assert.Equal("130", editor.MaximumHz);
            Assert.Same(spectrum, editor.SelectedResult);
            Assert.DoesNotContain(plot.Model.Annotations.OfType<RectangleAnnotation>(), a => a.Tag is null);
            var restored = SignalTransferEditorModel.RestoreDraft(vm, editor.CaptureDraft(spectrum.Source.Footer.SampleCount));
            Assert.Equal(editor.MinimumHz, restored.MinimumHz); Assert.Equal(editor.MaximumHz, restored.MaximumHz);
            Assert.Equal(editor.Inputs().Select(i => i.Spectrum.Fingerprint), restored.Inputs().Select(i => i.Spectrum.Fingerprint));
            // A click is not a drag and must not replace the accepted frequency band.
            Assert.True(view.BeginBandSelection(plot, Position(plot.Model, 110)));
            Assert.True(view.FinishBandSelection(Position(plot.Model, 110)));
            Assert.Equal("101", editor.MinimumHz); Assert.Equal("130", editor.MaximumHz);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });

    private static Point Position(PlotModel model, double frequency) =>
        new(model.Axes[0].Transform(frequency), model.PlotArea.Top + model.PlotArea.Height / 2);
}
