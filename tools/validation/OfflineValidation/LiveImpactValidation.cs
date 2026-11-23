using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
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
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateLiveImpacts(string? recording)
    {
        var directory = Path.GetFullPath(Path.Combine("artifacts/validation/live-impacts", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")));
        Directory.CreateDirectory(directory);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var provider = new LiveImpactHardwareFixture { PauseAfterFirst = true };
        var model = new MainWindowViewModel(provider) { VoltageRate = "1024", LiveImpactLength = "1024", LiveImpactPreTrigger = "64" };
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        var screenshots = new List<string>(); Task? recordingTask = null;
        object? actual = null;
        try
        {
            await model.InitializeSignalWorkspaceAsync(Path.Combine(directory, "workspace.json"));
            await model.RefreshVoltageDevicesAsync();
            model.ApplySignalSetup(new(model.SignalCaptureSetup.Id, model.SignalCaptureSetup.Revision + 1,
                provider.Data.Header.Configuration!.Setup.Channels.Select((c, i) => c with { InputChannel = $"fixture/ai{i}" }).ToArray()));
            model.SignalCaptureMode = 1; model.SelectedTab = 9; await Layout(); Save("ready");
            var view = Descendants(root).OfType<SignalCaptureView>().Single();
            foreach (var (width, height) in new[] { (940, 680), (760, 600) })
            {
                await Layout(width, height); Save($"ready-{width}", width, height);
                var mode = (ComboBox)view.FindName("CaptureMode");
                Require(mode.Visibility == Visibility.Visible && mode.ActualHeight > 0 && mode.TransformToAncestor(root).Transform(new Point(mode.ActualWidth, mode.ActualHeight)).X <= width, "Capture mode is not accessible at compact width.");
                Require(((PlotView)view.FindName("LivePlot")).ActualHeight >= 100, "Live status collapsed the waveform.");
            }
            await Layout();
            recordingTask = model.StartSignalRecordingAsync(Path.Combine(directory, "test-only.mtsignal"));
            await provider.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));
            for (var i = 0; i < 100 && !model.UndoLiveImpactCommand.CanExecute(null); i++) await Task.Delay(20);
            Require(model.UndoLiveImpactCommand.CanExecute(null), "Accepted hit cannot be withdrawn.");
            await Layout(); Save("accepted-one");
            await Layout(760, 600); Save("accepted-one-760", 760, 600);
            model.UndoLiveImpactCommand.Execute(null); provider.Continue.TrySetResult(); await recordingTask;
            Require(!model.HasError && model.FrequencyTransferEditor is { HasResults: true }, model.ErrorMessage);
            Require(model.FrequencyTransferEditor!.ImpactReview!.Candidates.Count == 4 && model.FrequencyTransferEditor.ImpactReview.AcceptedCount == 3, "Undo did not require a replacement.");
            await Layout(); Save("automatic-h1");
            Require(await model.SaveProjectAsync(Path.Combine(directory, "live.mtproj")), model.ErrorMessage);
            var reopened = new MainWindowViewModel(new LiveImpactHardwareFixture());
            try
            {
                Require(await reopened.OpenProjectAsync(Path.Combine(directory, "live.mtproj")), reopened.ErrorMessage);
                Require(reopened.IsLiveImpactMode && reopened.FrequencyTransferEditor?.ImpactReview?.AcceptedCount == 3, "Capture settings or decisions were not restored.");
            }
            finally { reopened.DisposeSignals(); }
            if (!string.IsNullOrWhiteSpace(recording)) actual = await ValidateRecordedLiveImpacts(recording, directory);
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Source = "Offline stream fixtures and optional recorded voltage; no NI calls or user workspace changes",
                AutomaticFinish = true, UndoAndReplacement = true, SavedAndReopened = true, BindingErrors = errors.Messages, Screenshots = screenshots, ActualRecording = actual
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine(directory);
        }
        finally
        {
            provider.Continue.TrySetResult(); model.StopSignalOperation(); if (recordingTask is not null) await recordingTask;
            window.DataContext = null; await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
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
            var path = Path.Combine(directory, name + ".png"); using var file = File.Create(path); encoder.Save(file); screenshots.Add(path);
        }
    }
    private static async Task<object> ValidateRecordedLiveImpacts(string path, string directory)
    {
        var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path)));
        using var original = await SignalFileReader.OpenAsync(path);
        var settings = new LiveImpactCaptureSettings(3, 8192, new(10, 512));
        var target = Path.Combine(directory, "recorded-stream-prefix.mtsignal");
        var live = new LiveImpactSignalSource(new RecordedLiveSource(original), original.Header.Configuration!.Setup, settings);
        SignalCaptureOutcome outcome;
        await using (var sink = await SignalFileWriter.CreateAsync(target, live.Header))
            outcome = await new ContinuousSignalRecorder().RecordAsync(live, sink);
        Require(live.TargetReached && outcome.Completion == SignalCompletion.SourceEnded, "Recorded stream did not reach three clean impacts.");
        using var prefix = await SignalFileReader.OpenAsync(target);
        var analyzer = new SignalImpactAnalyzer();
        var offline = await analyzer.DetectAsync(original, settings.Options(original.Header, original.SampleCount), settings.Responses(original.Header), settings.Quality);
        offline = new(offline.Settings, offline.Responses, offline.Candidates.Select(c => c.CanAccept ? c with { Decision = ImpactDecision.Accepted } : c).ToArray());
        Require(offline.Candidates.SequenceEqual(live.Candidates), "Recorded and streaming decisions differ.");
        var expected = await analyzer.AnalyzeAsync(original, settings.Options(original.Header, original.SampleCount), offline);
        var observed = await analyzer.AnalyzeAsync(prefix, settings.Options(prefix.Header, prefix.SampleCount), new(settings.Quality, settings.Responses(prefix.Header), live.Candidates));
        var errors = expected.Zip(observed, (a, b) => a.Bins.Zip(b.Bins, (x, y) => x.H1 is { } h && y.H1 is { } j ? (h - j).Magnitude : x.H1 == y.H1 ? 0 : double.PositiveInfinity).Max()).ToArray();
        Require(errors.All(e => e < 1e-12), "Streaming H1 differs from full recording H1.");
        Require(hash == Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path))), "Original recording was changed.");
        return new { File = Path.GetFullPath(path), OriginalSha256 = hash, SamplesSaved = prefix.SampleCount,
            Accepted = live.Candidates.Count(c => c.Decision == ImpactDecision.Accepted), TriggerSeconds = live.Candidates.Select(c => c.TriggerSample / original.Header.ActualRateHz),
            FrequencySpacingHz = original.Header.ActualRateHz / settings.SegmentLength, MaximumH1DifferenceByResponse = errors, OriginalUnchanged = true };
    }
    private sealed class RecordedLiveSource(ISignalReader reader) : ISignalSource
    {
        public SignalHeader Header => reader.Header;
        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken token = default)
        {
            for (long start = 0; start < reader.SampleCount; start += 512)
            {
                var count = (int)Math.Min(512, reader.SampleCount - start); var values = new double[Header.Channels.Count][];
                for (var c = 0; c < values.Length; c++) values[c] = await reader.ReadChannelAsync(c, start, count, token);
                yield return new(start, values.Length, Enumerable.Range(0, count).SelectMany(i => values.Select(c => c[i])));
                await Task.Delay(1, token);
            }
        }
        public void Dispose() { }
    }
}
