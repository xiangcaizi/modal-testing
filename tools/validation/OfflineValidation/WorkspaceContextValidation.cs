using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;

internal static partial class Program
{
    private static async Task ValidateWorkspaceContext()
    {
        var directory = Path.GetFullPath("artifacts/validation/workspace-context/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(directory);
        var hardware = new CaptureNoHardware();
        var model = new MainWindowViewModel(hardware) { UseSignalDemo = true };
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var navigation = (ListBox)window.FindName("PageNavigation");
        var pages = (TabControl)window.FindName("PageHost");
        var pane = (FrameworkElement)window.FindName("NavigationPane");
        var context = (FrameworkElement)window.FindName("WorkspaceContextBar");
        var errors = new BindingErrors();
        var checks = new List<object>(); var screenshots = new List<string>();
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        Task? capture = null;
        var record = Path.Combine(directory, "导航切换 · 原始信号.mtsignal");
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(directory, "workspace.json"));
            await model.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/isolated-mode-clean.frf"), _ => null);
            var first = model.Data; var firstId = model.CurrentMeasurement!.Id;
            await model.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/overlapping-modes.frf"), _ => null);
            var second = model.Data; var secondId = model.CurrentMeasurement!.Id;
            Require(first is not null && second is not null && firstId != secondId, "Independent modal inputs were not prepared.");

            foreach (var size in new[] { (1200, 820), (940, 680), (900, 600), (760, 600) })
            {
                model.SelectedTab = 0; await Layout(size);
                if (pane.Visibility != Visibility.Visible)
                {
                    ((Button)window.FindName("NavigationToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Layout(size);
                }
                var navigationBounds = Bounds(pane); var contextBounds = Bounds(context);
                var captureItem = Item(9); var captureBounds = Bounds(captureItem);
                var target = new Point(captureBounds.Left + captureBounds.Width / 2, captureBounds.Top + captureBounds.Height / 2);
                foreach (var page in new[] { 0, 9, 10, 1, 4, 2, 10, 9, 0 })
                {
                    navigation.SelectedItem = Item(page); await Layout(size);
                    Require(model.SelectedTab == page && pages.SelectedIndex == page, "Navigation selected a different page.");
                    Require(Near(Bounds(pane), navigationBounds) && Near(Bounds(context), contextBounds), "Page switch moved the navigation or context bar.");
                    Require(Near(Bounds(captureItem), captureBounds), "The signal-capture click target moved after a page switch.");
                    Require(HitItem(target) == captureItem, "The same click location now points to another navigation item.");
                    Require(model.CurrentMeasurement!.Id == secondId && ReferenceEquals(model.Data, second), "Navigation changed the selected measurement or its input.");
                    Require(((FrameworkElement)window.FindName("ProjectToolbar")).Visibility == Visibility.Visible, "Project tools disappeared.");
                    Require(((FrameworkElement)window.FindName("SignalContextToolbar")).Visibility == (page is 9 or 10 ? Visibility.Visible : Visibility.Collapsed), "Incorrect context displayed.");
                    var saveBounds = Bounds((FrameworkElement)window.FindName("SaveModalProject"));
                    Require(saveBounds.Right <= size.Item1 && saveBounds.Top >= 0, "Project save is outside the window.");
                    checks.Add(new { Width = size.Item1, Height = size.Item2, Page = page, NavigationTop = navigationBounds.Top, SameClickTarget = true });
                }
                Save("modal-" + size.Item1, size);
                navigation.SelectedItem = Item(10); await Layout(size); Save("signal-empty-" + size.Item1, size);
            }

            // A long filename and project name must not change the shell height.
            var project = Path.Combine(directory, "用于检查顶部名称省略与测量归属的长工程名称.mtproj");
            Require(await model.SaveProjectAsync(project), model.ErrorMessage);
            await Layout((760, 600)); var baseline = Bounds(pane);
            capture = model.StartSignalRecordingAsync(record);
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                while (model.SignalLivePlot is null || model.SignalLiveSummary.StartsWith("已记录 0 ", StringComparison.Ordinal))
                { Require(!capture.IsCompleted, model.ErrorMessage); await Task.Delay(50, timeout.Token); }
            await Layout((760, 600));
            Require(model.SignalContextTitle == Path.GetFileName(record), "Capture context does not identify its active output.");
            Require(Near(Bounds(pane), baseline), "Starting capture moved navigation.");
            navigation.SelectedItem = Item(0); await Layout((760, 600));
            Require(((FrameworkElement)window.FindName("WorkbenchProgress")).Visibility == Visibility.Visible, "Leaving capture lost the stop action.");
            Require(((Button)window.FindName("WorkbenchCancel")).Content as string == "停止并保存", "Capture stop is mislabeled as cancellation.");
            var selectedBeforeBusy = model.CurrentMeasurement!.Id;
            model.SelectedMeasurement = model.Measurements.Single(m => m.Id == firstId);
            Require(model.CurrentMeasurement!.Id == selectedBeforeBusy, "A busy task changed measurement ownership.");
            Require(Near(Bounds(pane), baseline), "Progress banner moved navigation.");
            Save("capture-away-stop", (760, 600));
            await Task.Delay(1100);
            ((Button)window.FindName("WorkbenchCancel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await capture;
            Require(!model.HasError && model.HasSignalRecording && model.SelectedTab == 10, model.ErrorMessage);
            await Layout((760, 600));
            Require(model.SignalContextTitle == Path.GetFileName(record)
                && ((TextBlock)window.FindName("SignalContextTitle")).Text == Path.GetFileName(record), "Postprocessing context did not update after stopping.");
            var hashBefore = await Hash();
            model.SignalSegmentLength = "1024"; model.SelectSignalRange(0, 1); await model.AnalyzeSignalAsync();
            Require(model.SignalResult is not null, model.ErrorMessage); var result = model.SignalResult;

            var selector = (ComboBox)window.FindName("MeasurementSelector");
            navigation.SelectedItem = Item(2); await Layout((1200, 820));
            selector.SelectedItem = model.Measurements.Single(m => m.Id == firstId); await Layout((1200, 820));
            Require(ReferenceEquals(model.Data, first), "First measurement did not restore its own FRF.");
            navigation.SelectedItem = Item(10); await Layout((1200, 820));
            Require(ReferenceEquals(model.SignalResult, result) && model.SignalContextTitle == Path.GetFileName(record), "Measurement switching changed the independent signal record or result.");
            navigation.SelectedItem = Item(2); await Layout((1200, 820));
            selector.SelectedItem = model.Measurements.Single(m => m.Id == secondId); await Layout((1200, 820));
            Require(ReferenceEquals(model.Data, second), "Second measurement did not restore its own FRF.");
            navigation.SelectedItem = Item(10); await Layout((760, 600)); baseline = Bounds(pane);
            Require(!await model.OpenSignalAsync(Path.Combine(directory, "不存在的记录.mtsignal")), "Missing input unexpectedly opened.");
            await Layout((760, 600));
            Require(model.HasError && Near(Bounds(pane), baseline), "Error banner moved navigation.");
            Require(ReferenceEquals(model.SignalResult, result) && model.SignalContextTitle == Path.GetFileName(record), "Failed opening replaced the current context or analysis.");
            Save("signal-error-preserves-context", (760, 600));
            Require(await model.OpenSignalAsync(record), model.ErrorMessage);
            model.SignalSegmentLength = "1024"; model.SelectSignalRange(0, 1); await model.AnalyzeSignalAsync();
            await Layout((1200, 820)); Save("signal-record-context", (1200, 820));
            Require(hashBefore == await Hash() && hardware.OpenCalls == 0, "Validation changed raw data or accessed hardware.");
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Status = "passed", Checks = checks, Screenshots = screenshots, ClickTargetsStable = true,
                CaptureStopAvailableAcrossPages = true, MeasurementAndSignalOwnershipPreserved = true,
                RawHashUnchanged = true, HardwareCalls = hardware.OpenCalls, BindingErrors = errors.Messages
            }, new JsonSerializerOptions { WriteIndented = true }));
            await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(directory)!, "latest-run.txt"), directory);
            Console.WriteLine("Workspace context validation passed: " + directory);
        }
        finally
        {
            model.StopSignalOperation(); if (capture is not null) await capture;
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
        }
        ListBoxItem Item(int page) => navigation.Items.Cast<ListBoxItem>().Single(i => (int)i.Tag == page);
        ListBoxItem? HitItem(Point point)
        {
            for (var visual = VisualTreeHelper.HitTest(root, point)?.VisualHit; visual is not null; visual = VisualTreeHelper.GetParent(visual))
                if (visual is ListBoxItem item) return item;
            return null;
        }
        Rect Bounds(FrameworkElement element) => element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
        bool Near(Rect a, Rect b) => Math.Abs(a.X - b.X) < .5 && Math.Abs(a.Y - b.Y) < .5 && Math.Abs(a.Width - b.Width) < .5 && Math.Abs(a.Height - b.Height) < .5;
        async Task Layout((int Width, int Height) size)
        {
            root.Measure(new Size(size.Width, size.Height)); root.Arrange(new Rect(0, 0, size.Width, size.Height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, (int Width, int Height) size)
        {
            var bitmap = new RenderTargetBitmap(size.Width, size.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
        async Task<string> Hash() { await using var file = File.OpenRead(record); return Convert.ToHexString(await SHA256.HashDataAsync(file)); }
    }
}
