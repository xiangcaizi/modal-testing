using System.IO;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;
public sealed class AnalysisVersionWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("analysis-versions-").FullName;
    private string FilePath => Path.Combine(directory, "versions.mtproj");
    private async Task<MainWindowViewModel> Create(bool shared = false, double gain = 1)
    {
        var items = shared ? AdvancedSharedFixture.Create() : PolyreferenceFixture.Create(count: 401, gain: gain).Measurements.ToArray();
        await new ProjectStore().SaveFileAsync(FilePath, new ModalProject(items, items[0].Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath), vm.ErrorMessage); vm.SelectedTab = 7;
        if (shared)
        { vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; await vm.ScanSharedAdvancedAsync(); vm.SuggestSharedAdvancedCommand.Execute(null); await vm.ReconstructSharedAdvancedAsync(); }
        else
        { vm.CommonMethod = vm.CommonMethods[2]; vm.SharedMinimum = "20"; vm.SharedMaximum = "300"; vm.PolyHighDegree = "8"; vm.MatrixConditionsConfirmed = true; await vm.ScanPolyreferenceAsync(); vm.SuggestPolyCommand.Execute(null); await vm.ReconstructPolyreferenceAsync(); }
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage); return vm;
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task SnapshotCloneRenameExportAndRoundTrip(bool shared)
    {
        var vm = await Create(shared); var a = vm.VersionA!; Assert.NotEmpty(a.Modes);
        Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage); Assert.Contains("副本", vm.AnalysisVersionName);
        Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage); Assert.Equal(2, vm.AnalysisVersions.Count);
        vm.VersionA = a; vm.VersionB = vm.AnalysisVersions[1]; vm.VersionModeA = vm.VersionAModes[0]; vm.VersionModeB = vm.VersionBModes[0];
        Assert.Contains("频率差 0", vm.VersionPairSummary); Assert.All(vm.VersionErrorRows, r => Assert.Equal(0, r.DeltaPoints));
        var comparison = Path.Combine(directory, "compare.csv"); Assert.True(await vm.ExportAnalysisVersionAsync(comparison, ExportContent.Comparison, comparison: true), vm.ErrorMessage);
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(comparison)); Assert.All(rows, r => Assert.Equal(0, r.Number("frequency_delta_hz_b_minus_a")));
        foreach (var content in new[] { ExportContent.Stability, ExportContent.Parameters, ExportContent.Comparison, ExportContent.Shapes })
            Assert.True(await vm.ExportAnalysisVersionAsync(Path.Combine(directory, content + ".csv"), content), vm.ErrorMessage);
        vm.AnalysisVersionName = "保留 A"; Assert.True(vm.RenameAnalysisVersion()); Assert.Equal(a.Id, vm.VersionA!.Id);
        Assert.True(await vm.SaveProjectAsync(FilePath), vm.ErrorMessage); Assert.True(await vm.OpenProjectAsync(FilePath), vm.ErrorMessage);
        Assert.Equal(2, vm.AnalysisVersions.Count); Assert.Equal(a.InputIdentity, vm.AnalysisVersions[0].InputIdentity); Assert.False(vm.IsDirty);
        Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage); Assert.Equal(shared, vm.UseSharedAdvanced && !vm.UsePolyreference);
        Assert.Equal(2, ProjectStore.WithSignals(vm.CaptureProject(), null).AnalysisVersions.Count);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory, "copy.mtproj")), vm.ErrorMessage);
        Assert.False(vm.DeleteAnalysisVersion(_ => false)); Assert.Equal(2, vm.AnalysisVersions.Count);
        Assert.True(vm.DeleteAnalysisVersion(_ => true)); Assert.Single(vm.AnalysisVersions); Assert.NotNull(shared ? (object?)vm.AdvancedSharedModal : vm.Polyreference);
        vm.NewProject(); Assert.Empty(vm.AnalysisVersions); Assert.Null(vm.VersionA);
    }
    [Fact]
    public async Task DifferentBandKeepsOldResultsAndDoesNotCompareErrors()
    {
        var vm = await Create(); var a = vm.VersionA!; Assert.True(vm.LoadAnalysisVersion());
        vm.SharedMaximum = "250"; await vm.ScanPolyreferenceAsync(); vm.SuggestPolyCommand.Execute(null); await vm.ReconstructPolyreferenceAsync();
        Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage); var b = vm.VersionA!;
        Assert.Equal(300, a.MaximumHz); Assert.Equal(250, b.MaximumHz); Assert.Equal(2, a.Modes.Count);
        Assert.True(new ModalVersionComparison(a, b).InputsMatch); Assert.False(new ModalVersionComparison(a, b).ErrorsComparable);
        Assert.All(vm.VersionErrorRows, r => Assert.Null(r.DeltaPoints));
        Assert.True(await vm.SaveProjectAsync(FilePath)); Assert.True(await vm.OpenProjectAsync(FilePath), vm.ErrorMessage);
        Assert.Equal(new[] {300d, 250d}, vm.AnalysisVersions.Select(v => v.MaximumHz));
    }
    [Fact]
    public async Task ChangedAndDeletedSourcesKeepHistoricalInputButBlockLoading()
    {
        var vm = await Create(); var a = vm.VersionA!;
        vm.MeasurementSetup.ResponsePoint = "Changed"; Assert.True(vm.ApplyMeasurement()); Assert.Null(vm.Polyreference);
        Assert.Single(vm.AnalysisVersions); Assert.False(vm.LoadAnalysisVersion()); Assert.Null(vm.Polyreference);
        Assert.True(await vm.ExportAnalysisVersionAsync(Path.Combine(directory, "history.csv"), ExportContent.Comparison), vm.ErrorMessage);
        Assert.True(vm.DeleteCurrentMeasurement(_ => true)); Assert.True(await vm.SaveProjectAsync(FilePath));
        Assert.True(await vm.OpenProjectAsync(FilePath), vm.ErrorMessage); Assert.Equal(a.InputIdentity, vm.VersionA!.InputIdentity); Assert.False(vm.LoadAnalysisVersion());
        Assert.Equal(a.Modes.Select(m => m.FrequencyHz), vm.VersionAModes.Select(m => m.FrequencyHz));
    }
    [Fact]
    public async Task InvalidNamesAndLimitsLeaveHistoryUnchanged()
    {
        var vm = await Create(); var a = vm.VersionA!;
        Assert.False(vm.SaveAnalysisVersion()); Assert.Single(vm.AnalysisVersions);
        vm.AnalysisVersionName = "  "; Assert.False(vm.RenameAnalysisVersion()); Assert.Equal(a.Name, vm.VersionA!.Name);
        Assert.Throws<ArgumentException>(() => ModalAnalysisVersion.Validate(Enumerable.Range(0, 21).Select(i => new ModalAnalysisVersion(Guid.NewGuid(), "V" + i, DateTimeOffset.UtcNow, a.Snapshot.Measurements, a.Snapshot.Polyreference))));
    }
    [Fact]
    public async Task DifferentInputsAndUnselectedCandidatesNeverGetInventedDifferences()
    {
        var vm = await Create(); var a = vm.VersionA!; var otherVm = await Create(gain: 2); var b = otherVm.VersionA!;
        var c = new ModalVersionComparison(a, b); Assert.False(c.InputsMatch);
        var output = Path.Combine(directory, "different.csv"); await new ResultExportWriter().WriteFileAsync(output, ResultExport.PrepareVersionComparison(c, a.Modes[0].Key, b.Modes[0].Key));
        Assert.All(ExportCsv.Read(await File.ReadAllTextAsync(output)), r => { Assert.Equal("", r["frequency_delta_hz_b_minus_a"]); Assert.Equal("", r["error_delta_percentage_points"]); });
        output = Path.Combine(directory, "unpaired.csv"); await new ResultExportWriter().WriteFileAsync(output, ResultExport.PrepareVersionComparison(new(a, a), null, null));
        Assert.All(ExportCsv.Read(await File.ReadAllTextAsync(output)), r => Assert.Equal("", r["frequency_delta_hz_b_minus_a"]));
    }
    [Fact]
    public async Task PoleSelectionKeepsViewportAndCurveViewsUseComplexData()
    {
        var vm = await Create(); var plot = vm.PolyStabilityPlot!; var axis = plot.Axes.First(a => a.Position == AxisPosition.Bottom); axis.Zoom(90, 110);
        vm.PolyCandidate = vm.PolyCandidates.Last(); vm.PolyCandidates[0].Included = !vm.PolyCandidates[0].Included;
        ((OxyPlot.IPlotModel)plot).Update(true);
        Assert.Same(plot, vm.PolyStabilityPlot); Assert.Equal(90, axis.ActualMinimum); Assert.Equal(110, axis.ActualMaximum);
        vm.FocusPolyPoleCommand.Execute(null); ((OxyPlot.IPlotModel)plot).Update(true); Assert.NotEqual(90, axis.ActualMinimum);
        vm.ResetPolyZoomCommand.Execute(null); ((OxyPlot.IPlotModel)plot).Update(true); Assert.Equal(20, axis.ActualMinimum);
        vm.PolyCurve = "相位"; var value = vm.Polyreference!.Scan.Input.Values[0][0];
        Assert.Equal(value.Phase * 180 / Math.PI, ((LineSeries)vm.PolyFitPlot!.Series[0]).Points[0].Y, 10);
        vm.PolyCurve = "实部"; Assert.Equal(value.Real, ((LineSeries)vm.PolyFitPlot!.Series[0]).Points[0].Y);
        vm.SetPolyCursor(100); Assert.Single(vm.PolyFitPlot.Annotations); Assert.Single(vm.PolyResidualPlot!.Annotations); Assert.Contains("重构", vm.PolyCursorSummary);
        vm.PolyHighDegree = "3"; Assert.NotEmpty(vm.PolyInputError); Assert.False(vm.ScanPolyCommand.CanExecute(null));
        vm.PolyHighDegree = "8"; Assert.Empty(vm.PolyInputError); Assert.True(vm.ScanPolyCommand.CanExecute(null));
    }
    [Fact]
    public async Task HistoricalH1KeepsSourceAndCalibrationWhenCurrentMeasurementIsGone()
    {
        var transfer = new ModalTesting.Core.Signals.SignalTransferInput(SignalTransferFixture.Spectrum(), 70, 170);
        var item = new Measurement(new(Guid.NewGuid(), "H1", new("R", MeasurementDirection.PositiveZ), new("F", MeasurementDirection.PositiveZ)),
            new(transfer.Response, view: new(70, 170, CurveKind.Magnitude), signalTransfer: transfer));
        var input = new FrfMatrixInput([item], 70, 170, true);
        var scan = ModalTesting.Numerics.ModalFitting.PolyreferenceModalIdentifier.Scan(input, new(2, 8));
        var version = new ModalAnalysisVersion(Guid.NewGuid(), "历史 H1", DateTimeOffset.UtcNow, [item], new(scan));
        var blank = new Measurement(MeasurementDefinition.Unspecified(), new());
        await new ProjectStore().SaveFileAsync(FilePath, new ModalProject([blank], blank.Definition.Id, analysisVersions: [version]));
        var loaded = (await new ProjectStore().ReadFileAsync(FilePath)).AnalysisVersions.Single();
        Assert.Equal(version.InputIdentity, loaded.InputIdentity);
        Assert.Equal(transfer.Spectrum.Fingerprint, loaded.Snapshot.Measurements[0].Data.SignalTransfer!.Spectrum.Fingerprint);
        Assert.False(loaded.MatchesInputs([blank]));
    }
    [Fact]
    public async Task V24LoadsWithoutHistoryAndRequiresSaveAs()
    {
        var vm = await Create(); Assert.True(await vm.SaveProjectAsync(FilePath));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!; json["version"] = 24; json["polyreference"]?.AsObject().Remove("currentResult"); json["advancedSharedModal"]?.AsObject().Remove("currentResult"); json.AsObject().Remove("analysisVersions");
        json["workbench"]!["singleAnalysis"] = null; json["workbench"]!["commonMethod"] = null;
        var old = Path.Combine(directory, "v24.mtproj"); await File.WriteAllTextAsync(old, json.ToJsonString()); var bytes = await File.ReadAllBytesAsync(old);
        Assert.True(await vm.OpenProjectAsync(old), vm.ErrorMessage); Assert.Empty(vm.AnalysisVersions); Assert.True(vm.ProjectRequiresSaveAs); Assert.NotNull(vm.Polyreference);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory, "upgrade.mtproj"))); Assert.Equal(bytes, await File.ReadAllBytesAsync(old));
    }
    [Theory] [InlineData("version")] [InlineData("duplicate")] [InlineData("missing")] [InlineData("fingerprint")] [InlineData("name")]
    public async Task TamperedSnapshotsAreRejectedAtomically(string change)
    {
        var vm = await Create(); Assert.True(await vm.SaveProjectAsync(FilePath)); var original = vm.VersionA;
        var json = JsonNode.Parse(await File.ReadAllTextAsync(FilePath))!; var versions = json["analysisVersions"]!.AsArray();
        switch (change)
        {
            case "version": json["version"] = 24; break;
            case "duplicate": versions.Add(versions[0]!.DeepClone()); break;
            case "missing": versions[0]!["measurements"]!.AsArray().RemoveAt(0); break;
            case "fingerprint": versions[0]!["polyreference"]!["inputFingerprint"] = "wrong"; break;
            case "name": versions[0]!["name"] = ""; break;
        }
        var path = Path.Combine(directory, "bad.mtproj"); await File.WriteAllTextAsync(path, json.ToJsonString());
        Assert.False(await vm.OpenProjectAsync(path)); Assert.Same(original, vm.VersionA); Assert.False(vm.IsDirty);
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task DisplayRenameLoadsHistoricalCopyWithoutWeakeningPhysicalInputChecks(bool shared)
    {
        var vm = await Create(shared); var version = vm.VersionA!;
        var name = vm.CurrentMeasurement!.Name; vm.MeasurementSetup.Name = "仅改变显示名称";
        Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage); Assert.True(version.MatchesInputs(vm.CaptureProject().Measurements));
        Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage); Assert.Equal("仅改变显示名称", vm.CurrentMeasurement.Name);
        Assert.Equal(name, version.Snapshot.Measurements[0].Definition.Name);
        vm.AnalysisVersionName = "改名后"; Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage);
        Assert.Equal(version.InputIdentity, vm.VersionA!.InputIdentity);
        Assert.True(await vm.SaveProjectAsync(FilePath)); Assert.True(await vm.OpenProjectAsync(FilePath), vm.ErrorMessage);
        Assert.Equal(2, vm.AnalysisVersions.Count); Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage);
        vm.MeasurementSetup.ResponseDirection = MeasurementDirection.NegativeZ;
        Assert.True(vm.ApplyMeasurement()); Assert.False(vm.LoadAnalysisVersion());
        Assert.Contains("输入已改变", vm.ErrorMessage);
    }
    [Fact]
    public async Task SharedCurvesCursorFocusAndEarlyValidationMatchMatrixInteraction()
    {
        var vm = await Create(shared: true); var plot = vm.SharedAdvancedStabilityPlot!; var axis = plot.Axes.First(a => a.Position == AxisPosition.Bottom);
        axis.Zoom(70, 100); vm.SharedCandidate = vm.SharedAdvancedRows.Last(); vm.SharedAdvancedRows[0].Included = !vm.SharedAdvancedRows[0].Included;
        ((OxyPlot.IPlotModel)plot).Update(true); Assert.Same(plot, vm.SharedAdvancedStabilityPlot); Assert.Equal(70, axis.ActualMinimum);
        vm.FocusSharedPoleCommand.Execute(null); ((OxyPlot.IPlotModel)plot).Update(true); Assert.NotEqual(70, axis.ActualMinimum);
        vm.ResetSharedZoomCommand.Execute(null);
        var value = vm.AdvancedSharedModal!.Channels[0].Band[0].Value;
        foreach (var (choice, expected) in new[] { ("相位", value.Phase * 180 / Math.PI), ("实部", value.Real), ("虚部", value.Imaginary), ("幅值", value.Magnitude) })
        { vm.SharedCurve = choice; Assert.Equal(expected, ((LineSeries)vm.SharedAdvancedFitPlot!.Series[0]).Points[0].Y, 12); }
        vm.SetSharedCursor(100); Assert.Contains("重构", vm.SharedCursorSummary);
        Assert.Contains(vm.SharedAdvancedFitPlot!.Annotations, a => Equals(a.Tag, "shared-cursor"));
        Assert.Contains(vm.SharedAdvancedResidualPlot!.Annotations, a => Equals(a.Tag, "shared-cursor"));
        vm.SharedCandidate = vm.SharedAdvancedRows.First();
        Assert.DoesNotContain(vm.SharedAdvancedFitPlot.Annotations, a => Equals(a.Tag, "candidate-frequency"));
        Assert.Single(vm.SharedAdvancedFitPlot.Annotations, a => Equals(a.Tag, "shared-cursor"));
        var high = vm.SharedHighOrder; vm.SharedHighOrder = "3"; Assert.NotEmpty(vm.SharedInputError); Assert.False(vm.ScanSharedAdvancedCommand.CanExecute(null));
        vm.SharedHighOrder = high; Assert.Empty(vm.SharedInputError); Assert.True(vm.ScanSharedAdvancedCommand.CanExecute(null));
        vm.SharedMinimumMac = "wrong"; Assert.NotEmpty(vm.SharedInputError); Assert.False(vm.ScanSharedAdvancedCommand.CanExecute(null));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
