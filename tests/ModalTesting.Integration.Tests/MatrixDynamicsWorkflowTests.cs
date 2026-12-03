using System.IO;
using System.IO.Compression;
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

public sealed partial class MatrixDynamicsWorkflowTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("matrix-dynamics-").FullName;
    private string PathOf(string name)=>Path.Combine(directory,name);
    private async Task<MainWindowViewModel> Prepare(int modes=2,bool nonreciprocal=false)
    {
        await new ProjectStore().SaveFileAsync(PathOf("input.mtproj"),MatrixDynamicsFixture.Project(MatrixDynamicsFixture.Create(modes,nonreciprocal:nonreciprocal)));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")),vm.ErrorMessage);
        await vm.FitMatrixDynamicsAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.NotNull(vm.MatrixDynamics);return vm;
    }
    [Fact]
    public async Task EightModesSaveReopenVersionsAndAllFourExportedCurvesUseSameNormalization()
    {
        var vm=await Prepare(8);var fit=vm.MatrixDynamics!;
        var serialized=JsonSerializer.Serialize(fit.Data);
        Assert.True(vm.SaveAnalysisVersion(),vm.ErrorMessage);
        Assert.True(await vm.SaveProjectAsync(PathOf("fit.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("fit.mtproj")),vm.ErrorMessage);
        Assert.Equal(serialized,JsonSerializer.Serialize(vm.MatrixDynamics!.Data));Assert.False(vm.IsDirty);
        Assert.True(vm.MatrixDynamicsExpanded);
        Assert.NotNull(vm.VersionA!.Snapshot.Polyreference!.RealModal);
        Assert.True(vm.LoadAnalysisVersion(),vm.ErrorMessage);Assert.Equal(serialized,JsonSerializer.Serialize(vm.MatrixDynamics.Data));
        vm.ExportMatrixDynamicsCommand.Execute(null);
        Assert.Equal(ExportSource.PolyreferenceModes,vm.SelectedExportSource!.Kind);Assert.Equal(ExportContent.CommonParameters,vm.SelectedExportContent.Kind);
        Assert.True(vm.ShowDynamicsTableLanguage);Assert.False(vm.ShowStandardExportOptions);Assert.False(vm.CanGenerateReport);
        Assert.False(vm.CanChooseExportUnit);Assert.False(vm.CanEditExportRange);Assert.False(vm.IsDynamicsExport);
        Assert.True(await vm.ExportResultsAsync(PathOf("screen.csv")),vm.ErrorMessage);
        Assert.DoesNotContain(vm.ExportContents,c=>c.Kind==ExportContent.DynamicsPackage);
        await new ResultExportWriter().WriteFileAsync(PathOf("model.zip"),ResultExport.Prepare(vm.CaptureProject(),new(ExportSource.MatrixDynamics,ExportContent.DynamicsPackage,ExportFormat.Zip)));
        using(var zip=ZipFile.OpenRead(PathOf("model.zip")))
        {
            Assert.Equal(8,zip.Entries.Count);
            using var reader=new StreamReader(zip.GetEntry("parameters.csv")!.Open());var rows=ExportCsv.Read(await reader.ReadToEndAsync());
            Assert.Equal(8,rows.Count);Assert.True(rows[1].Number("phi_1")<0);
            using var json=JsonDocument.Parse(zip.GetEntry("model.json")!.Open());var root=json.RootElement;
            Assert.Equal(2,root.GetProperty("phi").GetArrayLength());Assert.Equal(8,root.GetProperty("phi")[0].GetArrayLength());
            using var curves=new StreamReader(zip.GetEntry("frf.csv")!.Open());var frfs=ExportCsv.Read(await curves.ReadToEndAsync());
            Assert.Equal(fit.Input.Frequencies.Count*4,frfs.Count);
            foreach(var row in frfs)
            {
                var i=(int)row.Number("response_index");var j=(int)row.Number("excitation_index");var s=new Complex(0,2*Math.PI*row.Number("frequency_hz"));
                var actual=new Complex(fit.Data.UpperResiduals[i*2+j],0)+fit.Data.LowerResiduals[i*2+j]/(s*s);
                foreach(var p in fit.Parameters) actual+=p.Shape[i]*p.Shape[j]/(p.MassKg!.Value*s*s+p.DampingNsPerM!.Value*s+p.StiffnessNPerM!.Value);
                Assert.InRange((actual-new Complex(row.Number("fitted_real"),row.Number("fitted_imaginary"))).Magnitude,0,1e-16);
            }
        }
        vm.SelectedExportContentKind=ExportContent.CommonParameters;
        Assert.True(vm.ShowDynamicsTableLanguage);
        Assert.True(await vm.ExportResultsAsync(PathOf("中文.csv")),vm.ErrorMessage);
        var chinese=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("中文.csv")));
        Assert.Equal(8,chinese.Count);Assert.True(chinese[0].Number("测点等效质量 kg")>0);Assert.Contains("振型分量 φ · P1 +Y",chinese[0].Keys);
        var prior=vm.MatrixDynamics;await vm.FitMatrixDynamicsAsync(new(true));Assert.Same(prior,vm.MatrixDynamics);
        await vm.ReconstructPolyreferenceAsync();Assert.False(vm.HasError,vm.ErrorMessage);Assert.Null(vm.MatrixDynamics);
        Assert.DoesNotContain(vm.ExportSources,s=>s.Kind==ExportSource.MatrixDynamics);
    }
    [Fact]
    public async Task ReviewFailureCanBeSavedAndExportedWithoutClaimingAcceptance()
    {
        var vm=await Prepare(nonreciprocal:true);Assert.True(vm.MatrixDynamics!.NeedsReview);
        vm.ExportMatrixDynamicsCommand.Execute(null);Assert.Contains("需复核",vm.ExportSummary);
        Assert.True(await vm.ExportResultsAsync(PathOf("review.csv")),vm.ErrorMessage);
        await new ResultExportWriter().WriteFileAsync(PathOf("review.zip"),ResultExport.Prepare(vm.CaptureProject(),new(ExportSource.MatrixDynamics,ExportContent.DynamicsPackage,ExportFormat.Zip)));
        using var zip=ZipFile.OpenRead(PathOf("review.zip"));using var json=JsonDocument.Parse(zip.GetEntry("model.json")!.Open());
        Assert.Equal("needs-review",json.RootElement.GetProperty("review_status").GetString());
    }
    [Fact]
    public async Task NamedVersionRebindsDisplayNamesButRejectsChangedScientificInput()
    {
        var vm=await Prepare();var project=vm.CaptureProject();var p=project.Polyreference!;
        var version=new ModalAnalysisVersion(Guid.NewGuid(),"耦合模型",DateTimeOffset.UtcNow,project.Measurements,p);
        var items=project.Measurements.Select(m=>new Measurement(new(m.Definition.Id,"重命名 "+m.Definition.Name,m.Definition.Response,m.Definition.Excitation),m.Data)).ToArray();
        Assert.True(version.MatchesInputs(items));var restored=ProjectStore.MaterializeVersion(version,items);
        Assert.NotEqual(p.Scan.Input.Fingerprint,restored.Polyreference!.Scan.Input.Fingerprint);
        Assert.Equal(restored.Polyreference.Scan.Input.Fingerprint,restored.Polyreference.RealModal!.Data.SourceFingerprint);
        Assert.Equal(p.RealModal!.Parameters.Select(r=>r.MassKg),restored.Polyreference.RealModal.Parameters.Select(r=>r.MassKg));
        var d=items[0].Definition;items[0]=new(new(d.Id,d.Name,new("Other",MeasurementDirection.PositiveX),d.Excitation),items[0].Data);
        Assert.False(version.MatchesInputs(items));Assert.Throws<ArgumentException>(()=>{ProjectStore.MaterializeVersion(version,items);});
    }
    [Theory][InlineData("version")][InlineData("fingerprint")][InlineData("key")][InlineData("asymmetry")]
    [InlineData("negative-anchor")][InlineData("unknown")][InlineData("missing-baseline")][InlineData("named-version")][InlineData("null-later-seed")]
    public async Task MalformedOrMisversionedModelsAreRejectedWithoutChangingOpenProject(string kind)
    {
        var vm=await Prepare();Assert.True(vm.SaveAnalysisVersion());Assert.True(await vm.SaveProjectAsync(PathOf("valid.mtproj")));
        var node=JsonNode.Parse(await File.ReadAllTextAsync(PathOf("valid.mtproj")))!;var model=node["polyreference"]!["realModal"]!;
        switch(kind)
        {
            case "version":node["version"]=34;break;
            case "fingerprint":model["sourceFingerprint"]="wrong";break;
            case "key":model["modes"]![0]!["poleKey"]="unknown";break;
            case "asymmetry":model["upperResiduals"]![1]=12;break;
            case "negative-anchor":model["modes"]![0]!["staticVector"]![0]=-1;break;
            case "unknown":model["fake"]=1;break;
            case "missing-baseline":node["polyreference"]!["reconstruction"]=null;break;
            case "named-version":node["version"]=34;node["polyreference"]!["realModal"]=null;break;
            case "null-later-seed":model["seeds"]![1]=null;break;
        }
        await File.WriteAllTextAsync(PathOf("invalid.mtproj"),node.ToJsonString());
        var original=vm.MatrixDynamics;Assert.False(await vm.OpenProjectAsync(PathOf("invalid.mtproj")));Assert.Same(original,vm.MatrixDynamics);
    }
    [Fact]
    public async Task PreviousProjectVersionWithoutNewModelOpensAndExportWritesAreAtomic()
    {
        var vm=await Prepare();var project=vm.CaptureProject();
        var export=ResultExport.Prepare(project,new(ExportSource.MatrixDynamics,ExportContent.DynamicsPackage,ExportFormat.Zip));
        var writer=new ResultExportWriter();await writer.WriteFileAsync(PathOf("keep.zip"),export);var old=await File.ReadAllBytesAsync(PathOf("keep.zip"));
        await Assert.ThrowsAsync<IOException>(()=>writer.WriteFileAsync(PathOf("keep.zip"),export));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>writer.WriteFileAsync(PathOf("keep.zip"),export,true,new(true)));
        Assert.Equal(old,await File.ReadAllBytesAsync(PathOf("keep.zip")));Assert.Empty(Directory.GetFiles(directory,"*.tmp"));
        Assert.Throws<ArgumentException>(()=>ResultExport.Prepare(project,new(ExportSource.MatrixDynamics,ExportContent.DynamicsParameters,ExportFormat.Csv,MinimumHz:20)));
        await new ProjectStore().SaveFileAsync(PathOf("old.mtproj"),MatrixDynamicsFixture.Project(MatrixDynamicsFixture.Create()));
        var json=JsonNode.Parse(await File.ReadAllTextAsync(PathOf("old.mtproj")))!;json["version"]=34;json["polyreference"]!.AsObject().Remove("currentResult");
        await File.WriteAllTextAsync(PathOf("old.mtproj"),json.ToJsonString());Assert.True(await vm.OpenProjectAsync(PathOf("old.mtproj")),vm.ErrorMessage);
        Assert.Null(vm.MatrixDynamics);Assert.True(vm.ProjectRequiresSaveAs);
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
