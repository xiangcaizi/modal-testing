using System.Globalization;
using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task DraftErrorsAndPreviewUpdateBeforeComputeAndSelectionMatchesActualSamples() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(await files.Record()); await Dispatcher.Yield(DispatcherPriority.DataBind);
            var end = (TextBox)view.FindName("SignalEndInput"); var length = (TextBox)view.FindName("SignalLengthInput");
            end.Text = "bad"; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.NotEmpty(model.SignalEndError); Assert.False(model.CanAnalyzeSignal); Assert.False(((Button)view.FindName("ComputeSignal")).IsEnabled);
            end.Text = "1.5"; length.Text = "1234"; await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.NotEmpty(model.SignalLengthError);
            length.Text = "1024"; await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.True(model.CanAnalyzeSignal);
            model.SelectSignalRange(1.5, .25001); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal(.25, double.Parse(model.SignalStartSeconds, CultureInfo.InvariantCulture)); Assert.Contains("Δf = 4", model.SignalParameterPreview);
            Assert.Contains("9 段平均", model.SignalParameterPreview); Assert.Single(model.SignalTimePlot!.Annotations);
            await model.AnalyzeSignalAsync(); Assert.False(model.HasError, model.ErrorMessage);
            Assert.Equal(1024, model.SignalResult!.Options.StartSample); Assert.Equal(5120, model.SignalResult.Options.SampleCount); Assert.Equal(9, model.SignalResult.AverageCount);
            model.SelectSignalRange(.1, .11); Assert.Null(model.SignalResult); Assert.NotEmpty(model.SignalLengthError); Assert.False(model.CanExportSignal);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });
    [Fact]
    public Task ViewportReloadReturnsExactSamplesAndKeepsAnalysisIndependentOfZoom() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); await model.AnalyzeSignalAsync(); var result = model.SignalResult;
            await model.RefreshSignalViewportAsync(.5, .51, 500);
            Assert.Same(result, model.SignalResult); Assert.True(model.CanExportSignal); Assert.Contains("原始样本", model.SignalWaveformDetail);
            var line = Assert.IsAssignableFrom<LineSeries>(Assert.Single(model.SignalTimePlot!.Series)); Assert.InRange(line.Points.Count, 41, 45);
            Assert.False(line.CanTrackerInterpolatePoints);
            foreach (var point in line.Points) Assert.Equal(.25 + Math.Sin(2 * Math.PI * 128 * point.X) + .4 * Math.Sin(2 * Math.PI * 320 * point.X), point.Y, 9);
            model.UseVisibleSignalRangeCommand.Execute(null);
            Assert.Null(model.SignalResult); Assert.Equal(Math.Round(.5 * 4096) / 4096, double.Parse(model.SignalStartSeconds, CultureInfo.InvariantCulture));
        }
        finally { model.DisposeSignals(); }
    });
    [Fact]
    public Task RapidViewportChangesAndRecordReopenDiscardStaleWork() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = await files.Record(); await model.OpenSignalAsync(path);
            var first = model.RefreshSignalViewportAsync(0, 2, 200); var last = model.RefreshSignalViewportAsync(1.7, 1.71, 400);
            await Task.WhenAll(first, last); Assert.Contains("1.7", model.SignalVisibleRange);
            Assert.All(model.SignalTimePlot!.Series.Cast<LineSeries>().SelectMany(s => s.Points), p => Assert.InRange(p.X, 1.699, 1.711));
            var pending = model.RefreshSignalViewportAsync(.2, .3, 400); await model.OpenSignalAsync(path); var plot = model.SignalTimePlot;
            await pending; Assert.Same(plot, model.SignalTimePlot); Assert.Contains("可见 0—2", model.SignalVisibleRange);
        }
        finally { model.DisposeSignals(); }
    });
    [Fact]
    public Task AxisZoomAutomaticallyLoadsDetailWithoutChangingTheSelectedRange() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(await files.Record()); await Dispatcher.Yield(DispatcherPriority.DataBind); Layout(view);
            var axis = model.SignalTimePlot!.Axes.Single(a => a.Position == AxisPosition.Bottom);
            axis.Zoom(.5, .51); model.SignalTimePlot.InvalidatePlot(false); Layout(view);
            for (var i = 0; i < 40 && !model.SignalWaveformDetail.Contains("原始样本/通道"); i++) { await Task.Delay(25); Layout(view); }
            Assert.Contains("原始样本/通道", model.SignalWaveformDetail); Assert.Equal("0", model.SignalStartSeconds); Assert.Equal("2", model.SignalEndSeconds);
            Assert.InRange(axis.ActualMinimum, .4999, .5001); Assert.InRange(axis.ActualMaximum, .5099, .5101);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });
    [Fact]
    public Task CancelledComputePreservesPriorResultAndRestoresCommands() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); await model.AnalyzeSignalAsync(); var previous = model.SignalResult;
            var compute = model.AnalyzeSignalAsync(); Assert.True(model.IsSignalProcessing); model.StopSignalOperation();
            Assert.True(model.SignalCancelRequested); Assert.Contains("正在取消", model.SignalProgressText); Assert.False(model.CanCancelSignalProcessing);
            await compute; Assert.Same(previous, model.SignalResult); Assert.False(model.IsSignalProcessing); Assert.False(model.IsBusy); Assert.True(model.CanAnalyzeSignal);
            Assert.Contains("取消", model.StatusText);
        }
        finally { model.DisposeSignals(); }
    });
    [Fact]
    public Task VisibleRangeSelectionUsesTheLatestAxisBeforeTheDebouncedRead() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(await files.Record()); await Dispatcher.Yield(DispatcherPriority.DataBind); Layout(view);
            var axis = model.SignalTimePlot!.Axes.Single(a => a.Position == AxisPosition.Bottom); axis.Zoom(.75, 1.25);
            model.UseVisibleSignalRangeCommand.Execute(null);
            Assert.Equal(.75, double.Parse(model.SignalStartSeconds, CultureInfo.InvariantCulture));
            Assert.Equal(1.25, double.Parse(model.SignalEndSeconds, CultureInfo.InvariantCulture));
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });
    [Fact]
    public Task CalibratedDetailUsesTheComputedUnitAndNeitherRewritesSamplesNorChangesTheSpectrum() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); model.SelectedSignalChannel = 1;
            model.SignalCalibration!.SensorType = model.SignalCalibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Acceleration);
            model.SignalCalibration.SensitivityText = "100"; model.SignalCalibration.OutputUnit = SignalOutputUnit.G;
            await model.AnalyzeSignalAsync(); var result = model.SignalResult;
            await model.RefreshSignalViewportAsync(1, 1.01, 500);
            Assert.Same(result, model.SignalResult); Assert.Contains("（g）", model.SignalWaveformDetail);
            var line = (LineSeries)Assert.Single(model.SignalTimePlot!.Series);
            foreach (var point in line.Points) Assert.Equal(.6 * Math.Sin(2 * Math.PI * 128 * point.X + Math.PI / 4) * 10, point.Y, 9);
        }
        finally { model.DisposeSignals(); }
    });
}
