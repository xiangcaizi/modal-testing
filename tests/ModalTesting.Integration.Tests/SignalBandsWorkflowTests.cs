using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;
public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task SignalBandsExpandedSpectrumIsAnIndependentSnapshot() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); SignalComparisonWindow? window = null;
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4); await model.ComputeSignalRegionsAsync();
            model.SignalBandMinimum = "100"; model.SignalBandMaximum = "200";
            window = new SignalComparisonWindow(model); var surface = (FrameworkElement)window.Content;
            surface.Measure(new Size(900, 600)); surface.Arrange(new Rect(0, 0, 900, 600)); surface.UpdateLayout();
            var plot = ((DockPanel)surface).Children.OfType<OxyPlot.Wpf.PlotView>().Single();
            Assert.NotSame(model.SignalComparisonPlot, plot.Model); Assert.Equal(2, plot.Model.Series.Count); Assert.True(plot.ActualHeight >= 300);
            model.SignalBandMaximum = "400";
            Assert.Equal(200, ((OxyPlot.Annotations.RectangleAnnotation)plot.Model.Annotations.Single()).MaximumX);
            Assert.Equal(400, ((OxyPlot.Annotations.RectangleAnnotation)model.SignalComparisonPlot!.Annotations.Single()).MaximumX);
            model.SignalRegionName = "renamed"; model.UpdateSignalRegion(); Assert.Equal("B", plot.Model.Series[1].Title);
        }
        finally { window?.Close(); model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalBandsUpdateFromCachedPsdAndInvalidInputsClearOnlyBandMetrics() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "base", 0, 2); AddRegion(model, "twice", 2, 4); await model.ComputeSignalRegionsAsync();
            var first = model.SignalRegions[0].Result; var second = model.SignalRegions[1].Result; var selected = model.SignalResult;
            model.SignalBandMinimum = "100"; model.SignalBandMaximum = "200";
            Assert.Equal(2, model.SignalBandRows.Count); Assert.Equal(Math.Sqrt(.5), model.SignalBandRows[0].Rms, 9);
            Assert.Equal(.5, model.SignalBandRows[0].MeanSquare, 9); Assert.Equal("+100%", model.SignalBandRows[1].Change);
            Assert.Single(model.SignalComparisonPlot!.Annotations); Assert.True(model.CanExportSignalComparison);
            model.SignalBandMinimum = "unfinished"; Assert.Empty(model.SignalBandRows); Assert.NotEmpty(model.SignalBandError);
            Assert.Contains("修正频段", model.SignalBandStatus);
            Assert.False(model.CanExportSignalComparison); Assert.False(model.CanSaveSignalRegions); Assert.Empty(model.SignalComparisonPlot.Annotations);
            Assert.Same(first, model.SignalRegions[0].Result); Assert.Same(second, model.SignalRegions[1].Result); Assert.Same(selected, model.SignalResult);
            model.SignalBandMinimum = ".1"; model.SignalBandMaximum = ".2"; Assert.Contains("没有频点", model.SignalBandError); Assert.Null(model.SignalBandComparison);
            model.SignalBandMaximum = "128.1"; model.SignalBandMinimum = "127.9";
            Assert.Contains("少于三个", model.SignalBandStatus); Assert.Equal(1, model.SignalBandComparison!.Rows[0].Power.BinCount);
            model.SignalBandMinimum = "100"; model.SignalBandMaximum = "200";
            model.SignalComparisonCurve = model.SignalCurves[0]; Assert.Equal(.5, model.SignalBandRows[0].MeanSquare, 9); Assert.Same(first, model.SignalRegions[0].Result);
            model.SignalBandMaximum = "5000"; Assert.Empty(model.SignalBandRows); Assert.False(model.CanSaveSignalRegions); Assert.Same(second, model.SignalRegions[1].Result);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalBandsReferenceRemovalDoesNotSilentlyChooseAnotherReference() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4); await model.ComputeSignalRegionsAsync();
            model.SignalBandReference = model.SignalRegions[1].Id; Assert.Equal("-50%", model.SignalBandRows[0].Change);
            model.SignalRegions[1].Compare = false; Assert.Null(model.SignalBandReference); Assert.Empty(model.SignalBandRows);
            model.SignalRegions[1].Compare = true; Assert.Null(model.SignalBandReference); Assert.Contains("未选参考", model.SignalBandRows[0].Change);
            model.SignalBandReference = model.SignalRegions[0].Id; model.SignalRegionName = "renamed"; model.UpdateSignalRegion(); Assert.Equal("+100%", model.SignalBandRows[1].Change);
            model.SelectedSignalRegion = model.SignalRegions[0]; model.RemoveSignalRegion(); Assert.Null(model.SignalBandReference); Assert.Empty(model.SignalBandRows);
            await model.OpenSignalAsync(await RegionRecording(files, "zero.mtsignal")); model.SelectedSignalChannel = 1;
            AddRegion(model, "zero A", 0, 2); AddRegion(model, "zero B", 2, 4); await model.ComputeSignalRegionsAsync();
            Assert.All(model.SignalBandRows, row => { Assert.Equal(0, row.Rms); Assert.Contains("为零", row.Share); Assert.Contains("为零", row.Change); });
            Assert.True(model.CanExportSignalComparison);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalBandsSyncIsAtomicAndPreservesRangesNamesCalibrationAndUnaffectedCaches() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "A", 0, 4); AddRegion(model, "B", 2, 4); await model.ComputeSignalRegionsAsync();
            var first = model.SignalRegions[0]; var second = model.SignalRegions[1]; var cached = first.Result; var originalFirst = first.Definition;
            model.SignalSegmentLength = "2048"; model.UpdateSignalRegion(); var originalSecond = second.Definition;
            Assert.False(model.CanComputeSignalRegions); model.SignalSegmentLength = "4096";
            model.SignalStartSeconds = "unfinished";
            model.SignalCalibration!.SensorType = model.SignalCalibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force); model.SignalCalibration.SensitivityText = "10";
            Assert.True(model.CanSyncSignalSpectrum); Assert.Contains("1 项", model.SignalSpectrumSyncHint); model.SyncSignalSpectrum();
            Assert.Equal(originalFirst, first.Definition); Assert.Same(cached, first.Result); Assert.Null(second.Result);
            Assert.Equal(originalSecond.Options.StartSample, second.Definition.Options.StartSample); Assert.Equal(originalSecond.Options.SampleCount, second.Definition.Options.SampleCount);
            Assert.Equal(originalSecond.Options.Calibrations, second.Definition.Options.Calibrations); Assert.Equal(originalSecond.Name, second.Name);
            Assert.Equal(4096, second.Definition.Options.SegmentLength); Assert.Equal("unfinished", model.SignalStartSeconds);
            model.SignalSegmentLength = "16384"; Assert.False(model.CanSyncSignalSpectrum); var before = second.Definition; model.SyncSignalSpectrum(); Assert.Equal(before, second.Definition);
            model.SignalSegmentLength = "4096"; await model.ComputeSignalRegionsAsync(); Assert.Equal(2, model.SignalBandRows.Count);
            model.SignalSegmentLength = "2048"; model.SyncSignalSpectrum(); Assert.Null(first.Result); Assert.Null(second.Result);
            var operation = model.ComputeSignalRegionsAsync(); var minimum = model.SignalBandMinimum; model.SignalBandMinimum = "123"; model.SyncSignalSpectrum(); model.StopSignalOperation(); await operation;
            Assert.Equal(minimum, model.SignalBandMinimum); Assert.Null(first.Result); Assert.Null(second.Result); Assert.Null(model.SignalBandComparison);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalBandsCollectionAndCsvRetainMetricsReferenceAndLegacyDefaultsWithoutChangingRawData() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var raw = await RegionRecording(files); var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw)); await model.OpenSignalAsync(raw);
            AddRegion(model, "base", 0, 2); AddRegion(model, "twice", 2, 4); model.SignalBandMinimum = "100"; model.SignalBandMaximum = "200"; model.SignalBandReference = model.SignalRegions[1].Id;
            var set = files.Path("band.mtsignalset"); await model.SaveSignalRegionsAsync(set); Assert.True(File.Exists(set)); await model.ComputeSignalRegionsAsync();
            var csv = files.Path("band.csv"); await model.SaveSignalRegionsAsync(csv, true); var fields = ReadBandCsv(csv);
            Assert.Equal(.5, double.Parse(fields[("base", "mean_square")], CultureInfo.InvariantCulture), 9);
            Assert.Equal(-50, double.Parse(fields[("base", "rms_change_from_reference")], CultureInfo.InvariantCulture), 9);
            Assert.Equal("twice", fields[("base", "reference_name")]); Assert.Equal("100", fields[("base", "first_bin")]); Assert.Equal("200", fields[("base", "last_bin")]);
            var saved = await File.ReadAllBytesAsync(csv); var stale = model.SignalBandComparison!;
            var other = stale.Rows.Select(r => r.Source with { Region = r.Source.Region with { Note = "changed" } }).ToArray();
            await Assert.ThrowsAsync<ArgumentException>(() => SignalAnalysisFiles.ExportRegionComparisonAsync(csv, raw, other, band: stale)); Assert.Equal(saved, await File.ReadAllBytesAsync(csv));
            model.SignalBandMinimum = "0"; await model.OpenSignalRegionsAsync(set);
            Assert.Equal("100", model.SignalBandMinimum); Assert.Equal("200", model.SignalBandMaximum); Assert.Equal(model.SignalRegions[1].Id, model.SignalBandReference); Assert.Empty(model.SignalBandRows);
            await model.ComputeSignalRegionsAsync(); Assert.Equal("-50%", model.SignalBandRows[0].Change);
            var json = JsonNode.Parse(await File.ReadAllTextAsync(set))!; json["version"] = 1; json["group"]!.AsObject().Remove("band"); await File.WriteAllTextAsync(set, json.ToJsonString());
            await model.OpenSignalRegionsAsync(set); Assert.Equal("0", model.SignalBandMinimum); Assert.Equal("2048", model.SignalBandMaximum); Assert.Equal(model.SignalRegions[0].Id, model.SignalBandReference);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw)));
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalBandsWorkspacePreservesLastValidRangeAndReadOnlyInstanceDoesNotWrite() => OnDispatcher(async () =>
    {
        using var files = new Files(); var workspace = files.Path("workspace.json");
        var model = new MainWindowViewModel(new NoHardware()); var other = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.InitializeSignalWorkspaceAsync(workspace); await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4);
            model.SignalBandMinimum = "100"; model.SignalBandMaximum = "200"; model.SignalBandReference = model.SignalRegions[1].Id;
            model.SignalBandMaximum = "unfinished"; Assert.True(await model.FlushSignalWorkspaceAsync()); var bytes = await File.ReadAllBytesAsync(workspace);
            await other.InitializeSignalWorkspaceAsync(workspace); Assert.True(other.IsSignalWorkspaceReadOnly); Assert.Equal("100", other.SignalBandMinimum); Assert.Equal("200", other.SignalBandMaximum);
            Assert.Equal(other.SignalRegions[1].Id, other.SignalBandReference); other.SignalBandMinimum = "150"; await other.FlushSignalWorkspaceAsync(); Assert.Equal(bytes, await File.ReadAllBytesAsync(workspace));
        }
        finally { await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); other.DisposeSignals(); }
    });

    [Fact]
    public Task SignalBandsControlsShowReferenceNameAndNumericRowsAcrossViews() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var view = new SignalRegionsView { DataContext = model }; Layout(view);
        try
        {
            await model.OpenSignalAsync(await RegionRecording(files)); AddRegion(model, "A", 0, 2); AddRegion(model, "B", 2, 4); await model.ComputeSignalRegionsAsync();
            ((ComboBox)view.FindName("RegionPageSelector")).SelectedIndex = 1; Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            ((TextBox)view.FindName("BandMinimum")).Text = "100"; ((TextBox)view.FindName("BandMaximum")).Text = "200";
            var reference = (ComboBox)view.FindName("BandReference"); reference.SelectedIndex = 1; await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal(model.SignalRegions[1].Id, model.SignalBandReference); Assert.NotEqual("", reference.SelectionBoxItem);
            Assert.Equal(2, ((DataGrid)view.FindName("BandTable")).Items.Count); Assert.Equal("-50%", model.SignalBandRows[0].Change);
            model.SignalRegionName = "renamed"; model.UpdateSignalRegion(); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal("renamed", ((SignalRegionItem)reference.SelectedItem).Name);
            ((TextBox)view.FindName("BandMaximum")).Text = "NaN"; await Dispatcher.Yield(DispatcherPriority.DataBind); Assert.NotEmpty(((TextBlock)view.FindName("BandErrorText")).Text); Assert.False(((Button)view.FindName("ExportComparison")).IsEnabled);
            ((ComboBox)view.FindName("RegionPageSelector")).SelectedIndex = 3; Layout(view); Assert.NotNull(model.SignalComparisonPlot); Assert.Empty(model.SignalComparisonPlot.Annotations);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    private static Dictionary<(string, string), string> ReadBandCsv(string path)
    {
        using var parser = new TextFieldParser(path); parser.SetDelimiters(","); parser.HasFieldsEnclosedInQuotes = true;
        var fields = new Dictionary<(string, string), string>();
        while (!parser.EndOfData) { var row = parser.ReadFields()!; if (row.Length == 6 && row[2] == "band") fields.Add((row[1], row[3]), row[4]); }
        return fields;
    }
}
