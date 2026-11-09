using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using OxyPlot.Annotations;

internal static partial class Program
{
    private static async Task ValidateSignalReadings()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-readings"); Directory.CreateDirectory(directory);
        var run = Path.Combine(directory, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(run);
        var normal = Path.Combine(run, "analytical.mtsignal"); var clipped = Path.Combine(run, "overload.mtsignal");
        using (var source = new DemoSignalSource(4096, false, 8192))
        await using (var writer = await SignalFileWriter.CreateAsync(normal, source.Header))
        {
            await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
            await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Analytical fixture"));
        }
        using (var source = new DemoSignalSource(4096, false, 8192))
        await using (var writer = await SignalFileWriter.CreateAsync(clipped, source.Header))
        {
            for (var offset = 0; offset < 8192; offset += 4096)
                await writer.AppendAsync(new RawVoltageBlock(offset, Enumerable.Range(offset, 4096).Select(i => new RawVoltageSample(i is >= 501 and < 508 ? 10 : .25 + .1 * Math.Sin(2 * Math.PI * 128 * i / 4096), .2))));
            await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "Deliberately saturated fixture"));
        }
        var original = await Hash(clipped); var errors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>(); var model = new MainWindowViewModel(); var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var second = new MainWindowViewModel();
        try
        {
            var workspace = Path.Combine(run, "workspace.json"); await model.InitializeSignalWorkspaceAsync(workspace);
            Require(await model.OpenSignalAsync(normal), model.ErrorMessage); await model.AnalyzeSignalAsync(); await Layout();
            var view = Descendants(root).OfType<SignalAnalysisView>().Single();
            ((TabItem)view.FindName("SignalPeaksTab")).IsSelected = true; await Layout(); Save("peaks");
            var table = (DataGrid)view.FindName("SignalPeakTable"); Require(table.Items.Count == 2, "Expected two analytical peaks."); table.SelectedIndex = 1; await Layout();
            Require(model.SignalFrequencyA?.FrequencyHz == 320 && Math.Abs(model.SignalFrequencyA.Value - .4) < 1e-9, "Peak row did not pin the correct grid value.");
            ((TabControl)view.FindName("ResultTabs")).SelectedIndex = 0; await Layout(); Save("peak-location");
            Require(model.SignalSpectrumPlot!.Annotations.OfType<LineAnnotation>().Count() == 1, "Peak marker missing.");
            ((Button)view.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Layout();
            ((TextBox)view.FindName("TimeCursorInput")).Text = "0.000244140625";
            var pinA = Descendants(root).OfType<Button>().Single(b => Equals(b.Tag, "time-a")); pinA.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 50 && model.SignalTimeA is null; i++) { await Task.Delay(10); await Layout(); }
            Require(model.SignalTimeA?.Sample == 1, "Keyboard-input cursor did not read the original sample.");
            model.SignalTimeInput = "0.00048828125"; await model.PinSignalInputAsync(true, 2); model.PinSignalFrequency(128, 2);
            ((Expander)view.FindName("FixedReadouts")).BringIntoView(); await Layout(); Save("fixed-readouts");
            await Layout(940, 680); ((TextBlock)view.FindName("FrequencyCursorReadout")).BringIntoView(); await Layout(940, 680); Save("compact-readouts", 940, 680);
            var compute = (Button)view.FindName("ComputeSignal"); Require(compute.ActualHeight >= 30 && compute.TransformToAncestor(root).Transform(new Point(0, compute.ActualHeight)).Y <= 680, "Compact compute action is offscreen.");
            ((TabItem)view.FindName("SignalPeaksTab")).IsSelected = true; model.SignalPeakEnd = "invalid"; await Layout(940, 680); Save("invalid-search", 940, 680);
            Require(model.SignalPeakError.Length > 0 && model.SignalResult is not null, "Search validation damaged the computed result."); model.SignalPeakEnd = "";

            Require(await model.OpenSignalAsync(clipped), model.ErrorMessage); await model.AnalyzeSignalAsync();
            ((TabItem)view.FindName("SignalQualityTab")).IsSelected = true; await Layout(); Save("overload-quality");
            Require(model.SignalResult!.Quality!.OverloadCount == 7 && model.SignalResult.Quality.FirstOverloadSample == 501, "Quality counts differ from raw samples.");
            ((Button)view.FindName("LocateOverload")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 50 && model.SignalTimeA is null; i++) { await Task.Delay(10); await Layout(); }
            await Layout(); Save("overload-location"); Require(model.SignalTimeA?.Sample == 501 && model.SignalTimeA.Volts == 10, "Overload locator did not read the first affected sample.");
            model.SelectedSignalChannel = 1; await model.AnalyzeSignalAsync(); ((TabItem)view.FindName("SignalQualityTab")).IsSelected = true;
            await Layout(940, 680); Save("constant-channel", 940, 680); Require(model.SignalResult!.Quality!.IsConstant && !model.CanLocateSignalOverload, "Constant channel incorrectly treated as clipping.");
            await model.SaveSignalOutputAsync(Path.Combine(run, "quality.csv"), "spectrum"); Require(original == await Hash(clipped), "Original recording changed.");
            await model.FlushSignalWorkspaceAsync(); await second.InitializeSignalWorkspaceAsync(workspace); Require(second.IsSignalWorkspaceReadOnly, "Second instance acquired an active workspace.");
            var saved = await File.ReadAllBytesAsync(workspace); second.SelectedSignalNote = "session only"; await second.FlushSignalWorkspaceAsync();
            var after = await File.ReadAllBytesAsync(workspace);
            Require(saved.SequenceEqual(after), "Second instance overwrote the workspace.");
            window.DataContext = second; await Layout(); Save("second-instance"); window.DataContext = model; await Layout();
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Synthetic voltage and offscreen WPF; no NI device or user workspace", QualityCountsAndLocation = true,
                PeakGridValues = true, FixedSampleReadouts = true, SecondInstanceProtected = true, RawHashUnchanged = true,
                BindingErrors = errors.Messages, Screenshots = screenshots
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal quality and readings validation passed: " + directory);
        }
        finally
        {
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); second.DisposeSignals(); model.NewProject(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
        }
        async Task Layout(int width = 1200, int height = 820)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, int width = 1200, int height = 820)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
        static async Task<string> Hash(string path) { await using var file = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(file)); }
    }
}
