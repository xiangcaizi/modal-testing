using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;

internal static partial class Program
{
    private static async Task ValidateProjectSignals()
    {
        var directory = Path.GetFullPath("artifacts/validation/project-signals/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(directory);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = new MainWindowViewModel { UseSignalDemo = true }; var window = new MainWindow(model);
        var root = (FrameworkElement)window.Content; var screenshots = new List<string>();
        try
        {
            foreach (var count in new[] { 2, 4 })
            {
                var editor = model.CreateSignalSetupEditor(); while (editor.Channels.Count < count) editor.AddChannel();
                Require(model.ApplySignalSetup(editor.Snapshot()), "Channel setup failed.");
                var path = Path.Combine(directory, $"测试 {count} 通道.mtsignal");
                using (var source = new DemoSignalSource(4096, false, 8192, Enumerable.Range(0, count).ToArray()))
                await using (var writer = await ModalTesting.Storage.Signals.SignalFileWriter.CreateAsync(path, source.Header.WithSetup(model.SignalCaptureSetup)))
                { await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block); await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "")); }
                Require(await model.OpenSignalAsync(path), model.ErrorMessage);
                model.SelectedSignalChannel = count - 1; model.SignalEndSeconds = "1"; model.SignalSegmentLength = "4096";
                model.SelectedSignalNote = "试验台 A · 工程内备注";
                model.SignalRegionName = "稳定段"; model.AddSignalRegion(); await model.AnalyzeSignalAsync();
                Require(model.SignalResult is not null, model.ErrorMessage);
            }
            model.SelectedTab = 0; await Draw("before-save", 1200, 820);
            Require(model.ProjectSignalRecords.Count == 2 && model.IsDirty, "Signals were not tracked in the project.");
            var project = Path.Combine(directory, "联合工程.mtproj"); Require(await model.SaveProjectAsync(project), model.ErrorMessage);
            var originalResult = model.SignalResult!; await Draw("archived-overview", 1200, 820);
            var folder = Directory.CreateDirectory(Path.Combine(directory, "带数据副本")).FullName;
            var copy = Path.Combine(folder, "副本.mtproj"); Require(await model.SaveProjectAsync(copy), model.ErrorMessage);
            var data = model.ProjectSignalRecords.Last().FilePath;
            model.NewProject(); Require(!model.HasSignalRecording && model.ProjectSignalRecords.Count == 0, "New project retained previous signal.");
            await Draw("new-project", 940, 680);
            Require(await model.OpenProjectAsync(copy), model.ErrorMessage);
            Require(model.SignalResult?.Statistics == originalResult.Statistics && !model.IsDirty, "Saved analysis was not restored.");
            await Draw("restored-analysis", 1200, 820);
            model.SelectedTab = 0; await Draw("compact-archive", 940, 680, scrollToSignals: true);
            model.NewProject(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var relocated = Path.Combine(directory, "移动的同一份记录.mtsignal"); File.Move(data, relocated);
            Require(await model.OpenProjectAsync(copy), model.ErrorMessage);
            Require(!model.HasSignalRecording && model.ProjectSignalSummary.Contains("缺失"), "Missing data was hidden.");
            model.SelectedTab = 0; await Draw("missing-file", 1200, 820, scrollToSignals: true);
            var invalid = Path.Combine(directory, "错误记录.mtsignal"); await File.WriteAllTextAsync(invalid, "invalid");
            await model.OpenProjectSignalAsync(invalid); Require(model.HasError && !model.HasSignalRecording, "Incorrect relink was accepted.");
            await Draw("wrong-file-rejected", 940, 680, scrollToSignals: true);
            await model.OpenProjectSignalAsync(relocated); Require(!model.HasError && model.SignalResult is not null, model.ErrorMessage);
            Require(await model.SaveProjectAsync(copy), model.ErrorMessage); Require(File.Exists(data), "Relinked file was not re-archived.");
            await Draw("relinked-analysis", 1200, 820);
            model.SelectedTab = 0; await Draw("archive-complete", 1200, 820, scrollToSignals: true);
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            { Source = "Analytical fixtures and actual WPF; no hardware", Screenshots = screenshots, BindingErrors = errors.Messages,
                ArchiveVerified = true, SaveAsIncludesData = true, RestoredAnalysis = true, MissingFileRelink = true,
                NewProjectIsolation = true, IncorrectFileRejected = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Project signal archive WPF validation passed: " + directory);
        }
        finally { window.DataContext = null; model.DisposeSignals(); model.NewProject(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        async Task Draw(string name, int width, int height, bool scrollToSignals = false)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            if (scrollToSignals)
            {
                var list = (ListBox)window.FindName("ProjectSignalList");
                DependencyObject? parent = list;
                while (parent is not null && parent is not ScrollViewer) parent = VisualTreeHelper.GetParent(parent);
                if (parent is ScrollViewer scroll) { scroll.ScrollToVerticalOffset(300); root.UpdateLayout(); }
            }
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var file = Path.Combine(directory, name + ".png"); using var output = File.Create(file); encoder.Save(output); screenshots.Add(file);
        }
    }
}
