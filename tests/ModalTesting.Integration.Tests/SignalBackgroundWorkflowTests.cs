using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    private static async Task<string> BackgroundRecord(Files files, string name, SignalSetup setup, double amplitude)
    {
        var path = files.Path(name + ".mtsignal");
        await using var writer = await SignalFileWriter.CreateAsync(path, SignalFixture.Header().WithSetup(setup));
        for (var start = 0; start < 8192; start += 4096)
            await writer.AppendAsync(new RawVoltageBlock(start, Enumerable.Range(start, 4096).Select(i =>
                new RawVoltageSample(amplitude * Math.Sin(2 * Math.PI * 50 * i / 4096), .0002 * Math.Sin(2 * Math.PI * 64 * i / 4096)))));
        await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        return path;
    }
    [Fact]
    public Task BackgroundBaselineSurvivesArchiveReopenWithoutChangingCurrentAnalysis() => OnDispatcher(async () =>
    {
        using var files = new Files(); var setup = SignalFixture.Setup(); var provider = new NoHardware();
        var model = new MainWindowViewModel(provider); var reopened = new MainWindowViewModel(provider);
        try
        {
            var raw = await BackgroundRecord(files, "baseline", setup, .001);
            var compare = await BackgroundRecord(files, "current", setup, .0005);
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw));
            Assert.True(await model.OpenSignalAsync(raw)); await model.AnalyzeSignalAsync(); model.SetBackgroundReference();
            Assert.NotNull(model.BackgroundReference); Assert.False(model.BackgroundComparison!.Compatible);
            Assert.True(await model.OpenSignalAsync(compare)); Assert.Null(model.BackgroundMetrics);
            await model.AnalyzeSignalAsync(); Assert.True(model.BackgroundComparison!.Compatible);
            Assert.Equal(-50, model.BackgroundComparison.AcRmsChangePercent!.Value, 8);
            var project = files.Path("background.mtproj"); Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            Assert.True(await reopened.OpenProjectAsync(project), reopened.ErrorMessage);
            Assert.NotNull(reopened.BackgroundReference); Assert.Null(reopened.BackgroundComparison);
            var before = reopened.SignalResult; var selected = reopened.SignalFilePath;
            await reopened.LoadBackgroundReferenceAsync(); Assert.False(reopened.HasError, reopened.ErrorMessage);
            Assert.Same(before, reopened.SignalResult); Assert.Equal(selected, reopened.SignalFilePath);
            Assert.Equal(-50, reopened.BackgroundComparison!.AcRmsChangePercent!.Value, 8); Assert.False(reopened.IsDirty);
            var export = files.Path("background.csv"); await reopened.SaveSignalOutputAsync(export, "background");
            var csv = await File.ReadAllTextAsync(export); Assert.Contains("signal-background-v1", csv); Assert.Contains("raw_voltage_psd_V2_per_Hz", csv);
            Assert.Contains("recorded_configuration", csv); Assert.Contains("ac_rms_change", csv);
            await reopened.SaveSignalOutputAsync(raw, "background"); Assert.True(reopened.HasError);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw)));
            reopened.BackgroundMinimum = "bad"; Assert.Null(reopened.BackgroundMetrics); Assert.Null(reopened.BackgroundComparison); Assert.False(reopened.CanExportBackground);
            reopened.BackgroundMinimum = "47"; Assert.NotNull(reopened.BackgroundComparison);
            reopened.SignalSegmentLength = "2048"; Assert.Null(reopened.BackgroundComparison); Assert.NotNull(reopened.BackgroundReference);
            await reopened.AnalyzeSignalAsync(); Assert.False(reopened.BackgroundComparison!.Compatible);
            Assert.Null(reopened.BackgroundComparison.AcRmsChangePercent);
            reopened.NewProject(); Assert.Null(reopened.BackgroundReference); Assert.Equal(0, provider.OpenCalls);
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });
    [Fact]
    public Task BackgroundMissingArchiveDoesNotReuseCachedResultsAndRemoveClearsReference() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var setup = SignalFixture.Setup(); var baseline = await BackgroundRecord(files, "baseline", setup, .001);
            await model.OpenSignalAsync(baseline); await model.AnalyzeSignalAsync(); model.SetBackgroundReference();
            await model.OpenSignalAsync(await BackgroundRecord(files, "other", setup, .0005)); await model.AnalyzeSignalAsync();
            Assert.NotNull(model.BackgroundComparison);
            File.Move(baseline, files.Path("moved.mtsignal"));
            await model.LoadBackgroundReferenceAsync(); Assert.True(model.HasError); Assert.Null(model.BackgroundComparison); Assert.NotNull(model.SignalResult);
            model.SelectedProjectSignal = model.ProjectSignalRecords.Single(r => r.Value.Record.Id == model.BackgroundReference!.RecordId);
            model.RemoveProjectSignal(_ => true); Assert.Null(model.BackgroundReference);
            Assert.True(await model.SaveProjectAsync(files.Path("removed.mtproj")), model.ErrorMessage);
        }
        finally { model.DisposeSignals(); }
    });
    [Fact]
    public Task BackgroundUiBindingsAndInvalidArchiveReferenceAreValidated() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = model };
        try
        {
            await model.OpenSignalAsync(await BackgroundRecord(files, "baseline", SignalFixture.Setup(), .001)); await model.AnalyzeSignalAsync();
            ((TabItem)view.FindName("SignalQualityTab")).IsSelected = true; Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            var button = (Button)view.FindName("SetBackground"); Assert.True(button.IsEnabled);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.NotNull(model.BackgroundReference); Assert.Equal(7, ((DataGrid)view.FindName("BackgroundTable")).Items.Count);
            var project = files.Path("invalid.mtproj"); Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            var json = JsonNode.Parse(await File.ReadAllTextAsync(project))!;
            var old = json.DeepClone(); old["version"] = 18;
            old["workbench"]!.AsObject().Remove("singleAnalysis"); old["workbench"]!.AsObject().Remove("commonMethod");
            await File.WriteAllTextAsync(files.Path("bad-old.mtproj"), old.ToJsonString());
            Assert.False(await model.OpenProjectAsync(files.Path("bad-old.mtproj")));
            old["workbench"]!.AsObject().Remove("background");
            await File.WriteAllTextAsync(files.Path("old.mtproj"), old.ToJsonString());
            var legacy = new MainWindowViewModel(new NoHardware());
            try { Assert.True(await legacy.OpenProjectAsync(files.Path("old.mtproj")), legacy.ErrorMessage); Assert.Null(legacy.BackgroundReference); }
            finally { legacy.DisposeSignals(); }
            json["workbench"]!["background"]!["reference"]!["recordId"] = Guid.NewGuid().ToString();
            await File.WriteAllTextAsync(project, json.ToJsonString());
            Assert.False(await model.OpenProjectAsync(project)); Assert.NotNull(model.BackgroundReference);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });
}
