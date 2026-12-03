using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;
public sealed class SingleAnalysisVersionTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("single-versions-").FullName;
    private string ProjectPath => Path.Combine(directory, "single.mtproj");
    private async Task<MainWindowViewModel> Prepare(bool reconstruct = true)
    {
        var items = NoisySharedFixture.Create(.001);
        await new ProjectStore().SaveFileAsync(ProjectPath, new(items, items[1].Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20";
        await vm.RunAnalysisAsync();
        if (reconstruct) { vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync(); }
        Assert.False(vm.HasError, vm.ErrorMessage); vm.AnalysisVersionName = "严格 A"; Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage); return vm;
    }
    private async Task SaveNoiseVersion(MainWindowViewModel vm, bool refine = false)
    {
        vm.SingleCandidateNoiseConfirmed = true; await vm.ReviewSingleCandidatesAsync();
        if (refine) { vm.SingleNoiseConfirmed = true; await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise); Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage); }
        Assert.False(vm.HasError, vm.ErrorMessage); vm.AnalysisVersionName = "噪声 B"; Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
        vm.VersionA = vm.AnalysisVersions[0]; vm.VersionB = vm.AnalysisVersions[1];
    }
    [Fact]
    public async Task FrozenSnapshotRoundTripLoadCopyRenameAndDeletePreserveOtherMeasurements()
    {
        var vm = await Prepare(); await SaveNoiseVersion(vm, refine: true);
        var original = vm.VersionA!; var refined = vm.VersionB!;
        var evidence = JsonSerializer.Serialize(refined.Single!.CandidateReview!.Evidence);
        var refinement = JsonSerializer.Serialize(refined.Single.Refinement!.Data);
        Assert.Equal(2, vm.AnalysisVersions.Count); Assert.Null(original.Single!.Refinement);
        Assert.True(vm.SaveSingleAnalysisVersionCommand.CanExecute(null)); Assert.Contains(vm.VersionExportContents, x => x.Kind == ExportContent.Comparison);
        Assert.DoesNotContain(vm.VersionExportContents, x => x.Kind == ExportContent.Shapes);
        Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.False(vm.IsDirty); Assert.Equal(evidence, JsonSerializer.Serialize(vm.VersionB!.Single!.CandidateReview!.Evidence));
        Assert.Equal(refinement, JsonSerializer.Serialize(vm.VersionB.Single.Refinement!.Data));
        Assert.Equal(refined.InputIdentity, vm.VersionB.InputIdentity);
        var other = vm.Measurements.First(m => m.Id != refined.Snapshot.SelectedMeasurement.Definition.Id); vm.SelectedMeasurement = other;
        var otherData = vm.CaptureProject().SelectedMeasurement.Data;
        vm.VersionA = vm.AnalysisVersions[1]; Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage);
        Assert.Equal(2, vm.SelectedTab); Assert.Equal(refined.Snapshot.SelectedMeasurement.Definition.Id, vm.CurrentMeasurement!.Id);
        Assert.Equal(refinement, JsonSerializer.Serialize(vm.AdvancedModal!.Refinement!.Data));
        Assert.Equal(evidence, JsonSerializer.Serialize(vm.AdvancedModal.CandidateReview!.Evidence));
        var after = vm.CaptureProject().Measurements.Single(m => m.Definition.Id == other.Id).Data;
        Assert.Same(otherData.Frf, after.Frf); Assert.Same(otherData.SignalTransfer, after.SignalTransfer); Assert.Same(otherData.AdvancedModal, after.AdvancedModal); Assert.Equal(otherData.View, after.View);
        Assert.False(vm.SingleScanPending); Assert.False(vm.SingleCandidatePolicyPending); Assert.False(vm.SingleSelectionPending);
        Assert.Contains("副本", vm.AnalysisVersionName); Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
        vm.AnalysisVersionName = "复制重命名"; Assert.True(vm.RenameAnalysisVersion(), vm.ErrorMessage);
        var working = vm.AdvancedModal; Assert.True(vm.DeleteAnalysisVersion(_ => true)); Assert.Same(working, vm.AdvancedModal);
        Assert.Equal(2, vm.AnalysisVersions.Count); Assert.Equal(original.Id, vm.AnalysisVersions[0].Id);
    }
    [Fact]
    public async Task DraftSettingsAndCheckboxesNeverBecomeSavedResults()
    {
        var vm = await Prepare(); var original = vm.VersionA!;
        vm.AnalysisMinimum = "25"; vm.AdvancedHighOrder = "24"; vm.SingleCandidateNoiseConfirmed = true;
        vm.AdvancedRows.First(r => !r.Included).Included = true;
        vm.AnalysisVersionName = "有未提交设置"; Assert.True(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
        Assert.Equal(original.Single!.Options, vm.VersionA!.Single!.Options);
        Assert.Equal(original.Single.Selected, vm.VersionA.Single.Selected);
        Assert.False(vm.VersionA.Single.CandidateReview!.Data.Options.NoiseAssumptionsConfirmed);
        Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage); Assert.False(vm.SingleScanPending); Assert.False(vm.SingleSelectionPending); Assert.False(vm.SingleCandidatePolicyPending);
    }
    [Fact]
    public async Task SameScanPolicyComparisonShowsActualReasonsAndSelectionChanges()
    {
        var vm = await Prepare(); await SaveNoiseVersion(vm);
        var c = new ModalVersionComparison(vm.VersionA!, vm.VersionB!);
        Assert.True(c.SameSingleScan); Assert.True(c.CandidateChangesAvailable);
        var rows = c.CandidateChanges(); Assert.Contains(rows, r => r.StatusChanged); Assert.All(rows, r => Assert.False(r.SelectionChanged));
        foreach (var row in rows)
        {
            Assert.Equal(vm.VersionA!.Single!.CandidateReview!.Evidence.Single(e => e.PoleKey == row.Key).Reason, row.ReasonA);
            Assert.Equal(vm.VersionB!.Single!.CandidateReview!.Evidence.Single(e => e.PoleKey == row.Key).Reason, row.ReasonB);
        }
        Assert.All(vm.VersionCandidateRows, r => Assert.True(r.Changed)); vm.VersionChangesOnly = false; Assert.Equal(rows.Count, vm.VersionCandidateRows.Count);
        vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync(); vm.AnalysisVersionName = "噪声重构"; Assert.True(vm.SaveSingleAnalysisVersion());
        c = new(vm.AnalysisVersions[1], vm.AnalysisVersions[2]); Assert.Contains(c.CandidateChanges(), r => r.SelectionChanged); Assert.All(c.CandidateChanges(), r => Assert.False(r.StatusChanged));
        vm.VersionA = vm.AnalysisVersions[1]; vm.VersionB = vm.AnalysisVersions[1]; Assert.All(vm.VersionCandidateRows, r => Assert.False(r.Changed));
        vm.VersionChangesOnly = true; Assert.Empty(vm.VersionCandidateRows);
    }
    [Fact]
    public async Task CurvesAndCsvUseSavedComplexRefinementAndPreserveZoom()
    {
        var vm = await Prepare(); await SaveNoiseVersion(vm, refine: true); var a = vm.VersionA!; var b = vm.VersionB!;
        var c = new ModalVersionComparison(a, b); var curves = c.SingleCurves(); Assert.Equal(a.Single!.Band.Count, curves.Count);
        Assert.Equal(a.Single.Samples.Select(s => s.Value), curves.Select(r => r.A!.Value)); Assert.Equal(b.Single!.Refinement!.Samples[0].Select(s => s.Value), curves.Select(r => r.B!.Value));
        vm.VersionCurve = "相位"; Assert.Equal(curves.Select(r => r.B!.Value.Phase * 180 / Math.PI), ((LineSeries)vm.VersionReconstructionPlot!.Series[2]).Points.Select(p => p.Y));
        Assert.Equal(curves.Select(r => (r.Input - r.B!.Value).Magnitude), ((LineSeries)vm.VersionResidualPlot!.Series[1]).Points.Select(p => p.Y));
        var plot = vm.VersionReconstructionPlot; var axis = plot.Axes.First(a => a.Position == AxisPosition.Bottom); axis.Zoom(90, 110);
        vm.VersionModeA = vm.VersionAModes[0]; vm.VersionModeB = vm.VersionBModes[0]; Assert.Contains("频率差", vm.VersionPairSummary);
        var path = Path.Combine(directory, "curves.csv"); Assert.True(await vm.ExportSingleVersionComparisonAsync(path, false), vm.ErrorMessage);
        Assert.Same(plot, vm.VersionReconstructionPlot); ((IPlotModel)plot).Update(true); Assert.Equal(90, axis.ActualMinimum);
        var csv = ExportCsv.Read(await File.ReadAllTextAsync(path)); Assert.Equal(curves.Count, csv.Count);
        Assert.Equal(curves[7].B!.Value.Real, csv[7].Number("b_real")); Assert.Equal((curves[7].Input - curves[7].A!.Value).Imaginary, csv[7].Number("a_residual_imaginary"));
        Assert.Equal(b.InputIdentity, csv[0]["input_b"]); Assert.Equal("m/N", csv[0]["response_unit"]);
        path = Path.Combine(directory, "candidates.csv"); Assert.True(await vm.ExportSingleVersionComparisonAsync(path, true), vm.ErrorMessage);
        csv = ExportCsv.Read(await File.ReadAllTextAsync(path)); Assert.Equal(c.CandidateChanges().Count, csv.Count); Assert.Equal("true", csv[0]["policy_noise_confirmed_b"]);
        Assert.Contains(csv, r => r["status_changed"] == "true"); Assert.Equal(c.CandidateChanges()[0].ReasonB, csv[0]["reason_b"]);
        foreach (var content in vm.VersionExportContents) Assert.True(await vm.ExportAnalysisVersionAsync(Path.Combine(directory, content.Kind + ".csv"), content.Kind), vm.ErrorMessage);
        vm.VersionA = b; Assert.Contains(vm.VersionExportContents, r => r.Kind == ExportContent.RefinementParameters);
    }
    [Fact]
    public async Task DifferentBandsNeverExtrapolateOrInferCandidatePairs()
    {
        var vm = await Prepare(); var a = vm.VersionA!; vm.AnalysisMinimum = "25"; vm.AnalysisMaximum = "230";
        await vm.RunAnalysisAsync(); vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync();
        Assert.False(vm.HasError, vm.ErrorMessage); vm.AnalysisVersionName = "窄频段"; Assert.True(vm.SaveSingleAnalysisVersion()); var b = vm.VersionA!;
        var c = new ModalVersionComparison(a, b); Assert.True(c.SingleCurvesAvailable); Assert.False(c.SameSingleScan); Assert.False(c.ErrorsComparable);
        Assert.All(c.SingleCurves().Where(r => r.FrequencyHz < 25 || r.FrequencyHz > 230), r => Assert.Null(r.B));
        Assert.Throws<ArgumentException>(() => c.CandidateChanges()); Assert.All(vm.VersionErrorRows, r => Assert.Null(r.DeltaPoints));
        var path = Path.Combine(directory, "bands.csv"); await new ResultExportWriter().WriteFileAsync(path, ResultExport.PrepareSingleVersionCurves(c));
        Assert.All(ExportCsv.Read(await File.ReadAllTextAsync(path)).Where(r => r.Number("frequency_hz") < 25 || r.Number("frequency_hz") > 230), r => { Assert.Equal("false", r["b_available"]); Assert.Equal("", r["b_real"]); });
        Assert.False(await vm.ExportSingleVersionComparisonAsync(Path.Combine(directory, "blocked.csv"), true)); Assert.False(File.Exists(Path.Combine(directory, "blocked.csv")));
    }
    [Fact]
    public async Task ScanOnlyHistoryAndLegacyReviewCanBeComparedWithoutInventingCurves()
    {
        var vm = await Prepare(false); await SaveNoiseVersion(vm); var c = new ModalVersionComparison(vm.VersionA!, vm.VersionB!);
        Assert.True(c.CandidateChangesAvailable); Assert.False(c.SingleCurvesAvailable); Assert.Null(vm.VersionPlot);
        Assert.Single(vm.VersionExportContents); Assert.Throws<ArgumentException>(() => c.SingleCurves());
        var m = vm.VersionA!.Snapshot.SelectedMeasurement; var r = m.Data.AdvancedModal!;
        var legacy = new AdvancedModalResult(r.Input, r.Options, r.Orders);
        var item = new Measurement(m.Definition, new(r.Input, view: m.Data.View, signalTransfer: m.Data.SignalTransfer, advancedModal: legacy));
        var old = new ModalAnalysisVersion(Guid.NewGuid(), "旧扫描", DateTimeOffset.UtcNow, [item], singleMeasurementId: item.Definition.Id);
        c = new(old, vm.VersionA); Assert.True(c.CandidateChangesAvailable); Assert.All(c.CandidateChanges(), r => Assert.Contains("旧规则", r.StatusA));
    }
    [Fact]
    public async Task DifferentSavedEstimatesBlockPolicyOnlyAttribution()
    {
        var vm = await Prepare(); var a = vm.VersionA!; var m = a.Snapshot.SelectedMeasurement; var r = m.Data.AdvancedModal!;
        var review = r.CandidateReview!.Data;
        var estimates = review.Estimates.Select(e => e.Residues.Count == 0 ? e : e with { Residues = e.Residues.Select(x => x with { Real = x.Real * 1.001 }).ToArray() }).ToArray();
        var changed = new AdvancedModalResult(r.Input, r.Options, r.Orders, r.Selected, r.UpperResidual, r.LowerResidual, transfer: m.Data.SignalTransfer, candidateReview: review with { Estimates = estimates });
        var item = new Measurement(m.Definition, new(r.Input, view: m.Data.View, signalTransfer: m.Data.SignalTransfer, advancedModal: changed));
        var b = new ModalAnalysisVersion(Guid.NewGuid(), "估计不同", DateTimeOffset.UtcNow, [item], singleMeasurementId: item.Definition.Id);
        var c = new ModalVersionComparison(a, b); Assert.True(c.SameSingleScan); Assert.False(c.CandidateChangesAvailable); Assert.Contains("逐阶估计不同", c.CandidateComparisonStatus);
    }
    [Fact]
    public async Task DisplayRenameLoadsButPhysicalChangesAndDeletionKeepHistoryReadOnly()
    {
        var vm = await Prepare(); var a = vm.VersionA!; vm.MeasurementSetup.Name = "新的显示名称"; Assert.True(vm.ApplyMeasurement(), vm.ErrorMessage);
        Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage); Assert.Equal("新的显示名称", vm.CurrentMeasurement!.Name);
        vm.MeasurementSetup.ResponsePoint = "Changed"; Assert.True(vm.ApplyMeasurement()); var working = vm.AdvancedModal; Assert.False(vm.LoadAnalysisVersion());
        Assert.Same(working, vm.AdvancedModal); Assert.Single(vm.AnalysisVersions); Assert.True(vm.DeleteCurrentMeasurement(_ => true));
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.False(vm.LoadAnalysisVersion()); Assert.Equal(a.InputIdentity, vm.VersionA!.InputIdentity);
        Assert.True(await vm.ExportAnalysisVersionAsync(Path.Combine(directory, "history.csv"), ExportContent.Comparison), vm.ErrorMessage);
    }
    [Theory] [InlineData("source")] [InlineData("unit")] [InlineData("id")]
    public async Task DifferentInputIdentityBlocksCurveAndCandidateOverlay(string kind)
    {
        var vm = await Prepare(false); var a = vm.VersionA!; var m = a.Snapshot.SelectedMeasurement; var r = m.Data.AdvancedModal!;
        var input = new FrequencyResponse(r.Input.Samples, kind == "unit" ? ModalTesting.Core.Units.FrfUnit.MillimetresPerNewton : r.Input.SourceUnit, r.Input.UnitOrigin, kind == "source" ? "different-source" : r.Input.Source);
        var scan = new AdvancedModalResult(input, r.Options, r.Orders);
        var definition = kind == "id" ? new MeasurementDefinition(Guid.NewGuid(), m.Definition.Name, m.Definition.Response, m.Definition.Excitation) : m.Definition;
        var item = new Measurement(definition, new(input, view: m.Data.View, advancedModal: scan));
        var baseline = new Measurement(m.Definition, new(r.Input, view: m.Data.View, advancedModal: new(r.Input, r.Options, r.Orders)));
        a = new(Guid.NewGuid(), "无 H1 基准", DateTimeOffset.UtcNow, [baseline], singleMeasurementId: baseline.Definition.Id);
        var b = new ModalAnalysisVersion(Guid.NewGuid(), "不同输入", DateTimeOffset.UtcNow, [item], singleMeasurementId: item.Definition.Id);
        var c = new ModalVersionComparison(a, b); Assert.False(c.InputsMatch); Assert.False(c.SingleCurvesAvailable); Assert.False(c.CandidateChangesAvailable);
        Assert.Throws<ArgumentException>(() => ResultExport.PrepareSingleVersionCurves(c));
    }
    [Theory] [InlineData("version")] [InlineData("id")] [InlineData("missingAdvanced")] [InlineData("missingSingleId")] [InlineData("algorithm")] [InlineData("reviewSource")] [InlineData("confirmation")] [InlineData("duplicate")] [InlineData("empty")]
    public async Task CorruptSingleSnapshotsAreRejectedBeforeReplacingCurrentState(string kind)
    {
        var vm = await Prepare(); Assert.True(await vm.SaveProjectAsync(ProjectPath)); var a = vm.VersionA;
        var json = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!; var versions = json["analysisVersions"]!.AsArray(); var v = versions[0]!; var scan = v["measurements"]![0]!["advancedModal"]!;
        switch (kind)
        {
            case "version": json["version"] = 29; RemoveCurrentResult(json); break;
            case "id": v["singleMeasurementId"] = Guid.NewGuid(); break;
            case "missingAdvanced": v["measurements"]![0]!.AsObject().Remove("advancedModal"); break;
            case "missingSingleId": v.AsObject().Remove("singleMeasurementId"); break;
            case "algorithm": scan["candidateReview"]!["options"]!["algorithm"] = "invalid"; break;
            case "reviewSource": scan["candidateReview"]!["noiseSourceFingerprint"] = "invalid"; break;
            case "confirmation": scan["candidateReview"]!["options"]!.AsObject().Remove("noiseAssumptionsConfirmed"); break;
            case "duplicate": versions.Add(v.DeepClone()); break;
            case "empty": v["measurements"]!.AsArray().Clear(); break;
        }
        var bad = Path.Combine(directory, "bad.mtproj"); await File.WriteAllTextAsync(bad, json.ToJsonString());
        var before = vm.AdvancedModal; Assert.False(await vm.OpenProjectAsync(bad)); Assert.Same(a, vm.VersionA); Assert.Same(before, vm.AdvancedModal); Assert.False(vm.IsDirty);
    }
    [Fact]
    public async Task Version29ReopensWithoutHistoryAndRequiresSaveAs()
    {
        var vm = await Prepare(); Assert.True(await vm.SaveProjectAsync(ProjectPath)); var json = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;
        json["version"] = 29; RemoveCurrentResult(json); json.AsObject().Remove("analysisVersions"); await File.WriteAllTextAsync(ProjectPath, json.ToJsonString()); var original = await File.ReadAllBytesAsync(ProjectPath);
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage); Assert.True(vm.ProjectRequiresSaveAs); Assert.Empty(vm.AnalysisVersions); Assert.NotNull(vm.AdvancedModal!.CandidateReview);
        Assert.True(vm.SaveSingleAnalysisVersion()); Assert.True(await vm.SaveProjectAsync(Path.Combine(directory, "upgrade.mtproj")), vm.ErrorMessage); Assert.Equal(original, await File.ReadAllBytesAsync(ProjectPath));
    }
    public void Dispose() => Directory.Delete(directory, true);
    private static void RemoveCurrentResult(System.Text.Json.Nodes.JsonNode node)
    {
        if(node is System.Text.Json.Nodes.JsonObject obj) { obj.Remove("currentResult"); obj.Remove("singleAnalysis"); obj.Remove("commonMethod"); foreach(var child in obj.ToArray()) if(child.Value is not null) RemoveCurrentResult(child.Value); }
        else if(node is System.Text.Json.Nodes.JsonArray array) foreach(var child in array) if(child is not null) RemoveCurrentResult(child);
    }
}
