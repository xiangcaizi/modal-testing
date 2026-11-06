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
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task SwitchingRecordingsWithDifferentChannelLabelsRetainsVisibleChannelSelection() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            var first = await files.Record(); var second = await RegionRecording(files);
            var channels = (ComboBox)view.FindName("ChannelSelector");
            foreach (var path in new[] { first, second, first })
            {
                Assert.True(await model.OpenSignalAsync(path)); await Dispatcher.Yield(DispatcherPriority.DataBind); Layout(view);
                Assert.Equal(0, model.SelectedSignalChannel); Assert.Equal(0, channels.SelectedIndex);
                Assert.Equal(model.SignalChannels[0].Label, ((SignalChannelChoice)channels.SelectedItem).Label);
                Assert.NotEqual("", channels.SelectionBoxItem);
            }
            channels.SelectedIndex = 1; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal(1, model.SelectedSignalChannel);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task NamedRegionsKeepIndependentResultsAndKnownAmplitudeRatiosAcrossSwitches() => OnDispatcher(async () =>
    {
        using var files = new Files(); var path = await RegionRecording(files); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var model = new MainWindowViewModel(new NoHardware()); var view = new SignalRegionsView { DataContext = model }; Layout(view);
        try
        {
            Assert.True(await model.OpenSignalAsync(path));
            AddRegion(model, "启动", 0, 2); AddRegion(model, "稳定", 2, 4);
            Assert.Equal(2, model.SignalRegions.Count); Assert.Null(model.SignalComparisonPlot); Assert.True(model.CanComputeSignalRegions);
            await model.ComputeSignalRegionsAsync(); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(2, ((DataGrid)view.FindName("ComparisonTable")).Items.Count);
            Assert.Equal(2, model.SignalComparisonCurve.Kind); Assert.Equal(2, model.SignalComparisonPlot!.Series.Count);
            var first = model.SignalRegions[0]; var second = model.SignalRegions[1];
            Assert.Equal(Math.Sqrt(.5), first.Rms!.Value, 10); Assert.Equal(2, second.Rms!.Value / first.Rms.Value, 10);
            Assert.Equal(4, second.Result!.Spectrum[128].PowerDensity / first.Result!.Spectrum[128].PowerDensity, 10);
            Assert.Equal(128, first.PeakHz); Assert.Equal(128, second.PeakHz);
            var cached = first.Result; var secondCached = second.Result;
            model.SelectedSignalRegion = first; Assert.Same(cached, model.SignalResult); Assert.Equal("0", model.SignalStartSeconds);
            model.SignalEndSeconds = "1"; Assert.Null(model.SignalResult); Assert.Same(cached, first.Result);
            Assert.Contains("尚未更新", model.SignalRegionEditHint); Assert.NotNull(model.SignalComparisonPlot);
            model.UpdateSignalRegion(); Assert.Null(first.Result); Assert.Null(model.SignalComparisonPlot); Assert.False(model.CanExportSignalComparison);
            Assert.Contains("待计算", model.SignalComparisonStatus); await model.ComputeSignalRegionsAsync();
            Assert.Equal(4096, first.Result!.Statistics.Count); Assert.Same(secondCached, model.SignalRegions[1].Result);
            model.SignalRegionName = "启动（复核）"; model.SignalRegionNote = "same parameters"; cached = first.Result; model.UpdateSignalRegion(); Assert.Same(cached, first.Result);
            model.SignalComparisonCurve = model.SignalCurves[0]; Assert.Contains("起始一段", model.SignalComparisonPlot!.Title);
            Assert.Equal(1, ((LineSeries)model.SignalComparisonPlot.Series[0]).Points[128].Y, 9);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task DifferentSettingsAndTooManySelectionsHideComparisonUntilCorrected() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4);
            await model.ComputeSignalRegionsAsync(); model.SignalSegmentLength = "2048"; model.UpdateSignalRegion();
            Assert.False(model.CanComputeSignalRegions); Assert.Null(model.SignalComparisonPlot); Assert.Contains("参数不一致", model.SignalComparisonStatus);
            model.SignalSegmentLength = "4096"; model.UpdateSignalRegion(); await model.ComputeSignalRegionsAsync(); Assert.True(model.CanExportSignalComparison);
            AddRegion(model, "C", 4, 6); AddRegion(model, "D", 6, 8); AddRegion(model, "E", 0, 2);
            Assert.False(model.SignalRegions[4].Compare); model.SignalRegions[4].Compare = true;
            Assert.False(model.CanComputeSignalRegions); Assert.Contains("2—4", model.SignalComparisonStatus);
            model.SignalRegions[4].Compare = false; await model.ComputeSignalRegionsAsync(); Assert.Equal(4, model.SignalComparisonRows.Count);
            Assert.Equal("疑似削顶", model.SignalRegions[3].Quality);
            model.SelectedSignalChannel = 1; model.SignalRegionName = "另一通道"; Assert.False(model.CanAddSignalRegion); Assert.False(model.CanUpdateSignalRegion);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task CancelledBatchDoesNotPublishPartialResultsAndRetryCompletes() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4);
            model.SelectedSignalRegion = model.SignalRegions[0]; await model.AnalyzeSignalAsync(); var first = model.SignalRegions[0].Result;
            var task = model.ComputeSignalRegionsAsync(); model.SignalRegions[0].Compare = false; model.StopSignalOperation(); await task;
            Assert.True(model.SignalRegions[0].Compare); Assert.Same(first, model.SignalRegions[0].Result); Assert.Null(model.SignalRegions[1].Result);
            Assert.Null(model.SignalComparisonPlot); Assert.Contains("未提交部分结果", model.StatusText);
            await model.ComputeSignalRegionsAsync(); Assert.True(model.CanExportSignalComparison);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task CollectionRoundTripRestoresParametersAndRecomputedResultsAndCsv() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var raw = await RegionRecording(files); await model.OpenSignalAsync(raw);
            AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4); model.SignalRegionNote = "stable"; model.UpdateSignalRegion();
            var set = files.Path("comparison.mtsignalset"); await model.SaveSignalRegionsAsync(set); Assert.True(File.Exists(set));
            await model.ComputeSignalRegionsAsync(); var value = model.SignalRegions[1].Rms;
            await model.SaveSignalRegionsAsync(files.Path("comparison.csv"), true);
            Assert.Contains("statistics_unwindowed_interval", await File.ReadAllTextAsync(files.Path("comparison.csv")));
            model.RemoveSignalRegion(); await model.OpenSignalRegionsAsync(set);
            Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(2, model.SignalRegions.Count); Assert.All(model.SignalRegions, r => Assert.Null(r.Result));
            Assert.Equal("B", model.SelectedSignalRegion!.Name); Assert.Equal("stable", model.SignalRegionNote); Assert.Equal("2", model.SignalStartSeconds);
            await model.ComputeSignalRegionsAsync(); Assert.Equal(value, model.SignalRegions[1].Rms);
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw)); await model.SaveSignalRegionsAsync(raw);
            Assert.True(model.HasError); Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw)));
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task MissingOrMismatchedSourceKeepsCurrentRegionsUntilVerifiedRelink() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var raw = await RegionRecording(files); await model.OpenSignalAsync(raw); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4);
            await model.ComputeSignalRegionsAsync(); var first = model.SignalRegions[0]; var set = files.Path("set.mtsignalset"); await model.SaveSignalRegionsAsync(set);
            var json = JsonNode.Parse(await File.ReadAllTextAsync(set))!; json["recordingFile"] = "missing.mtsignal"; await File.WriteAllTextAsync(set, json.ToJsonString());
            await model.OpenSignalRegionsAsync(set); Assert.True(model.HasPendingSignalCollection); Assert.Same(first, model.SignalRegions[0]);
            var wrong = await RegionRecording(files, "wrong.mtsignal"); await model.RelinkSignalCollectionAsync(wrong);
            Assert.True(model.HasPendingSignalCollection); Assert.Contains("不匹配", model.ErrorMessage); Assert.Same(first, model.SignalRegions[0]);
            var moved = files.Path("moved.mtsignal"); File.Copy(raw, moved); await model.RelinkSignalCollectionAsync(moved);
            Assert.False(model.HasPendingSignalCollection); Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(moved, model.SignalFilePath);
            Assert.Equal(2, model.SignalRegions.Count); Assert.All(model.SignalRegions, r => Assert.Null(r.Result));
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task LocalWorkspaceRestoresRegionsWithUnfinishedDraftAndSecondInstanceDoesNotOverwriteThem() => OnDispatcher(async () =>
    {
        using var files = new Files(); var workspace = files.Path("workspace.json"); var raw = await RegionRecording(files);
        var model = new MainWindowViewModel(new NoHardware()); var second = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.InitializeSignalWorkspaceAsync(workspace); await model.OpenSignalAsync(raw); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4);
            await model.ComputeSignalRegionsAsync(); model.SignalEndSeconds = "unfinished";
            Assert.True(await model.FlushSignalWorkspaceAsync()); var before = await File.ReadAllBytesAsync(workspace);
            await second.InitializeSignalWorkspaceAsync(workspace); Assert.True(second.IsSignalWorkspaceReadOnly); Assert.Equal(2, second.SignalRegions.Count);
            Assert.Equal("unfinished", second.SignalEndSeconds); Assert.All(second.SignalRegions, r => Assert.Null(r.Result));
            second.SelectedSignalRegion = second.SignalRegions[0]; second.RemoveSignalRegion(); await second.FlushSignalWorkspaceAsync();
            Assert.Equal(before, await File.ReadAllBytesAsync(workspace));
            second.DisposeSignals(); model.DisposeSignals();
            var restored = new MainWindowViewModel(new NoHardware());
            try { await restored.InitializeSignalWorkspaceAsync(workspace); Assert.False(restored.IsSignalWorkspaceReadOnly); Assert.Equal(2, restored.SignalRegions.Count); await restored.FlushSignalWorkspaceAsync(); }
            finally { restored.DisposeSignals(); }
        }
        finally { await model.FlushSignalWorkspaceAsync(); await second.FlushSignalWorkspaceAsync(); model.DisposeSignals(); second.DisposeSignals(); }
    });

    [Fact]
    public Task UiButtonsAndSelectionApplyTheNamedRegionAndGuardDuplicateNames() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var view = new SignalRegionsView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); model.SelectSignalRange(0, 2);
            ((TextBox)view.FindName("RegionName")).Text = "first"; await Dispatcher.Yield(DispatcherPriority.DataBind);
            ((Button)view.FindName("AddRegion")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert.Single(model.SignalRegions);
            Assert.False(model.CanAddSignalRegion); model.SelectSignalRange(2, 4); ((TextBox)view.FindName("RegionName")).Text = "second";
            await Dispatcher.Yield(DispatcherPriority.DataBind); ((Button)view.FindName("AddRegion")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var table = (DataGrid)view.FindName("RegionTable"); await Dispatcher.Yield(DispatcherPriority.DataBind); table.SelectedIndex = 0;
            await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Equal("0", model.SignalStartSeconds); Assert.Equal("first", model.SignalRegionName);
            await model.ComputeSignalRegionsAsync(); ((ComboBox)view.FindName("ComparisonCurve")).SelectedIndex = 0;
            await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.Contains("FFT", model.SignalComparisonPlot!.Title);
            ((Button)view.FindName("RemoveRegion")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert.Single(model.SignalRegions); Assert.Null(model.SignalComparisonPlot);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    private static void AddRegion(MainWindowViewModel model, string name, double start, double end)
    { model.SelectSignalRange(start, end); model.SignalRegionName = name; Assert.True(model.CanAddSignalRegion, model.SignalRegionEditHint); model.AddSignalRegion(); }
    private static async Task<string> RegionRecording(Files files, string name = "regions.mtsignal")
    {
        var path = files.Path(name); var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Region fixture", "TEST", 4096, 4096,
            [new("Input 1", "test/0", "V", "DC", 10, 0), new("Input 2", "test/1", "V", "DC", 10, 0)]);
        await using var writer = await SignalFileWriter.CreateAsync(path, header);
        for (var block = 0; block < 8; block++)
        {
            var samples = Enumerable.Range(block * 4096, 4096).Select(i =>
            {
                var second = i / 4096; var amplitude = second >= 6 ? 12d : second >= 2 && second < 4 ? 2d : 1d; var frequency = second >= 4 ? 320 : 128;
                return new RawVoltageSample(amplitude * Math.Sin(2 * Math.PI * frequency * i / 4096), 0);
            });
            await writer.AppendAsync(new(block * 4096L, samples));
        }
        await writer.CompleteAsync(new(32768, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "Synthetic region fixture")); return path;
    }
}
