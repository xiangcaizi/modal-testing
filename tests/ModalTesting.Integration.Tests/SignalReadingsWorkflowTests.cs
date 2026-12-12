using System.IO;
using System.Security.Cryptography;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using OxyPlot.Annotations;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task FixedReadingsUseRawSamplesAndGridValuesAndClearWhenAnalysisChanges() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = await files.Record(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(path); await model.AnalyzeSignalAsync(); var result = model.SignalResult;
            model.SignalCursorMode = model.SignalCursorModes[1]; Assert.False(model.SelectSignalOnChart);
            await model.PinSignalTimeAsync(1d / 4096, 1); await model.PinSignalTimeAsync(2d / 4096, 2);
            Assert.Equal(1, model.SignalTimeA!.Sample); Assert.Equal(2, model.SignalTimeB!.Sample);
            Assert.Equal(.25 + Math.Sin(2 * Math.PI * 128 / 4096) + .4 * Math.Sin(2 * Math.PI * 320 / 4096), model.SignalTimeA.Volts, 11);
            Assert.Contains("Δt", model.SignalTimeReadout); Assert.Equal(2, model.SignalTimePlot!.Annotations.OfType<LineAnnotation>().Count());
            await model.RefreshSignalViewportAsync(0, .01, 800); Assert.Same(result, model.SignalResult); Assert.NotNull(model.SignalTimeA);
            model.PinSignalFrequency(127.7, 1); model.PinSignalFrequency(320, 2); Assert.Equal(128, model.SignalFrequencyA!.FrequencyHz);
            Assert.Equal(.4, model.SignalFrequencyB!.Value, 10); Assert.Contains("Δf = 192", model.SignalFrequencyReadout);
            Assert.Equal(2, model.SignalSpectrumPlot!.Annotations.OfType<LineAnnotation>().Count());
            model.SignalCurve = model.SignalCurves[2]; Assert.Equal(128, model.SignalFrequencyA!.FrequencyHz);
            Assert.Equal(1d / 3, model.SignalFrequencyA.Value, 10); Assert.NotNull(model.SignalTimeA); Assert.Same(result, model.SignalResult);
            model.SelectSignalOnChart = true; Assert.Equal(0, model.SignalCursorMode.Slot);
            var calibration = model.SignalCalibration!; calibration.SensorType = calibration.SensorTypes.Single(s => s.Kind == SignalSensorKind.Force); calibration.SensitivityText = "10";
            Assert.Null(model.SignalResult); Assert.Null(model.SignalTimeA); Assert.Null(model.SignalFrequencyB); Assert.Empty(model.SignalPeaks);
            await model.AnalyzeSignalAsync(); await model.PinSignalTimeAsync(0, 1); Assert.Equal(25, model.SignalTimeA!.Value, 10); Assert.Equal(.25, model.SignalTimeA.Volts);
            Assert.Contains("N", model.SignalTimeReadout);
            model.SignalStartSeconds = "0.25"; Assert.Null(model.SignalTimeA); Assert.Empty(model.SignalPeaks);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task PeakTableBindingLocatesFrequencyAndInvalidBoundsDoNotChangeComputedData() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(await files.Record()); await model.AnalyzeSignalAsync(); var result = model.SignalResult;
            ((TabItem)view.FindName("SignalPeaksTab")).IsSelected = true; Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            var table = (DataGrid)view.FindName("SignalPeakTable"); Assert.Equal(2, table.Items.Count); table.SelectedIndex = 1;
            await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Equal(320, model.SignalFrequencyA!.FrequencyHz);
            ((TextBox)view.FindName("PeakStartInput")).Text = "200"; ((TextBox)view.FindName("PeakEndInput")).Text = "400";
            await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Equal(320, Assert.Single(model.SignalPeaks).FrequencyHz);
            model.SignalPeakEnd = "bad"; Assert.NotEmpty(model.SignalPeakError); Assert.Empty(model.SignalPeaks); Assert.Same(result, model.SignalResult);
            model.SignalPeakEnd = "400"; Assert.Single(model.SignalPeaks);
            model.SignalTimeInput = "NaN"; await model.PinSignalInputAsync(true, 1); Assert.NotEmpty(model.SignalReadingError); Assert.Null(model.SignalTimeA);
            model.SignalFrequencyInput = "2049"; await model.PinSignalInputAsync(false, 2); Assert.NotEmpty(model.SignalReadingError); Assert.Null(model.SignalFrequencyB);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task OverloadLocationAndCsvUseOriginalVoltageAndDoNotModifySignalOrSelection() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = files.Path("overload.mtsignal");
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Test", "TEST", 4096, 4096,
            [new("First", "test/0", "V", "DC", 10, 0), new("Second", "test/1", "V", "DC", 10, 0)]);
        await using (var writer = await SignalFileWriter.CreateAsync(path, header))
        {
            for (var offset = 0; offset < 8192; offset += 4096)
                await writer.AppendAsync(new RawVoltageBlock(offset, Enumerable.Range(offset, 4096).Select(i => new RawVoltageSample(i == 501 ? 10 : .1, .2))));
            await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        }
        var bytes = SHA256.HashData(await File.ReadAllBytesAsync(path)); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(path); await model.AnalyzeSignalAsync(); var result = model.SignalResult;
            Assert.Contains("疑似削顶", model.SignalQualitySummary); Assert.True(model.CanLocateSignalOverload);
            await model.LocateSignalOverloadAsync(); Assert.Equal(501, model.SignalTimeA!.Sample); Assert.Equal(10, model.SignalTimeA.Volts);
            Assert.Same(result, model.SignalResult); Assert.Equal("0", model.SignalStartSeconds); Assert.Equal("2", model.SignalEndSeconds);
            var output = files.Path("quality.csv"); await model.SaveSignalOutputAsync(output, "spectrum");
            var csv = await File.ReadAllTextAsync(output); Assert.Contains("\"quality_raw_voltage\",\"at_or_above_range_count\",\"1\"", csv);
            Assert.Contains("\"first_at_or_above_range_sample\",\"501\"", csv);
            Assert.Equal(bytes, SHA256.HashData(await File.ReadAllBytesAsync(path)));
            model.SelectedSignalChannel = 1; await model.AnalyzeSignalAsync(); Assert.Contains("所有样本相同", model.SignalQualitySummary); Assert.False(model.CanLocateSignalOverload);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task PendingReadoutCannotWriteBackAfterSwitchingFiles() => OnDispatcher(async () =>
    {
        using var files = new Files(); using var others = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); await model.AnalyzeSignalAsync();
            var pending = model.PinSignalTimeAsync(.5, 1); var other = await others.Record(); await model.OpenSignalAsync(other); await pending;
            Assert.Equal(other, model.SignalFilePath); Assert.Null(model.SignalResult); Assert.Null(model.SignalTimeA);
            await model.AnalyzeSignalAsync(); var a = model.PinSignalTimeAsync(.1, 1); var b = model.PinSignalTimeAsync(.2, 1); await Task.WhenAll(a, b);
            Assert.Equal(819, model.SignalTimeA!.Sample); // nearest actual sample, not plotted envelope interpolation
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SecondInstanceKeepsSessionEditsWithoutOverwritingFirstWorkspaceAndLeaseCanBeReacquired() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = await files.Record(); var workspace = files.Path("workspace.json");
        var first = new MainWindowViewModel(new NoHardware()); var second = new MainWindowViewModel(new NoHardware());
        try
        {
            await first.InitializeSignalWorkspaceAsync(workspace); await first.OpenSignalAsync(path); first.SelectedSignalNote = "first"; Assert.True(await first.FlushSignalWorkspaceAsync());
            await second.InitializeSignalWorkspaceAsync(workspace); Assert.True(second.IsSignalWorkspaceReadOnly); Assert.Equal("first", second.SelectedSignalNote);
            second.SelectedSignalNote = "second"; second.SignalSegmentLength = "512"; await second.FlushSignalWorkspaceAsync();
            Assert.Contains("仅在本次会话", second.SignalWorkspaceStatus); Assert.Equal("first", (await new SignalWorkspaceStore(workspace).ReadAsync()).Records[0].Note);
            await second.SaveSignalOutputAsync(files.Path("second-recipe.json"), "recipe"); Assert.True(File.Exists(files.Path("second-recipe.json")));
            first.SelectedSignalNote = "first updated"; Assert.True(await first.FlushSignalWorkspaceAsync());
        }
        finally { await first.FlushSignalWorkspaceAsync(); first.DisposeSignals(); second.DisposeSignals(); }
        var third = new MainWindowViewModel(new NoHardware());
        try { await third.InitializeSignalWorkspaceAsync(workspace); Assert.False(third.IsSignalWorkspaceReadOnly); Assert.Equal("first updated", third.SelectedSignalNote); }
        finally { await third.FlushSignalWorkspaceAsync(); third.DisposeSignals(); }
    });
}
