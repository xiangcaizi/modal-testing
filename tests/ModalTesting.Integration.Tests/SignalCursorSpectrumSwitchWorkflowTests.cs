using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot.Annotations;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, false)][InlineData(1, false)][InlineData(2, false)]
    [InlineData(0, true)][InlineData(1, true)][InlineData(2, true)]
    public Task SpectrumSwitchKeepsCursorBinsAndRefreshesValuesWithoutChangingData(int initialKind, bool calibrated) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new SignalAnalysisView { DataContext = vm }; var window = PeakTestWindow(view);
        try
        {
            var path = await files.Record(); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Assert.True(await vm.OpenSignalAsync(path), vm.ErrorMessage);
            if (calibrated)
            {
                var calibration = vm.SignalCalibration!;
                calibration.SensorType = calibration.SensorTypes.Single(s => s.Kind == SignalSensorKind.Force);
                calibration.SensitivityText = "10";
            }
            await vm.AnalyzeSignalAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            var result = vm.SignalResult!; var scale = calibrated ? 100d : 1d;
            vm.SignalCurve = vm.SignalCurves[initialKind];
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum");
            window.Show(); await Idle();
            var selector = SortChildren(view).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "信号频谱显示类型");
            vm.PinSignalFrequency(127.7, 1); vm.PinSignalFrequency(320.2, 2);
            await vm.PinSignalTimeAsync(.2, 1); var time = vm.SignalTimeA;
            vm.SignalSpectrumPlot!.Axes[0].Zoom(110, 350);
            vm.SignalFrequencyInput = "pending";
            for (var offset = 1; offset <= 3; offset++)
            {
                var kind = (initialKind + offset) % 3;
                selector.SelectedIndex = kind; await Idle();
                Check(128, 320); CheckFrequencyRange(vm.SignalSpectrumPlot!, 110, 350);
                Assert.Equal("pending", vm.SignalFrequencyInput); Assert.Same(time, vm.SignalTimeA); Assert.Same(result, vm.SignalResult);
                double Expected(double amplitude) => kind == 0 ? amplitude * scale : amplitude * amplitude * scale * scale / (kind == 1 ? 2 : 3);
                Assert.Equal(Expected(1), vm.SignalFrequencyA!.Value, 7);
                Assert.Equal(Expected(.4), vm.SignalFrequencyB!.Value, 7);
                Assert.Contains(vm.SignalSpectrumUnit, vm.SignalFrequencyReadout); Assert.Contains("Δf = 192", vm.SignalFrequencyReadout);
                var markers = vm.SignalSpectrumPlot!.Annotations.OfType<LineAnnotation>().ToArray();
                Assert.Equal(new[] { 128d, 320d }, markers.Select(m => m.X)); Assert.Equal(new[] { "A", "B" }, markers.Select(m => m.Text));
            }
            // An absent slot stays absent; DC/Nyquist are real bins even though peak search omits them.
            vm.ClearSignalReadings(); vm.PinSignalFrequency(0, 2); selector.SelectedIndex = (initialKind + 1) % 3; await Idle();
            Assert.Null(vm.SignalFrequencyA); Assert.Equal(0, vm.SignalFrequencyB!.Bin);
            vm.PinSignalFrequency(2048, 1); selector.SelectedIndex = initialKind; await Idle(); Check(2048, 0);
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, true);
            selector.SelectedIndex = (initialKind + 2) % 3; await Idle(); Check(2048, 0);
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false);
            vm.ResetSignalZoomCommand.Execute(null); Check(2048, 0);
            vm.ClearSignalReadings(); Assert.Null(vm.SignalFrequencyA); Assert.Null(vm.SignalFrequencyB);
            Assert.Empty(vm.SignalSpectrumPlot!.Annotations.OfType<LineAnnotation>());
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum");
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            vm.PinSignalFrequency(128, 1); await vm.AnalyzeSignalAsync(); Assert.Null(vm.SignalFrequencyA);
            vm.PinSignalFrequency(128, 1); vm.SignalStartSeconds = ".1"; Assert.Null(vm.SignalFrequencyA); Assert.Null(vm.SignalResult);
            await vm.AnalyzeSignalAsync(); vm.PinSignalFrequency(128, 1);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); Assert.Null(vm.SignalFrequencyA);
            vm.PinSignalFrequency(128, 1); vm.SelectedSignalChannel = 1; Assert.Null(vm.SignalFrequencyA); Assert.Null(vm.SignalResult);
            await vm.AnalyzeSignalAsync(); vm.PinSignalFrequency(128, 1); vm.NewProject(); Assert.Null(vm.SignalFrequencyA);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); Assert.Equal(0, hardware.OpenCalls);
            void Check(double a, double b)
            {
                Assert.NotNull(vm.SignalFrequencyA); Assert.NotNull(vm.SignalFrequencyB);
                Assert.Equal(a, vm.SignalFrequencyA.FrequencyHz); Assert.Equal(b, vm.SignalFrequencyB.FrequencyHz);
                foreach (var reading in new[] { vm.SignalFrequencyA, vm.SignalFrequencyB })
                {
                    var point = result.Spectrum[reading.Bin];
                    Assert.Equal(vm.SignalCurve.Kind == 0 ? point.FftPeakAmplitude : vm.SignalCurve.Kind == 1 ? point.PowerSpectrum : point.PowerDensity, reading.Value);
                }
            }
            async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        }
        finally { typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false); view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });
}
