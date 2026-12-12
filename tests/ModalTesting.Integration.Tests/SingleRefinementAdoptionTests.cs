using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;
public sealed class SingleRefinementAdoptionTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("refinement-adoption-").FullName;
    private string ProjectPath => Path.Combine(directory, "single.mtproj");
    private async Task<MainWindowViewModel> Prepare(bool incomplete = false, bool imported = false)
    {
        var m = NoisySharedFixture.Create(.001)[1];
        if (imported)
        {
            var f = new FrequencyResponse(Enumerable.Range(0, 1001).Select(i =>
            {
                var hz = 10 + i * .49;
                return new FrfSample(hz, new Complex(1e-9, 0) + new[] { 100d, 200, 310 }.Aggregate(Complex.Zero, (v, n) => v + new FittedMode(n, .012, 1e-7).ResponseAt(hz)));
            }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "adoption ordinary FRF fixture");
            m = new(m.Definition, new(f, view: new(20, 400, CurveKind.Magnitude)));
        }
        await new ProjectStore().SaveFileAsync(ProjectPath, new([m], m.Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20";
        await vm.RunAnalysisAsync(); vm.SuggestAdvancedCommand.Execute(null);
        if (incomplete) foreach (var p in vm.AdvancedRows.Where(r => r.Included).Skip(1)) p.Included = false;
        await vm.ReconstructAdvancedAsync(); vm.SingleNoiseConfirmed = !imported;
        await vm.RefineSingleAsync(imported ? SharedRefinementWeighting.EqualChannel : SharedRefinementWeighting.H1OutputNoise);
        Assert.False(vm.HasError, vm.ErrorMessage); Assert.True(vm.HasSingleRefinement);
        vm.SelectSingleModalResult(SingleModalResultKind.Original);
        return vm;
    }
    [Fact]
    public async Task ExplicitAdoptionSynchronizesPlotExportVersionsAndRoundTripWithoutErasingEitherResult()
    {
        var vm = await Prepare(); var original = vm.AdvancedModal!; var refined = original.Refinement!;
        Assert.True(original.CanAdoptRefinement, original.RefinementAdoptionReason);
        Assert.False(original.RefinementAdopted); Assert.False(vm.ShowSingleRefinementComparison);
        Assert.Contains(vm.AnalysisResultPlot!.Series, s => s.Title=="原重构");
        vm.ExportAnalysisCommand.Execute(null); Assert.Equal(ExportContent.DynamicsParameters, vm.SelectedExportContent.Kind);
        vm.AnalysisVersionName = "未采用"; Assert.True(vm.SaveSingleAnalysisVersion()); var before = vm.VersionA!;
        vm.SingleCandidateNoiseConfirmed = true; vm.SingleNoiseConfirmed = false;
        Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage);
        Assert.True(vm.SingleCandidatePolicyPending); Assert.True(vm.SingleCandidateNoiseConfirmed); Assert.False(vm.SingleNoiseConfirmed);
        Assert.True(vm.IsDirty); Assert.True(vm.UseSingleReconstructionCommand.CanExecute(null));
        var primary = Assert.IsAssignableFrom<LineSeries>(vm.AnalysisResultPlot.Series.Single(s => s.Title == "复数精修"));
        Assert.Equal(refined.Samples[0].Select(s => s.Magnitude), primary.Points.Select(p => p.Y));
        vm.ExportAnalysisCommand.Execute(null); Assert.Equal(ExportContent.DynamicsParameters, vm.SelectedExportContent.Kind);
        var csv = Path.Combine(directory, "adopted.csv"); Assert.True(await vm.ExportResultsAsync(csv), vm.ErrorMessage);
        Assert.All(ExportCsv.Read(await File.ReadAllTextAsync(csv)), row => Assert.Equal("复数精修结果", row["结果来源"]));
        Assert.Equal(DynamicsResultSelection.Refinement, vm.SelectedDynamicsResult.Kind);
        vm.AnalysisVersionName = "已采用"; Assert.True(vm.SaveSingleAnalysisVersion()); var after = vm.VersionA!;
        Assert.False(before.Single!.RefinementAdopted); Assert.True(after.Single!.RefinementAdopted);
        Assert.Equal(original.SelectedPoles.Select(p => p.FrequencyHz), before.Modes.Select(p => p.FrequencyHz));
        Assert.Equal(refined.Data.Poles.Select(p => p.FrequencyHz), after.Modes.Select(p => p.FrequencyHz));
        Assert.Equal(original.RelativeError, before.Errors.Values.Single()); Assert.Equal(refined.RelativeErrors[0], after.Errors.Values.Single());
        var pair = new ModalVersionComparison(before, after);
        Assert.All(pair.SingleCurves(), row => { Assert.Equal(original.ResponseAt(row.FrequencyHz), row.A); Assert.Equal(refined.ResponseAt(0, row.FrequencyHz), row.B); });
        Assert.Equal(ExportContent.DynamicsParameters, vm.VersionExportContents[0].Kind);
        Assert.True(await vm.ExportAnalysisVersionAsync(Path.Combine(directory,"saved-adopted.csv"),vm.VersionExportContent),vm.ErrorMessage);
        var savedRows=ExportCsv.Read(await File.ReadAllTextAsync(Path.Combine(directory,"saved-adopted.csv")));
        Assert.All(savedRows,row=>Assert.Equal("复数精修结果",row["结果来源"]));
        Assert.Equal(refined.Data.Poles.Select(p=>p.FrequencyHz),savedRows.Select(row=>row.Number("固有频率 (Hz)")));
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.True(vm.AdvancedModal!.RefinementAdopted); Assert.False(vm.IsDirty);
        vm.VersionA = vm.AnalysisVersions[0]; Assert.True(vm.LoadAnalysisVersion()); Assert.False(vm.AdvancedModal.RefinementAdopted);
        vm.VersionA = vm.AnalysisVersions[1]; Assert.True(vm.LoadAnalysisVersion()); Assert.True(vm.AdvancedModal.RefinementAdopted);
        Assert.True(vm.SetSingleRefinementAdoption(false)); Assert.NotNull(vm.AdvancedModal.Refinement);
        Assert.Equal(JsonSerializer.Serialize(refined.Data), JsonSerializer.Serialize(vm.AdvancedModal.Refinement!.Data));
        vm.ExportAnalysisCommand.Execute(null); Assert.Equal(ExportContent.DynamicsParameters, vm.SelectedExportContent.Kind);
    }
    [Fact]
    public async Task CurrentParameterTableAndCsvFollowAdoptionAndReversionIncludingComplexResidues()
    {
        var vm = await Prepare(); var original = vm.AdvancedModal!; var refined = original.Refinement!;
        await Check(false);
        Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage); await Check(true);
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath)); await Check(true);
        Assert.True(vm.SetSingleRefinementAdoption(false)); await Check(false);
        Assert.Throws<ArgumentException>(() => ResultExport.Prepare(vm.CaptureProject(), new(ExportSource.ImportedFrf, ExportContent.CurrentParameters, ExportFormat.Csv)));
        async Task Check(bool adopted)
        {
            var tab = vm.SelectedTab;
            vm.EnglishDynamicsTable=true;
            var path = Path.Combine(directory, $"current-{Guid.NewGuid():N}.csv");
            Assert.True(await vm.ExportCurrentModalParametersAsync(path), vm.ErrorMessage); Assert.Equal(tab, vm.SelectedTab);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(path));
            Assert.Equal(vm.CurrentModalParameters.Count, rows.Count);
            for (var i = 0; i < rows.Count; i++)
            {
                var table = vm.CurrentModalParameters[i]; var csv = rows[i];
                Assert.Equal(adopted ? refined.Data.Poles[i].FrequencyHz : original.SelectedPoles[i].FrequencyHz, table.FrequencyHz);
                Assert.Equal(adopted ? refined.Data.Poles[i].DampingRatio : original.SelectedPoles[i].DampingRatio, table.DampingRatio);
                Assert.Equal(adopted ? refined.Data.Channels[0].Residues[i].Real : original.Selected[i].Real, table.ResidueReal);
                Assert.Equal(adopted ? refined.Data.Channels[0].Residues[i].Imaginary : original.Selected[i].Imaginary, table.ResidueImaginary);
                Assert.Equal(table.FrequencyHz, csv.Number("frequency_hz")); Assert.Equal(table.DampingPercent, 100*csv.Number("damping_ratio"));
                Assert.Equal(table.ResidueReal, csv.Number("residue_real_m_per_n_s")); Assert.Equal(table.ResidueImaginary, csv.Number("residue_imaginary_m_per_n_s"));
                Assert.Equal(adopted ? "refinement" : "original-identification", csv["result_origin"]);
            }
        }
    }
    [Fact]
    public async Task ReviewFailureRemainsInspectableButCannotBecomeDefaultOrBeForgedAsAdopted()
    {
        var vm = await Prepare(incomplete: true); var original = vm.AdvancedModal!;
        Assert.False(original.CanAdoptRefinement); Assert.False(vm.AdoptSingleRefinementCommand.CanExecute(null));
        Assert.False(vm.SetSingleRefinementAdoption(true)); Assert.Same(original, vm.AdvancedModal);
        Assert.Throws<ArgumentException>(() => original.WithRefinementAdoption(true, vm.CaptureProject().SelectedMeasurement.Data.SignalTransfer));
        vm.ShowSingleRefinementComparison = true;
        Assert.Contains(vm.AnalysisResultPlot!.Series, s => s.Title == "原重构");
        vm.ExportSingleRefinementCommand.Execute(null);
        var csv = Path.Combine(directory, "review.csv"); Assert.True(await vm.ExportResultsAsync(csv), vm.ErrorMessage);
        Assert.All(ExportCsv.Read(await File.ReadAllTextAsync(csv)), r => { Assert.Equal("复数精修结果", r["结果来源"]); Assert.Equal("需复核", r["复核状态"]); });
        Assert.False(vm.AdvancedModal!.RefinementAdopted);
        vm.ExportAnalysisCommand.Execute(null); Assert.Equal(ExportContent.DynamicsParameters, vm.SelectedExportContent.Kind);
    }
    [Fact]
    public async Task AdoptionSurvivesReviewAndCancellationButNewRefinementOrReconstructionRequiresNewDecision()
    {
        var vm = await Prepare(); Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage); var adopted = vm.AdvancedModal;
        await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel, new(true)); Assert.Same(adopted, vm.AdvancedModal);
        vm.AnalysisMinimum = "25"; Assert.False(vm.SetSingleRefinementAdoption(false)); vm.AnalysisMinimum = "20";
        var row = vm.AdvancedRows.First(r => r.Included); row.Included = false;
        Assert.False(vm.SetSingleRefinementAdoption(false)); row.Included = true;
        await vm.ReviewSingleCandidatesAsync(); Assert.True(vm.AdvancedModal!.RefinementAdopted);
        await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise); Assert.False(vm.AdvancedModal!.RefinementAdopted);
        Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage);
        await vm.ReconstructAdvancedAsync(); Assert.Null(vm.AdvancedModal!.Refinement); Assert.False(vm.AdvancedModal.RefinementAdopted);
    }
    [Fact]
    public async Task OrdinaryImportedFrfCanBeManuallyAdoptedWithoutInventingNoiseEvidence()
    {
        var vm = await Prepare(imported: true);
        Assert.True(vm.AdvancedModal!.CanAdoptRefinement, vm.SingleAdoptionDetail);
        Assert.Contains("噪声依据不完整", vm.SingleAdoptionDetail);
        Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage);
        Assert.All(vm.SingleReviewRows, r => Assert.Equal(RefinementReviewStatus.NoiseUnavailable, r.Evidence.Status));
    }
    [Fact]
    public async Task Version30KeepsRefinementButDoesNotInventAdoptionIncludingSnapshots()
    {
        var vm = await Prepare(); Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage);
        Assert.True(vm.SaveSingleAnalysisVersion()); Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var legacy=SharedModalRefiner.RefineSingle(vm.AdvancedModal!,vm.CaptureProject().SelectedMeasurement.Data.SignalTransfer,SharedRefinementWeighting.H1OutputNoise,true).Refinement!.Data;
        var node = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!; node["version"] = 30; RemoveCurrentResult(node);
        var options=new JsonSerializerOptions(JsonSerializerDefaults.Web);options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        node["measurements"]![0]!["advancedModal"]!["refinement"]=JsonSerializer.SerializeToNode(legacy,options);
        node["analysisVersions"]![0]!["measurements"]![0]!["advancedModal"]!["refinement"]=JsonSerializer.SerializeToNode(legacy,options);
        node["measurements"]![0]!["advancedModal"]!.AsObject().Remove("refinementAdopted");
        node["analysisVersions"]![0]!["measurements"]![0]!["advancedModal"]!.AsObject().Remove("refinementAdopted");
        await File.WriteAllTextAsync(ProjectPath, node.ToJsonString()); var bytes = await File.ReadAllBytesAsync(ProjectPath);
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage); Assert.True(vm.ProjectRequiresSaveAs);
        Assert.NotNull(vm.AdvancedModal!.Refinement); Assert.False(vm.AdvancedModal.RefinementAdopted);
        Assert.NotNull(vm.VersionA!.Single!.Refinement); Assert.False(vm.VersionA.Single.RefinementAdopted);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory, "upgraded.mtproj")), vm.ErrorMessage);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(ProjectPath));
    }
    [Theory]
    [InlineData(false, "legacy")] [InlineData(true, "legacy")]
    [InlineData(false, "missing")] [InlineData(true, "missing")]
    [InlineData(false, "boundary")] [InlineData(true, "boundary")]
    public async Task CorruptAdoptionCannotReplaceTheOpenProject(bool snapshot, string corruption)
    {
        var vm = await Prepare(); Assert.True(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage);
        Assert.True(vm.SaveSingleAnalysisVersion()); Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!;
        var current = json["measurements"]![0]!["advancedModal"]!;
        var history = json["analysisVersions"]![0]!["measurements"]![0]!["advancedModal"]!;
        var target = snapshot ? history : current;
        if (corruption == "legacy") { json["version"] = 30; RemoveCurrentResult(json); (snapshot ? current : history)["refinementAdopted"] = false; }
        else if (corruption == "missing") target["refinement"] = null;
        else target["refinement"]!["stop"] = "Boundary";
        var bad = Path.Combine(directory, "bad.mtproj"); await File.WriteAllTextAsync(bad, json.ToJsonString());
        var original = vm.AdvancedModal; var version = vm.VersionA;
        Assert.False(await vm.OpenProjectAsync(bad)); Assert.Same(original, vm.AdvancedModal); Assert.Same(version, vm.VersionA); Assert.False(vm.IsDirty);
    }
    public void Dispose() => Directory.Delete(directory, true);
    private static void RemoveCurrentResult(System.Text.Json.Nodes.JsonNode node)
    {
        if(node is System.Text.Json.Nodes.JsonObject obj) { obj.Remove("currentResult"); obj.Remove("singleAnalysis"); obj.Remove("commonMethod"); foreach(var child in obj.ToArray()) if(child.Value is not null) RemoveCurrentResult(child.Value); }
        else if(node is System.Text.Json.Nodes.JsonArray array) foreach(var child in array) if(child is not null) RemoveCurrentResult(child);
    }
}
