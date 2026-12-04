using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SignalOutputErrorsKeepRecordDetailsChoice(bool expanded) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(await files.Record()); await model.AnalyzeSignalAsync();
            var details = (Border)view.FindName("RecordDetailsPanel"); var toggle = (Button)view.FindName("RecordDetailsToggle");
            if (expanded) toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var visibility = details.Visibility;
            await model.SaveSignalOutputAsync(files.Path("wrong.txt"), "spectrum"); await Dispatcher.Yield(DispatcherPriority.DataBind); Layout(view);
            Assert.True(model.HasError); Assert.Equal(visibility, details.Visibility); Assert.True(toggle.IsEnabled);
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert.NotEqual(visibility, details.Visibility);
            var changed = details.Visibility;
            await model.SaveSignalOutputAsync(files.Path("retry.csv"), "spectrum"); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(changed, details.Visibility); Assert.True(toggle.IsEnabled);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task InterruptedSignalStillOpensRecordDetailsWithoutGenericError() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            Assert.True(await model.OpenSignalAsync(await files.Record(false)), model.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.DataBind); Layout(view);
            Assert.True(model.IsSignalInterrupted); Assert.Equal(Visibility.Visible, ((Border)view.FindName("RecordDetailsPanel")).Visibility);
            Assert.False(((Button)view.FindName("RecordDetailsToggle")).IsEnabled);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Theory]
    [InlineData("time", ".csv")]
    [InlineData("spectrum", ".csv")]
    [InlineData("background", ".csv")]
    [InlineData("recipe", ".json")]
    [InlineData("regions", ".mtsignalset")]
    [InlineData("comparison", ".csv")]
    public Task SignalOutputsRejectWrongDestinationsPreserveResultsAndRetry(string kind, string extension) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var model = new MainWindowViewModel(hardware);
        try
        {
            Assert.True(await model.OpenSignalAsync(await files.Record()));
            Assert.True(await model.OpenSignalAsync(await RegionRecording(files)));
            AddRegion(model, "前段", 0, 2); AddRegion(model, "后段", 2, 4);
            await model.ComputeSignalRegionsAsync(); Assert.False(model.HasError, model.ErrorMessage);
            var project = files.Path("output-guard.mtproj"); Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            var current = model.SignalResult; var rows = model.SignalComparisonRows;
            var protectedFiles = model.ProjectSignalRecords.Select(r => r.FilePath).Append(model.SignalFilePath).Append(project).Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(p => p, p => SHA256.HashData(File.ReadAllBytes(p)));
            foreach (var path in protectedFiles.Keys)
            {
                await Save(path); Assert.True(model.HasError, kind + " accepted a recording/project path: " + path);
                Assert.Equal(protectedFiles[path], SHA256.HashData(await File.ReadAllBytesAsync(path)));
                CheckState();
            }
            var wrong = files.Path("keep.txt"); await File.WriteAllTextAsync(wrong, "existing output");
            await Save(wrong); Assert.True(model.HasError); Assert.Contains(extension, model.ErrorMessage);
            Assert.Equal("existing output", await File.ReadAllTextAsync(wrong)); CheckState();
            await Save(files.Path("invalid\0" + extension)); Assert.True(model.HasError); CheckState();
            await Save(files.Path("missing-folder/result" + extension)); Assert.True(model.HasError); Assert.Contains("目录不存在", model.ErrorMessage); CheckState();
            var valid = files.Path("retry" + extension.ToUpperInvariant()); await Save(valid);
            Assert.False(model.HasError, model.ErrorMessage); Assert.True(new FileInfo(valid).Length > 0); CheckState();
            foreach (var pair in protectedFiles) Assert.Equal(pair.Value, SHA256.HashData(await File.ReadAllBytesAsync(pair.Key)));
            Assert.True(await model.OpenProjectAsync(project), model.ErrorMessage); Assert.Equal(2, model.SignalRegions.Count);
            Assert.Equal(0, hardware.OpenCalls);

            Task Save(string path) => kind is "regions" or "comparison" ? model.SaveSignalRegionsAsync(path, kind == "comparison") : model.SaveSignalOutputAsync(path, kind);
            void CheckState()
            {
                Assert.False(model.IsBusy); Assert.False(model.CanCancelSignalProcessing); Assert.False(model.IsDirty);
                Assert.Same(current, model.SignalResult); Assert.Same(rows, model.SignalComparisonRows);
                Assert.True(model.CanExportSignal); Assert.True(model.CanExportSignalComparison);
            }
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalOutputInvalidPathDoesNotEscapeAndLockedDestinationRetainsPreviousFile() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); await model.AnalyzeSignalAsync(); var result = model.SignalResult;
            await model.SaveSignalOutputAsync(files.Path("invalid\0.csv"), "spectrum");
            Assert.True(model.HasError); Assert.Contains("保存路径无效", model.ErrorMessage); Assert.Contains("未保存", model.StatusText); Assert.Same(result, model.SignalResult);
            var destination = files.Path("locked.csv"); await File.WriteAllTextAsync(destination, "previous export");
            using (var locked = File.Open(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await model.SaveSignalOutputAsync(destination, "spectrum");
                Assert.True(model.HasError); Assert.Contains("未保存", model.StatusText); Assert.Contains("占用", model.ErrorMessage);
                Assert.Equal("previous export", await File.ReadAllTextAsync(destination));
            }
            Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(destination)!, "*.tmp"));
            await model.SaveSignalOutputAsync(destination, "spectrum"); Assert.False(model.HasError, model.ErrorMessage);
            Assert.Contains("frequency_Hz", await File.ReadAllTextAsync(destination)); Assert.Same(result, model.SignalResult);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalRecipeCanSaveBeforeCalculationAndUnknownOutputDoesNotBecomeSpectrum() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); Assert.Null(model.SignalResult); Assert.True(model.CanSaveSignalRecipe);
            var recipe = files.Path("before-calculation.json"); await model.SaveSignalOutputAsync(recipe, "recipe");
            Assert.False(model.HasError, model.ErrorMessage); var saved = await SignalAnalysisFiles.ReadRecipeAsync(recipe);
            await model.AnalyzeSignalAsync(); Assert.Equal(saved.Options, model.SignalResult!.Options);
            var unexpected = files.Path("unknown.csv"); await model.SaveSignalOutputAsync(unexpected, "unknown");
            Assert.True(model.HasError); Assert.False(File.Exists(unexpected)); Assert.False(model.IsBusy);
        }
        finally { model.DisposeSignals(); }
    });
}
