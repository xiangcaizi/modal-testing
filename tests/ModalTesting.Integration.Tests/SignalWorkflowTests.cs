using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using OxyPlot.Wpf;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task SignalCalibrationControlsKeepPerChannelSettingsUnitsAndSavedResultsConsistent() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = await files.Record(); var original = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var model = new MainWindowViewModel(new NoHardware()); var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            Assert.True(await model.OpenSignalAsync(path));
            ((Expander)view.FindName("CalibrationExpander")).IsExpanded = true; Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            var types = (ComboBox)view.FindName("SensorTypeSelector"); var sensitivity = (TextBox)view.FindName("SensitivityValue");
            var units = (ComboBox)view.FindName("SensitivityUnitSelector"); var outputs = (ComboBox)view.FindName("OutputUnitSelector");
            var channels = (ComboBox)view.FindName("ChannelSelector");
            types.SelectedItem = model.SignalCalibration!.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force);
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.True(Validation.GetHasError(sensitivity)); Assert.True(model.SignalCalibration.HasErrors);
            sensitivity.Text = "10"; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(Validation.GetHasError(sensitivity)); Assert.Equal("mV/N", ((SignalSensitivityChoice)units.SelectedItem).Label);
            Assert.True(units.SelectedIndex >= 0); Assert.NotEqual("", units.SelectionBoxItem);
            Assert.True(outputs.SelectedIndex >= 0); Assert.NotEqual("", outputs.SelectionBoxItem);
            await model.AnalyzeSignalAsync(); Assert.False(model.HasError, model.ErrorMessage);
            Assert.Equal(100, model.SignalResult!.Spectrum[128].FftPeakAmplitude, 8); Assert.All(model.SignalStatistics, r => Assert.Equal("N", r.Unit));
            Assert.Contains("N", model.SignalTimePlot!.Axes.Single(a => a.Position == OxyPlot.Axes.AxisPosition.Left).Title);
            sensitivity.Text = "20"; await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Null(model.SignalResult); Assert.False(model.CanExportSignal);

            channels.SelectedIndex = 1; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal(SignalSensorKind.Voltage, ((SignalSensorChoice)types.SelectedItem).Kind);
            types.SelectedItem = model.SignalCalibration!.SensorTypes.Single(t => t.Kind == SignalSensorKind.Acceleration);
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            units.SelectedItem = model.SignalCalibration.SensitivityUnits.Single(u => u.Unit == SignalSensitivityUnit.VoltsPerG);
            outputs.SelectedItem = model.SignalCalibration.OutputUnits.Single(u => u.Unit == SignalOutputUnit.G);
            sensitivity.Text = ".1"; await Dispatcher.Yield(DispatcherPriority.DataBind);
            var compute = model.AnalyzeSignalAsync(); model.SignalCalibration.SensitivityText = "999"; await compute;
            Assert.Equal(.1, model.SignalCalibration.Snapshot().Sensitivity);
            Assert.Equal(6, model.SignalResult!.Spectrum[128].FftPeakAmplitude, 8); Assert.Equal(18, model.SignalResult.Spectrum.Sum(p => p.PowerDensity), 8);
            model.SignalCurve = model.SignalCurves[2]; Assert.Contains("g²/Hz", model.SignalSpectrumPlot!.Axes.Single(a => a.Position == OxyPlot.Axes.AxisPosition.Left).Title);
            var options = model.SignalResult.Options;
            var recipe = files.Path("calibrated.json"); var spectrum = files.Path("calibrated.csv"); var time = files.Path("time.csv");
            await model.SaveSignalOutputAsync(recipe, "recipe"); await model.SaveSignalOutputAsync(spectrum, "spectrum"); await model.SaveSignalOutputAsync(time, "time");
            Assert.Contains("fft_first_segment_peak_g,power_spectrum_g2,power_density_g2_per_Hz", await File.ReadAllTextAsync(spectrum));
            Assert.Contains("\"0.10000000000000001\",\"V/g\"", await File.ReadAllTextAsync(spectrum));
            var timeRow = File.ReadLines(time).Skip(1).First().Split(',').Select(s => s.Trim('"')).ToArray();
            Assert.Equal(double.Parse(timeRow[6], System.Globalization.CultureInfo.InvariantCulture) * 10, double.Parse(timeRow[7], System.Globalization.CultureInfo.InvariantCulture), 10);
            Assert.Equal("g", timeRow[8]);

            channels.SelectedIndex = 0; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal("20", sensitivity.Text); Assert.Equal("N", ((SignalOutputChoice)outputs.SelectedItem).Label);
            await model.OpenSignalRecipeAsync(recipe); await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.False(model.HasError, model.ErrorMessage);
            Assert.Equal(1, channels.SelectedIndex); Assert.Equal(SignalSensitivityUnit.VoltsPerG, ((SignalSensitivityChoice)units.SelectedItem).Unit);
            Assert.Equal(SignalOutputUnit.G, ((SignalOutputChoice)outputs.SelectedItem).Unit);
            Assert.True(units.SelectedIndex >= 0); Assert.NotEqual("", units.SelectionBoxItem);
            Assert.True(outputs.SelectedIndex >= 0); Assert.NotEqual("", outputs.SelectionBoxItem);
            await model.AnalyzeSignalAsync(); Assert.Equal(options, model.SignalResult!.Options);
            var after = SHA256.HashData(await File.ReadAllBytesAsync(path)); Assert.Equal(original, after);
            Assert.True(await model.OpenSignalAsync(path)); Assert.Equal(SignalSensorKind.Acceleration, model.SignalCalibration!.Snapshot().Kind);
            model.SelectedSignalChannel = 0; Assert.Equal(SignalSensorKind.Force, model.SignalCalibration!.Snapshot().Kind);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task LegacyVoltageRecipeClearsPreviousConversionAndInvalidSensitivityCannotExport() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = await files.Record(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            Assert.True(await model.OpenSignalAsync(path)); await model.AnalyzeSignalAsync();
            var recipe = files.Path("legacy.json"); await model.SaveSignalOutputAsync(recipe, "recipe");
            var json = JsonNode.Parse(await File.ReadAllTextAsync(recipe))!; json["version"] = 1; json["options"]!.AsObject().Remove("calibrations");
            await File.WriteAllTextAsync(recipe, json.ToJsonString());
            model.SignalCalibration!.SensorType = model.SignalCalibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Acceleration);
            foreach (var value in new[] { "", "0", "-1", "NaN", "Infinity", "1e-300" })
            {
                model.SignalCalibration.SensitivityText = value; await model.AnalyzeSignalAsync();
                Assert.True(model.HasError); Assert.Null(model.SignalResult); Assert.False(model.CanExportSignal);
            }
            await model.OpenSignalRecipeAsync(recipe); Assert.False(model.HasError, model.ErrorMessage);
            Assert.Equal(SignalCalibration.Voltage, model.SignalCalibration!.Snapshot());
            await model.AnalyzeSignalAsync(); Assert.Equal(1, model.SignalResult!.Spectrum[128].FftPeakAmplitude, 10);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task DemoRecordStopsSavesAndJoinsProjectWithoutCallingHardware() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new NoHardware(); var model = new MainWindowViewModel(provider) { VoltageRate = "4096", UseSignalDemo = true };
        var capture = new SignalCaptureView { DataContext = model }; Layout(capture);
        try
        {
            var task = model.StartSignalRecordingAsync(files.Path("capture.mtsignal"));
            Assert.True(model.IsBusy); Assert.True(model.StopSignalCommand.CanExecute(null)); Assert.False(model.CanStartSignalRecording);
            await Task.Delay(1500); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.NotNull(model.SignalLivePlot); Assert.Same(model.SignalLivePlot, ((PlotView)capture.FindName("LivePlot")).Model);
            model.StopSignalCommand.Execute(null); await task;
            Assert.False(model.HasError, model.ErrorMessage); Assert.False(model.IsBusy); Assert.True(model.IsDirty); Assert.Single(model.ProjectSignalRecords);
            Assert.Equal(10, model.SelectedTab); Assert.Single(model.SignalRecords); Assert.Equal(0, provider.OpenCalls);
            using var reader = await SignalFileReader.OpenAsync(model.SignalFilePath);
            Assert.True(reader.SampleCount >= 4096); Assert.Equal(SignalCompletion.Stopped, reader.Footer.Completion);
            Assert.Equal(SignalOrigin.Simulation, reader.Header.Origin);
            var another = new MainWindowViewModel(provider);
            try { Assert.True(await another.OpenSignalAsync(model.SignalFilePath)); await another.AnalyzeSignalAsync(); Assert.NotNull(another.SignalResult); }
            finally { another.DisposeSignals(); }
        }
        finally { model.StopSignalOperation(); model.DisposeSignals(); capture.DataContext = null; }
    });

    [Fact]
    public Task AnalysisBindingsExportsAndRecipeRoundtripPreserveTheOriginal() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = await files.Record(); var before = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var model = new MainWindowViewModel(new NoHardware()); var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            Assert.True(await model.OpenSignalAsync(path)); await Dispatcher.Yield(DispatcherPriority.DataBind);
            var channels = (ComboBox)view.FindName("ChannelSelector"); Assert.Equal(0, channels.SelectedIndex);
            channels.SelectedIndex = 1; model.SignalStartSeconds = ".25"; model.SignalEndSeconds = "1.75"; model.SignalSegmentLength = "1024";
            await model.AnalyzeSignalAsync(); Assert.False(model.HasError, model.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.DataBind); Layout(view);
            Assert.Equal(1, model.SignalResult!.Options.Channel); Assert.Equal(.6, model.SignalResult.Spectrum[32].FftPeakAmplitude, 10);
            Assert.Same(model.SignalTimePlot, ((PlotView)view.FindName("TimePlot")).Model);
            Assert.Same(model.SignalSpectrumPlot, ((PlotView)view.FindName("FrequencyPlot")).Model);
            var recipe = files.Path("analysis.json"); var spectrum = files.Path("spectrum.csv"); var time = files.Path("time.csv");
            await model.SaveSignalOutputAsync(recipe, "recipe"); await model.SaveSignalOutputAsync(spectrum, "spectrum"); await model.SaveSignalOutputAsync(time, "time");
            Assert.Contains("Simulation", await File.ReadAllTextAsync(spectrum)); Assert.Contains("Stopped", await File.ReadAllTextAsync(spectrum));
            Assert.Equal(6145, File.ReadLines(time).Count()); Assert.Contains("completion", File.ReadLines(time).First());
            var settings = model.SignalResult.Options;
            model.SelectedSignalChannel = 0; Assert.Null(model.SignalResult); Assert.False(model.CanExportSignal);
            await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Null(((PlotView)view.FindName("FrequencyPlot")).Model);
            await model.OpenSignalRecipeAsync(recipe); Assert.False(model.HasError, model.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Equal(1, channels.SelectedIndex);
            await model.AnalyzeSignalAsync(); Assert.Equal(settings, model.SignalResult!.Options);
            await model.SaveSignalOutputAsync(path, "time"); Assert.Contains("不能", model.ErrorMessage);
            Assert.Equal(before, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task InterruptedRecordRemainsClearlyLabelledInResultsAndExports() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = await files.Record(finish: false); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            Assert.True(await model.OpenSignalAsync(path)); Assert.Contains("中断", model.SignalIntegrity);
            await model.AnalyzeSignalAsync(); Assert.Equal(SignalCompletion.Interrupted, model.SignalResult!.Footer.Completion);
            var csv = files.Path("interrupted.csv"); await model.SaveSignalOutputAsync(csv, "spectrum");
            Assert.Contains("Interrupted", await File.ReadAllTextAsync(csv));
            var recipe = files.Path("interrupted.json"); await model.SaveSignalOutputAsync(recipe, "recipe");
            await model.OpenSignalRecipeAsync(recipe); Assert.False(model.HasError, model.ErrorMessage);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task BadFilesAndWrongRecipeIdentityKeepCurrentRecordingAndResults() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = await files.Record(); Assert.True(await model.OpenSignalAsync(path)); await model.AnalyzeSignalAsync(); var result = model.SignalResult!;
            var recipe = files.Path("analysis.json"); await model.SaveSignalOutputAsync(recipe, "recipe");
            await File.WriteAllTextAsync(recipe, (await File.ReadAllTextAsync(recipe)).Replace(result.Header.Id.ToString(), Guid.NewGuid().ToString()));
            await model.OpenSignalRecipeAsync(recipe); Assert.True(model.HasError); Assert.Same(result, model.SignalResult); Assert.Equal(path, model.SignalFilePath);
            var bad = files.Path("bad.mtsignal"); await File.WriteAllTextAsync(bad, "invalid");
            Assert.False(await model.OpenSignalAsync(bad)); Assert.Same(result, model.SignalResult); Assert.Equal(path, model.SignalFilePath);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task MissingHardwareDoesNotImplicitlyFallBackToSimulatedAcquisition() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new NoHardware(); var model = new MainWindowViewModel(provider);
        Assert.False(model.UseSignalDemo); Assert.False(model.CanStartSignalRecording);
        var path = files.Path("capture.mtsignal"); await model.StartSignalRecordingAsync(path);
        Assert.False(File.Exists(path)); Assert.Equal(0, provider.OpenCalls);
    });

    [Fact]
    public Task HardwareAdapterKeepsActualRateAndRecordsBeyondTheFiniteVoltageWorkflowCount() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new HardwareStub(); var model = new MainWindowViewModel(provider);
        try
        {
            await model.RefreshVoltageDevicesAsync(); Assert.True(model.CanStartSignalRecording);
            model.VoltageRate = "51200"; await model.StartSignalRecordingAsync(files.Path("hardware-stub.mtsignal"));
            Assert.False(model.HasError, model.ErrorMessage);
            using var reader = await SignalFileReader.OpenAsync(model.SignalFilePath);
            Assert.Equal(51200, reader.Header.RequestedRateHz); Assert.Equal(50000, reader.Header.ActualRateHz);
            Assert.Equal(SignalOrigin.Hardware, reader.Header.Origin); Assert.Equal(8192, reader.SampleCount);
            Assert.Equal(SignalCompletion.SourceEnded, reader.Footer.Completion); Assert.Equal(1, provider.Stream!.DisposeCount);
        }
        finally { model.DisposeSignals(); }
    });

    private sealed class HardwareStub : IVoltageDeviceProvider
    {
        private readonly VoltageDevice device = new("DevStub", "USB-4431", "STUB", false, ["DevStub/ai0", "DevStub/ai1"]);
        public StubStream? Stream;
        public IReadOnlyList<VoltageDevice> GetDevices() => [device];
        public IVoltageStream Open(VoltageCaptureSettings settings) => Stream = new(new(device, settings, 50000));
        public sealed class StubStream(VoltageStreamInfo info) : IVoltageStream
        {
            public VoltageStreamInfo Info { get; } = info;
            public int DisposeCount;
            public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
            {
                for (var i = 0; i < 8; i++) { token.ThrowIfCancellationRequested(); yield return new(i * 1024, Enumerable.Repeat(new RawVoltageSample(.1, -.2), 1024)); await Task.Yield(); }
            }
            public void Dispose() => DisposeCount++;
        }
    }

    private static void Layout(FrameworkElement view) { view.Measure(new Size(1000, 750)); view.Arrange(new Rect(0, 0, 1000, 750)); view.UpdateLayout(); }
    private sealed class NoHardware : IVoltageDeviceProvider
    {
        public int OpenCalls;
        public IReadOnlyList<VoltageDevice> GetDevices() => [];
        public IVoltageStream Open(VoltageCaptureSettings settings) { OpenCalls++; throw new IOException("Hardware unavailable"); }
    }
    private sealed class Files : IDisposable
    {
        private readonly string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "signal-workflow-" + Guid.NewGuid().ToString("N"));
        public string Path(string name) { Directory.CreateDirectory(directory); return System.IO.Path.Combine(directory, name); }
        public async Task<string> Record(bool finish = true)
        {
            var path = Path("record.mtsignal"); using var demo = new DemoSignalSource(4096, false, 8192);
            await using var writer = await SignalFileWriter.CreateAsync(path, demo.Header);
            await foreach (var block in demo.ReadAsync()) await writer.AppendAsync(block);
            if (finish) await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
            return path;
        }
        public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    private static async Task OnDispatcher(Func<Task> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await action(); completion.SetResult(); }
                catch (Exception e) { completion.SetException(e); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
            }));
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA); thread.IsBackground = true; thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
