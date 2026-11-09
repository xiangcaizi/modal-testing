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
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

internal static partial class Program
{
    private static async Task ValidateSignalWorkspace()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-workspace"); Directory.CreateDirectory(directory);
        var run = Path.Combine(directory, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(run);
        var recording = Path.Combine(run, "fixture-bracket.mtsignal"); var wrong = Path.Combine(run, "different-record.mtsignal");
        await MakeRecord(recording); await MakeRecord(wrong);
        var rawHash = await Hash(recording); var workspace = Path.Combine(run, "workspace.json"); var recipe = Path.Combine(run, "analysis.json");
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var screenshots = new List<string>();
        var model = new MainWindowViewModel(); var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        try
        {
            await model.InitializeSignalWorkspaceAsync(workspace); Require(await model.OpenSignalAsync(recording), model.ErrorMessage); await Layout();
            var view = Descendants(root).OfType<SignalAnalysisView>().Single();
            ((TabItem)view.FindName("RecentRecordsTab")).IsSelected = true; await Layout();
            var note = (TextBox)view.FindName("SignalRecordNote");
            note.Text = "夹具 B"; await Layout(); note.Text += " · 测点 2\n证书灵敏度 10 mV/N"; await Layout();
            Require(model.SelectedSignalNote == note.Text && model.SelectedSignalRecord is not null, "Editing a note lost its selected record.");
            await model.FlushSignalWorkspaceAsync(); await Layout(); Save("recent-records");
            model.SignalSegmentLength = "1024"; model.SelectSignalRange(.125, 1.625);
            ((Expander)view.FindName("CalibrationExpander")).IsExpanded = true;
            var sensor = (ComboBox)view.FindName("SensorTypeSelector"); sensor.SelectedItem = model.SignalCalibration!.SensorTypes.Single(s => s.Kind == SignalSensorKind.Force);
            await Layout(); ((TextBox)view.FindName("SensitivityValue")).Text = "10"; await Layout();
            Require(model.CanSaveSignalRecipe && model.SignalResult is null, "Valid uncomputed settings cannot be saved.");
            Require(((Button)view.FindName("SaveRecipeBeforeCompute")).IsEnabled, "Save recipe button incorrectly depends on computed results.");
            await model.SaveSignalOutputAsync(recipe, "recipe"); var expected = (await SignalAnalysisFiles.ReadRecipeAsync(recipe)).Options;
            ((TabControl)view.FindName("ResultTabs")).SelectedIndex = 0; await model.FlushSignalWorkspaceAsync(); await Layout(); Save("recipe-before-compute");
            await Layout(940, 680); Save("compact-draft", 940, 680);
            var compute = (Button)view.FindName("ComputeSignal");
            Require(compute.ActualHeight >= 30 && compute.TransformToAncestor(root).Transform(new Point(0, compute.ActualHeight)).Y <= 680, "Compute action is outside compact window.");
            await CloseCurrent();

            var moved = Path.Combine(run, "moved-bracket.mtsignal"); File.Move(recording, moved);
            model = new MainWindowViewModel(); window = new MainWindow(model); root = (FrameworkElement)window.Content;
            await model.InitializeSignalWorkspaceAsync(workspace); await Layout();
            Require(!model.HasSignalRecording && model.SelectedSignalRecord!.Details.Contains("文件缺失"), "Missing record was not retained.");
            view = Descendants(root).OfType<SignalAnalysisView>().Single(); ((TabItem)view.FindName("RecentRecordsTab")).IsSelected = true;
            await Layout(); Save("missing-record");
            await model.RelinkSelectedSignalAsync(wrong); Require(model.HasError && !model.HasSignalRecording, "Wrong record identity was accepted.");
            await model.RelinkSelectedSignalAsync(moved); Require(!model.HasError, model.ErrorMessage);
            Require(model.SignalSegmentLength == "1024" && model.SignalStartSeconds == "0.125" && model.SignalCalibration!.Snapshot().Sensitivity == 10, "Draft was lost during relocation.");
            Require(model.SignalResult is null, "Old results were restored without recomputation.");
            await model.FlushSignalWorkspaceAsync(); await Layout(); Save("relinked-draft");
            await model.OpenSignalRecipeAsync(recipe); Require(model.HasPendingSignalRecipe, "Missing recipe source did not expose relocation.");
            await Layout(940, 680); Save("compact-recipe-relocation", 940, 680);
            Require(((Button)view.FindName("LocateRecipeRecord")).ActualHeight >= 30, "Recipe relocation action is inaccessible.");
            await model.RelinkSignalRecipeAsync(moved); Require(!model.HasPendingSignalRecipe, model.ErrorMessage);
            await model.AnalyzeSignalAsync(); Require(model.SignalResult!.Options == expected, "Restored recipe parameters changed.");
            ((TabControl)view.FindName("ResultTabs")).SelectedIndex = 1; await Layout(); Save("save-boundaries");
            Require(rawHash == await Hash(moved), "Original samples were modified.");
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await model.FlushSignalWorkspaceAsync();
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Synthetic signals and actual offscreen WPF; no NI hardware or user application state", RecentNotes = true,
                RestartAndRelink = true, WrongIdentityRejected = true, SaveRecipeBeforeCompute = true, PendingRecompute = true,
                RawHashUnchanged = true, BindingErrors = errors.Messages, Screenshots = screenshots
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal workspace WPF validation passed: " + directory);
        }
        finally { await model.FlushSignalWorkspaceAsync(); await CloseCurrent(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        async Task CloseCurrent()
        {
            window.DataContext = null; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); model.DisposeSignals(); model.NewProject(); window.Close();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        async Task Layout(int width = 1200, int height = 820)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, int width = 1200, int height = 820)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var path = Path.Combine(directory, name + ".png"); using var output = File.Create(path); encoder.Save(output); screenshots.Add(path);
        }
        static async Task MakeRecord(string path)
        {
            using var source = new DemoSignalSource(4096, false, 8192); await using var writer = await SignalFileWriter.CreateAsync(path, source.Header);
            await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
            await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.SourceEnded, "Offline workspace fixture"));
        }
        static async Task<string> Hash(string path) { await using var input = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(input)); }
    }
}
