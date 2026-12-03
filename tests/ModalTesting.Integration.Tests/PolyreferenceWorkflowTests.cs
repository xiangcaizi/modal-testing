using System.IO;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed class PolyreferenceWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("poly-workflow-").FullName;
    private string ProjectPath => Path.Combine(directory, "matrix.mtproj");
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task RepeatedGroupsSelectWholeOrderPreserveSavedEvidenceAndExport(bool threeReferences)
    {
        var input = threeReferences ? PolyreferenceFixture.ThreeReferences(middleSpacing: 0) : PolyreferenceFixture.Create(secondHz: 100);
        await new ProjectStore().SaveFileAsync(ProjectPath, new(input.Measurements, input.Measurements[0].Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(ProjectPath));
        vm.CommonMethod = vm.CommonMethods[2]; vm.SharedMinimum = "20"; vm.SharedMaximum = "300"; vm.PolyHighDegree = "12"; vm.MatrixConditionsConfirmed = true;
        await vm.ScanPolyreferenceAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.NotEmpty(vm.PolyGroups);
        var g = vm.PolyGroups.First(g => g.Degree == 8); vm.PolyGroup = g;
        vm.SelectPolyGroupCommand.Execute(null); Assert.Equal(g.Members.Order(), vm.PolyCandidates.Where(p => p.Included).Select(p => p.Pole.Key).Order());
        vm.PolyGroup = vm.PolyGroups.First(p => p.Degree == 6); vm.SelectPolyGroupCommand.Execute(null);
        Assert.DoesNotContain(vm.PolyCandidates, r => r.Included && r.Pole.Degree == 8);
        vm.PolyGroup = g; vm.SelectPolyGroupCommand.Execute(null);
        if (threeReferences)
        {
            vm.SuggestPolyCommand.Execute(null); Assert.Equal(4, vm.PolyCandidates.Count(p => p.Included));
            Assert.Contains(vm.PolyGroups, p => p.Recommended);
        }
        else Assert.Contains("无区分力", vm.PolyGroupDetail);
        await vm.ReconstructPolyreferenceAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var evidence = vm.PolyGroups.Select(g => (g.Key, g.PreviousKey, g.SubspaceOverlap, g.ParticipationRank, g.StableTransitions)).ToArray();
        Assert.True(vm.SaveAnalysisVersion()); Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.Equal(evidence, vm.PolyGroups.Select(g => (g.Key, g.PreviousKey, g.SubspaceOverlap, g.ParticipationRank, g.StableTransitions)).ToArray());
        Assert.False(vm.IsDirty); Assert.True(vm.LoadAnalysisVersion(), vm.ErrorMessage);
        var csv = Path.Combine(directory, "groups.csv"); Assert.True(await vm.ExportAnalysisVersionAsync(csv, ExportContent.Stability));
        var rows = ExportCsv.Read(await File.ReadAllTextAsync(csv));
        Assert.Contains(rows, r => r["group_key"].Length > 0 && r["group_rank"] == "2");
        Assert.All(rows, r => Assert.Equal(PolyreferenceGroupAssessment.Algorithm, r["group_algorithm"]));
    }
    private async Task<MainWindowViewModel> Scan(bool reconstruct = false, double secondHz = 180, bool complexModes = false)
    {
        var input = PolyreferenceFixture.Create(count: 401, secondHz: secondHz, complexModes: complexModes);
        await new ProjectStore().SaveFileAsync(ProjectPath, new ModalProject(input.Measurements, input.Measurements[0].Definition.Id));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        vm.SelectedTab = 7; vm.CommonMethod = vm.CommonMethods[2]; vm.SharedMinimum = "20"; vm.SharedMaximum = "300"; vm.PolyHighDegree = "8";
        vm.MatrixConditionsConfirmed = true; Assert.True(vm.ScanPolyCommand.CanExecute(null));
        await vm.ScanPolyreferenceAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.NotNull(vm.Polyreference);
        if (reconstruct)
        {
            vm.SuggestPolyCommand.Execute(null); Assert.Equal(2, vm.PolyCandidates.Count(r => r.Included));
            await vm.ReconstructPolyreferenceAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.NotNull(vm.Polyreference.Reconstruction);
        }
        return vm;
    }
    [Fact]
    public async Task ScanAndJointFitRoundTripWithoutReidentificationAndExportActualInput()
    {
        var vm = await Scan(); Assert.True(await vm.SaveProjectAsync(ProjectPath), vm.ErrorMessage);
        var scan = vm.Polyreference!.Scan; Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.True(vm.UsePolyreference); Assert.Equal(7, vm.SelectedTab); Assert.Null(vm.Polyreference!.Reconstruction); Assert.False(vm.IsDirty);
        Assert.Equal(scan.Poles.Select(p => p.Key), vm.PolyCandidates.Select(r => r.Pole.Key).OrderBy(k => int.Parse(k.Split(':')[0])).ThenBy(k => int.Parse(k.Split(':')[1])));
        vm.ExportPolyCommand.Execute(null); Assert.Single(vm.ExportContents); Assert.False(vm.CanGenerateReport); Assert.False(vm.CanChooseExportUnit);
        await CheckExport(ExportContent.Stability);
        vm.SuggestPolyCommand.Execute(null); Assert.False(vm.IsDirty); Assert.Equal(2, vm.PolyCandidates.Count(r => r.Included));
        await vm.ReconstructPolyreferenceAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var fit = vm.Polyreference.Reconstruction!; Assert.All(fit.RelativeErrors, e => Assert.InRange(e!.Value, 0, .03));
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.Equal(fit.Selected.Select(p => p.Key), vm.PolyModes.Select(p => p.Key));
        for (var c = 0; c < fit.Samples.Count; c++) Assert.Equal(fit.Samples[c], vm.Polyreference!.Reconstruction!.Samples[c]);
        foreach (var content in new[] { ExportContent.Stability, ExportContent.Parameters, ExportContent.Shapes, ExportContent.Comparison }) await CheckExport(content);
        var copyPath = Path.Combine(directory, "copy.mtproj"); Assert.True(await vm.SaveProjectAsync(copyPath), vm.ErrorMessage);
        Assert.NotNull((await new ProjectStore().ReadFileAsync(copyPath)).Polyreference?.Reconstruction);

        async Task CheckExport(ExportContent content)
        {
            vm.ExportPolyCommand.Execute(null); vm.ShowExportDiagnostics=true; vm.SelectedExportContent = vm.ExportContents.Single(c => c.Kind == content);
            var path = Path.Combine(directory, content + "-" + Guid.NewGuid() + ".csv"); Assert.True(await vm.ExportResultsAsync(path), vm.ErrorMessage);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(path)); Assert.NotEmpty(rows);
            Assert.All(rows, r => { Assert.Equal(scan.Input.Fingerprint, r["input_fingerprint"]); Assert.Equal("300", r["maximum_hz"]); Assert.Contains("重复簇", r["warning"]); });
            if (content == ExportContent.Comparison)
            {
                Assert.Equal(scan.Input.Frequencies.Count * 6, rows.Count);
                Assert.Equal(scan.Input.Values[0][0].Real, rows[0].Number("input_real_m_per_n"), 12);
            }
            if (content == ExportContent.Parameters) Assert.Equal(12, rows.Count);
            if (content == ExportContent.Shapes) Assert.Equal(6, rows.Count);
        }
    }
    [Fact]
    public async Task DraftSelectionCancellationAndFailedRecalculationKeepSubmittedResult()
    {
        var vm = await Scan(true); Assert.True(await vm.SaveProjectAsync(ProjectPath)); var original = vm.Polyreference;
        var included = vm.PolyCandidates.First(r => r.Included); included.Included = false;
        Assert.False(vm.IsDirty); Assert.Equal(2, vm.PolyModes.Count); Assert.Contains("已选入 1", vm.PolySelectionSummary);
        vm.PolyFrequencyTolerance = "2"; vm.SharedMaximum = "250"; Assert.True(vm.PolySettingsChanged); Assert.Contains("已计算", vm.PolySettingsStatus);
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath)); Assert.False(vm.PolySettingsChanged);
        Assert.Equal("300", vm.SharedMaximum); Assert.Equal("1", vm.PolyFrequencyTolerance); Assert.Equal(2, vm.PolyCandidates.Count(r => r.Included));
        original = vm.Polyreference;
        await vm.ScanPolyreferenceAsync(new CancellationToken(true)); Assert.Same(original, vm.Polyreference); Assert.False(vm.IsDirty);
        await vm.ReconstructPolyreferenceAsync(new CancellationToken(true)); Assert.Same(original, vm.Polyreference); Assert.False(vm.IsDirty);
        vm.PolyHighDegree = "3"; await vm.ScanPolyreferenceAsync(); Assert.Same(original, vm.Polyreference); Assert.False(vm.IsDirty);
        vm.PolyHighDegree = "8"; var selected = vm.PolyCandidates.First(r => r.Included && r.Pole.PreviousIndex is not null).Pole;
        vm.PolyCandidates.Single(r => r.Pole.Key == $"{selected.Degree - 2}:{selected.PreviousIndex}").Included = true;
        Assert.False(vm.PolyCandidates.Single(r => r.Pole.Key == selected.Key).Included);
        Assert.Equal(2, vm.PolyCandidates.Count(r => r.Included));
        foreach (var row in vm.PolyCandidates) row.Included = false;
        await vm.ReconstructPolyreferenceAsync(); Assert.True(vm.HasError); Assert.Same(original, vm.Polyreference); Assert.False(vm.IsDirty);
        vm.CommonMethod = vm.CommonMethods[1]; Assert.True(vm.ShowSharedAdvanced); Assert.Same(original, vm.Polyreference);
        vm.CommonMethod = vm.CommonMethods[0]; Assert.True(vm.UseSharedLocal); Assert.Same(original, vm.Polyreference);
    }
    [Fact]
    public async Task SourceMutationInvalidatesOnlyAffectedResultsAndClearsConfirmation()
    {
        var vm = await Scan(true); var result = vm.Polyreference;
        Assert.True(vm.AddMeasurement()); Assert.Same(result, vm.Polyreference);
        Assert.True(vm.DeleteCurrentMeasurement(_ => true)); Assert.Same(result, vm.Polyreference);
        vm.SelectedMeasurement = vm.Measurements.Single(m => m.Id == result!.Scan.Input.Measurements[0].Definition.Id);
        Assert.True(vm.DeleteCurrentMeasurement(message => { Assert.Contains("pLSCF", message); return true; })); Assert.Null(vm.Polyreference); Assert.False(vm.MatrixConditionsConfirmed);
        vm = await Scan(); vm.MeasurementSetup.ResponsePoint = "Changed"; Assert.True(vm.ApplyMeasurement()); Assert.Null(vm.Polyreference); Assert.False(vm.MatrixConditionsConfirmed);
    }
    [Fact]
    public async Task RepeatedClusterRequiresManualSelectionAndSurvivesRoundTrip()
    {
        var vm = await Scan(secondHz: 100); vm.SuggestPolyCommand.Execute(null);
        Assert.All(vm.PolyCandidates.Where(r => r.Pole.RepeatedCluster), r => Assert.False(r.Included));
        foreach (var row in vm.PolyCandidates) row.Included = row.Pole.Degree == 8 && row.Pole.RepeatedCluster;
        Assert.Equal(2, vm.PolyCandidates.Count(r => r.Included)); await vm.ReconstructPolyreferenceAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        var fit = vm.Polyreference!.Reconstruction!; Assert.All(fit.RelativeErrors, e => Assert.InRange(e!.Value, 0, .001));
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        Assert.Equal(2, vm.PolyModes.Count); Assert.All(vm.PolyModes, p => Assert.True(p.RepeatedCluster));
        Assert.Contains("重复/近重复簇", vm.PolyCandidateDetail);
    }
    [Fact]
    public async Task ComplexParticipationAndOutputComponentsKeepTheirImaginaryParts()
    {
        var vm = await Scan(true, complexModes: true); var fit = vm.Polyreference!.Reconstruction!;
        Assert.Contains(fit.Selected.SelectMany(p => p.Participation), z => Math.Abs(z.Imaginary) > .01);
        Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage);
        var restored = vm.Polyreference!.Reconstruction!;
        for (var r = 0; r < fit.Components.Count; r++) Assert.Equal(fit.Components[r], restored.Components[r]);
        Assert.Equal(fit.Selected.SelectMany(p => p.Participation), restored.Selected.SelectMany(p => p.Participation));
    }
    [Fact]
    public async Task DefaultPageUsesPolyreferenceWhenNoSavedWorkbenchPositionExists()
    {
        var vm = await Scan(); var input = vm.Polyreference!.Scan.Input;
        await new ProjectStore().SaveFileAsync(ProjectPath, new ModalProject(input.Measurements, input.Measurements[0].Definition.Id, polyreference: vm.Polyreference));
        Assert.True(await vm.OpenProjectAsync(ProjectPath), vm.ErrorMessage); Assert.Equal(7, vm.SelectedTab);
        vm.SelectedTab = 4; Assert.True(await vm.SaveProjectAsync(ProjectPath)); Assert.True(await vm.OpenProjectAsync(ProjectPath));
        Assert.Equal(4, vm.SelectedTab); Assert.True(vm.UsePolyreference);
    }
    [Fact]
    public async Task OlderVersionRequiresSaveAsAndDoesNotInheritPreviousResult()
    {
        var vm = await Scan(true); Assert.True(await vm.SaveProjectAsync(ProjectPath));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!; json["version"] = 23; json.AsObject().Remove("polyreference");
        json["workbench"]!.AsObject().Remove("singleAnalysis"); json["workbench"]!.AsObject().Remove("commonMethod");
        var legacy = Path.Combine(directory, "legacy.mtproj"); await File.WriteAllTextAsync(legacy, json.ToJsonString()); var bytes = await File.ReadAllBytesAsync(legacy);
        Assert.True(await vm.OpenProjectAsync(legacy), vm.ErrorMessage); Assert.Null(vm.Polyreference); Assert.False(vm.UsePolyreference); Assert.True(vm.ProjectRequiresSaveAs);
        Assert.Equal("12", vm.PolyHighDegree); Assert.Empty(vm.PolyCandidates); Assert.Null(vm.PolyFitPlot);
        Assert.True(await vm.SaveProjectAsync(Path.Combine(directory, "upgrade.mtproj")), vm.ErrorMessage); Assert.Equal(bytes, await File.ReadAllBytesAsync(legacy));
    }
    [Theory]
    [InlineData("version")] [InlineData("algorithm")] [InlineData("fingerprint")] [InlineData("identity")] [InlineData("order")]
    [InlineData("participation")] [InlineData("residual")] [InlineData("repeat")] [InlineData("mac")] [InlineData("transitions")]
    [InlineData("previous")] [InlineData("selected")] [InlineData("duplicate")] [InlineData("component")] [InlineData("null")]
    public async Task InconsistentStoredEvidenceIsRejectedWithoutReplacingOpenProject(string mutation)
    {
        var vm = await Scan(true); Assert.True(await vm.SaveProjectAsync(ProjectPath)); var result = vm.Polyreference;
        var json = JsonNode.Parse(await File.ReadAllTextAsync(ProjectPath))!; var poly = json["polyreference"]!;
        var pole = poly["orders"]!.AsArray().SelectMany(o => o!["poles"]!.AsArray()).First(p => p!["previousIndex"] is not null)!;
        switch (mutation)
        {
            case "version": json["version"] = 23; break;
            case "algorithm": poly["algorithm"] = "unknown"; break;
            case "fingerprint": poly["inputFingerprint"] = "wrong"; break;
            case "identity": poly["measurementIds"]![0] = Guid.NewGuid(); break;
            case "order": var ids = poly["measurementIds"]!.AsArray(); var a = ids[0]!.DeepClone(); ids[0] = ids[1]!.DeepClone(); ids[1] = a; break;
            case "participation": pole["participation"]![0]!["real"] = 99; break;
            case "residual": pole["eigenpairResidual"] = .01; break;
            case "repeat": pole["repeatedCluster"] = true; break;
            case "mac": pole["participationMac"] = .5; break;
            case "transitions": pole["stableTransitions"] = 99; break;
            case "previous": pole["previousIndex"] = 99; break;
            case "selected": poly["reconstruction"]!["selectedKeys"]![0] = "99:99"; break;
            case "duplicate": poly["reconstruction"]!["selectedKeys"]![1] = poly["reconstruction"]!["selectedKeys"]![0]!.DeepClone(); break;
            case "component": poly["reconstruction"]!["components"]!.AsArray().RemoveAt(0); break;
            case "null": poly["orders"]![0]!["poles"] = null; break;
        }
        var bad = Path.Combine(directory, "bad.mtproj"); await File.WriteAllTextAsync(bad, json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => new ProjectStore().ReadFileAsync(bad));
        Assert.False(await vm.OpenProjectAsync(bad)); Assert.Same(result, vm.Polyreference); Assert.False(vm.IsDirty);
    }
    public void Dispose() => Directory.Delete(directory, true);
}
