using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

internal static partial class Program
{
    private static async Task<object> BuildManualSignalNavigation(MainWindowViewModel vm, SignalAnalysisView view, string cases, string answers,
        Func<string, FrameworkElement?, Task> shot)
    {
        vm.SignalCurve = vm.SignalCurves[0];
        ((TabItem)view.FindName("SignalPeaksTab")).IsSelected = true;
        var peak = vm.SignalPeaks.Single(p => Math.Abs(p.FrequencyHz - 120) < 1e-9);
        vm.SelectedSignalPeak = peak;
        await shot("04c-peak-table", (FrameworkElement)view.FindName("LocateSignalPeakButton"));
        ((Button)view.FindName("LocateSignalPeakButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(vm.SignalFrequencyA?.FrequencyHz == 120 && ((TabControl)view.FindName("ResultTabs")).SelectedIndex == 0, "Peak navigation failed");

        var path = Path.Combine(cases, "05-削顶定位练习.mtsignal");
        if (File.Exists(path)) File.Delete(path); // Fixed generated teaching file only.
        var header = new SignalHeader(ManualId("overload"), new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero), SignalOrigin.Simulation,
            "削顶定位教学数据，非实测", "TEST", 2048, 2048,
            [new("异常电压", "practice/ai0", "V", "DC", 10, 0), new("对照电压", "practice/ai1", "V", "DC", 10, 0)]);
        await using (var writer = await SignalFileWriter.CreateAsync(path, header))
        {
            for (var start = 0; start < 8192; start += 2048)
                await writer.AppendAsync(new RawVoltageBlock(start, Enumerable.Range(start, 2048).Select(i =>
                    new RawVoltageSample(i == 3072 ? 9.995 : i is >= 4096 and <= 4098 ? 10 : .1 * Math.Sin(2 * Math.PI * 80 * i / 2048), 0))));
            await writer.CompleteAsync(new(8192, header.StartedUtc.AddSeconds(4), SignalCompletion.Stopped, "教学数据：2 s 处连续三个样本达到量程"));
        }
        var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        vm.NewProject(); Require(await vm.OpenSignalAsync(path), vm.ErrorMessage); vm.SelectedTab = 10;
        vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "4"; vm.SignalSegmentLength = "4096";
        await vm.AnalyzeSignalAsync(); Require(!vm.HasError && vm.SignalResult?.Quality?.OverloadCount == 3, vm.ErrorMessage);
        var result = vm.SignalResult!;
        ((TabItem)view.FindName("SignalQualityTab")).IsSelected = true;
        await shot("07b-overload-quality", (FrameworkElement)view.FindName("LocateOverload"));
        vm.SignalTimePlot!.Axes[1].Zoom(100, 200); vm.SignalTimePlot.InvalidatePlot(false);
        ((Button)view.FindName("LocateOverload")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (var i = 0; (vm.SignalTimeA is null || !vm.SignalTimePlot.Title.Contains("原始样本")) && i < 200; i++)
        { await Task.Delay(10); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }
        Require(vm.SignalTimeA?.Sample == 3072 && vm.SignalTimePlot.Title.Contains("原始样本"), "Overload navigation did not finish");
        Require(vm.SignalTimePlot.Axes[1].ActualMinimum <= 9.995 && vm.SignalTimePlot.Axes[1].ActualMaximum >= 9.995, "Overload outside view");
        await shot("07c-overload-located", (FrameworkElement)view.FindName("TimePlot"));
        Require(ReferenceEquals(result, vm.SignalResult) && vm.SignalStartSeconds == "0" && vm.SignalEndSeconds == "4", "Navigation changed analysis");
        await vm.SaveSignalOutputAsync(Path.Combine(answers, "05-质量检查与频谱.csv"), "spectrum"); Require(!vm.HasError, vm.ErrorMessage);
        var afterHash = SHA256.HashData(await File.ReadAllBytesAsync(path)); Require(hash.SequenceEqual(afterHash), "Teaching record changed");
        return new { PeakHz = 120, OverloadCount = 3, FirstOverloadSample = 4096, FirstOverloadSeconds = 2, Volts = 10, H1RangeScreenCount = 4, FirstH1RangeScreenSample = 3072, LocatedVolts = 9.995, RawUnchanged = true };
    }
}
