using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class CommonCurrentWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("common-current-").FullName;
    private static readonly Lazy<ModalProject> SharedProject = new(() =>
    {
        var items = NoisySharedFixture.Create();
        var scan = AdvancedModalIdentifier.ScanShared(new(items, new(40, 300, 4, 20), true));
        var keys = NoisySharedFixture.Frequencies.Select(f => scan.Scan.Poles.MinBy(p => Math.Abs(p.FrequencyHz - f))!.Key).ToArray();
        var baseline = AdvancedModalIdentifier.ReconstructShared(scan, keys);
        var refined = SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.EqualChannel);
        return new(items, items[0].Definition.Id, advancedSharedModal: refined);
    });
    private static readonly Lazy<ModalProject> MatrixProject = new(() =>
    {
        var original = MatrixDynamicsFixture.Create(signed: true);
        var real = MatrixRealModalFitter.Fit(original.Reconstruction!);
        return MatrixDynamicsFixture.Project(new(original.Scan, original.Reconstruction, real.Data));
    });
    private string FilePath(string name) => Path.Combine(directory, name);
    private async Task<MainWindowViewModel> Open(bool matrix)
    {
        await new ProjectStore().SaveFileAsync(FilePath("input.mtproj"), matrix ? MatrixProject.Value : SharedProject.Value);
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath("input.mtproj")), vm.ErrorMessage);
        Assert.True(vm.HasCommonCurrent); Assert.Equal(2, vm.CommonWorkflowStep); return vm;
    }
    [Theory]
    [InlineData(false, CommonModalResultKind.Original)]
    [InlineData(false, CommonModalResultKind.ComplexRefinement)]
    [InlineData(true, CommonModalResultKind.Original)]
    [InlineData(true, CommonModalResultKind.RealModal)]
    public async Task TablePlotsSavedResultAndEveryExportRowAgree(bool matrix, CommonModalResultKind kind)
    {
        var vm = await Open(matrix); Assert.True(vm.SelectCommonResult(kind));
        var model = vm.CommonCurrent!; var savedModes = model.Modes.ToArray();
        var originalResult = matrix ? (object)vm.Polyreference!.Scan : vm.AdvancedSharedModal!.Scan;
        foreach (var channel in vm.CommonChannels)
        {
            vm.CommonChannel = channel;
            foreach (var curve in vm.PolyCurveChoices)
            {
                vm.CommonCurve = curve;
                var series = Assert.IsAssignableFrom<OxyPlot.Series.LineSeries>(vm.CommonFitPlot!.Series[1]);
                var expected = curve switch { "相位" => channel.Samples[10].Value.Phase * 180 / Math.PI, "实部" => channel.Samples[10].Value.Real, "虚部" => channel.Samples[10].Value.Imaginary, _ => channel.Samples[10].Magnitude };
                Assert.Equal(expected, series.Points[10].Y);
            }
        }
        Assert.True(await vm.SaveProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(FilePath("saved.mtproj")), vm.ErrorMessage);
        Assert.Equal(kind, vm.SelectedCommonResult.Kind); Assert.Equal(savedModes, vm.CommonModes); Assert.False(vm.IsDirty);
        Assert.True(vm.PrepareCommonExport()); Assert.Equal(ExportContent.CommonParameters, vm.SelectedExportContent.Kind);
        Assert.True(vm.ShowDynamicsTableLanguage); Assert.False(vm.ShowExportDiagnostics);
        Assert.DoesNotContain(vm.ExportContents, c => c.Kind == ExportContent.Stability);
        foreach (var content in new[] { ExportContent.CommonParameters, ExportContent.CommonCurves, ExportContent.CommonContributions, ExportContent.CommonShapes })
        {
            vm.SelectedExportContentKind = content;
            Assert.True(await vm.ExportResultsAsync(FilePath(content + ".csv")), vm.ErrorMessage);
            var rows = ExportCsv.Read(await File.ReadAllTextAsync(FilePath(content + ".csv")));
            Assert.NotEmpty(rows); Assert.All(rows, row => Assert.Equal(model.Label, row["结果来源"]));
            if (content == ExportContent.CommonParameters)
                foreach (var row in rows)
                {
                    var m = model.Modes[(int)row.Number("模态序号") - 1]; Assert.Equal(m.FrequencyHz, row.Number("频率 Hz")); Assert.Equal(m.DampingRatio, row.Number("阻尼比"));
                    if (kind == CommonModalResultKind.RealModal)
                    {
                        Assert.Equal(m.MassKg, row.Number("测点等效质量 kg")); Assert.Equal(m.DampingNsPerM, row.Number("阻尼系数 N·s/m")); Assert.Equal(m.StiffnessNPerM, row.Number("刚度 N/m"));
                        foreach (var c in model.Components.Where(c => c.Number == m.Number)) Assert.Equal(c.Real, row.Number("振型分量 φ · " + c.Response));
                    }
                }
            if (content == ExportContent.CommonCurves)
            {
                Assert.Equal(model.Channels.Sum(c => c.Input.Count), rows.Count);
                foreach (var row in rows)
                {
                    var c = model.Channels.Single(c => c.Definition.Id.ToString() == row["频响项标识"]); var f = row.Number("频率 Hz");
                    var expected = c.Samples.Single(s => s.FrequencyHz == f).Value;
                    Assert.Equal(expected.Real, row.Number("拟合实部 m/N")); Assert.Equal(expected.Imaginary, row.Number("拟合虚部 m/N"));
                    var input = c.Input.Single(s => s.FrequencyHz == f).Value;
                    Assert.Equal(input.Real - expected.Real, row.Number("残差实部 m/N"));
                }
            }
            if (content == ExportContent.CommonContributions)
                foreach (var c in model.Channels)
                {
                    var contributions = rows.Where(row => row["频响项标识"] == c.Definition.Id.ToString()).ToArray();
                    foreach (var sample in c.Samples.Where((_, i) => i % 37 == 0))
                    {
                        var s = new Complex(0, 2 * Math.PI * sample.FrequencyHz);
                        var h = new Complex(contributions[0].Number("高频残余 m/N"), 0) + contributions[0].Number("低频残余 1/kg") / (s * s);
                        foreach (var row in contributions)
                        {
                            var pole = new Complex(row.Number("极点实部 1/s"), row.Number("极点虚部 1/s"));
                            var residue = new Complex(row.Number("留数实部 m/(N·s)"), row.Number("留数虚部 m/(N·s)"));
                            h += residue / (s - pole) + Complex.Conjugate(residue) / (s - Complex.Conjugate(pole));
                        }
                        Assert.InRange((h - sample.Value).Magnitude, 0, 1e-16);
                    }
                }
        }
        Assert.False(vm.IsDirty); Assert.NotNull(originalResult);
    }
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task MultipleAnalysesReopenTheSelectedMethodAndItsBand(int method)
    {
        var s = SharedProject.Value; var p = MatrixProject.Value;
        var items = s.Measurements.Concat(p.Measurements).ToArray();
        await new ProjectStore().SaveFileAsync(FilePath("combined.mtproj"), new(items, items[0].Definition.Id, advancedSharedModal: s.AdvancedSharedModal, polyreference: p.Polyreference));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(FilePath("combined.mtproj")), vm.ErrorMessage);
        vm.CommonMethod = vm.CommonMethods[method]; vm.SelectCommonResult(method == 1 ? CommonModalResultKind.ComplexRefinement : CommonModalResultKind.RealModal);
        var selected = vm.CommonCurrent!; Assert.True(await vm.SaveProjectAsync(FilePath("combined-current.mtproj")));
        Assert.True(await vm.OpenProjectAsync(FilePath("combined-current.mtproj")), vm.ErrorMessage);
        Assert.Equal(method, vm.CommonMethod.Id); Assert.Equal(selected.Kind, vm.SelectedCommonResult.Kind); Assert.Equal(selected.Modes, vm.CommonModes);
        Assert.Equal(selected.MinimumHz, double.Parse(vm.SharedMinimum, System.Globalization.CultureInfo.InvariantCulture));
        Assert.False(vm.IsDirty);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportSelectionAndLanguageFollowTheSavedCurrentModel(bool matrix)
    {
        var vm = await Open(matrix); Assert.True(vm.PrepareCommonExport());
        vm.SelectedCommonExportResult = vm.CommonExportResults.Last(); Assert.NotEqual(CommonModalResultKind.Original, vm.CommonCurrent!.Kind);
        Assert.True(vm.IsDirty); var kind = vm.CommonCurrent.Kind;
        Assert.True(vm.SaveAnalysisVersion(), vm.ErrorMessage);
        Assert.Equal(kind, matrix ? vm.VersionA!.Snapshot.Polyreference!.CurrentResult : vm.VersionA!.Snapshot.AdvancedSharedModal!.CurrentResult);
        Assert.True(await vm.ExportResultsAsync(FilePath("zh.csv")), vm.ErrorMessage); vm.EnglishDynamicsTable = true;
        Assert.True(await vm.ExportResultsAsync(FilePath("en.csv")), vm.ErrorMessage);
        var zh = ExportCsv.Read(await File.ReadAllTextAsync(FilePath("zh.csv"))); var en = ExportCsv.Read(await File.ReadAllTextAsync(FilePath("en.csv")));
        Assert.Equal(zh.Select(r => r.Number("频率 Hz")), en.Select(r => r.Number("frequency_hz")));
        Assert.True(await vm.SaveProjectAsync(FilePath("export-selection.mtproj"))); Assert.True(await vm.OpenProjectAsync(FilePath("export-selection.mtproj")));
        Assert.Equal(kind, vm.CommonCurrent!.Kind); Assert.True(vm.PrepareCommonExport());
        vm.SelectedCommonExportResult = vm.CommonExportResults.First(); Assert.Equal(CommonModalResultKind.Original, vm.SelectedCommonResult.Kind);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SwitchingKeepsSelectionDraftAndCancellationRemovalAreLocal(bool matrix)
    {
        var vm = await Open(matrix); var scan = matrix ? (object)vm.Polyreference!.Scan : vm.AdvancedSharedModal!.Scan;
        if (matrix) vm.PolyCandidates[0].Included = !vm.PolyCandidates[0].Included;
        else vm.SharedAdvancedRows[0].Included = !vm.SharedAdvancedRows[0].Included;
        var draft = matrix ? vm.PolyCandidates.Select(c => c.Included).ToArray() : vm.SharedAdvancedRows.Select(c => c.Included).ToArray();
        Assert.True(vm.SelectCommonResult(matrix ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement));
        Assert.Equal(draft, matrix ? vm.PolyCandidates.Select(c => c.Included) : vm.SharedAdvancedRows.Select(c => c.Included));
        if (matrix) await vm.FitMatrixDynamicsAsync(new(true)); else await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel, new(true));
        Assert.Same(scan, matrix ? (object)vm.Polyreference!.Scan : vm.AdvancedSharedModal!.Scan);
        var selected = vm.SelectedCommonResult.Kind; Assert.NotEqual(CommonModalResultKind.Original, selected);
        vm.ClearCommonRefinementCommand.Execute(null); Assert.Equal(CommonModalResultKind.Original, vm.SelectedCommonResult.Kind);
        Assert.Single(vm.CommonResults); Assert.NotEmpty(vm.CommonModes);
        Assert.True(await vm.SaveProjectAsync(FilePath("removed.mtproj"))); Assert.True(await vm.OpenProjectAsync(FilePath("removed.mtproj")));
        Assert.Single(vm.CommonResults);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OldProjectDefaultsToOriginalAndInvalidCurrentResultCannotReplaceProject(bool matrix)
    {
        var vm = await Open(matrix); var node = JsonNode.Parse(await File.ReadAllTextAsync(FilePath("input.mtproj")))!;
        var result = node[matrix ? "polyreference" : "advancedSharedModal"]!.AsObject(); result.Remove("currentResult"); node["version"] = 38;
        await File.WriteAllTextAsync(FilePath("old.mtproj"), node.ToJsonString());
        Assert.True(await vm.OpenProjectAsync(FilePath("old.mtproj")), vm.ErrorMessage); Assert.Equal(CommonModalResultKind.Original, vm.SelectedCommonResult.Kind);
        var before = JsonSerializer.Serialize(vm.CommonModes);
        node["version"] = 39; result["currentResult"] = 99; await File.WriteAllTextAsync(FilePath("bad.mtproj"), node.ToJsonString());
        Assert.False(await vm.OpenProjectAsync(FilePath("bad.mtproj"))); Assert.Equal(before, JsonSerializer.Serialize(vm.CommonModes));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
