using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Storage.Tests;

public sealed class DynamicsExportTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("dynamics-export-").FullName;
    private static ModalProject Fixture(string kind = "direct")
    {
        const double f = 40, z = .03, mass = 2;
        var w = 2 * Math.PI * f; var wd = w * Math.Sqrt(1-z*z);
        var r = new Complex(kind == "complex" ? 1e-4 : 0, (kind == "negative" ? 1 : -1) / (2 * mass * wd));
        var p = new Complex(-z*w, wd);
        var frf = new FrequencyResponse(Enumerable.Range(0,161).Select(i =>
        {
            var hz = 10+i*.5; var s = new Complex(0,2*Math.PI*hz);
            return new FrfSample(hz, r/(s-p)+Complex.Conjugate(r)/(s-Complex.Conjugate(p))+1e-9+2e-5/(s*s));
        }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "analytic mass oscillator");
        var pole = new ModalPole(2,0,f,z,PoleStability.New,0,null,null,null);
        var result = new AdvancedModalResult(frf,new(10,90,2,6),[new(2,2,0,null,[pole]),new(4,4,0,null,[]),new(6,6,0,null,[])],
            [new(pole.Key,r.Real,r.Imaginary)],1e-9,2e-5);
        var response = new MeasurementPoint("P1", MeasurementDirection.PositiveX,0,0,0);
        var excitation = kind switch
        {
            "cross" => response with { Code="P2" },
            "unknown" => response with { Direction=MeasurementDirection.Unknown },
            "opposite" => response with { Direction=MeasurementDirection.NegativeX },
            "coordinate" => response with { XMetres=1 },
            _ => response
        };
        var definition = new MeasurementDefinition(Guid.NewGuid(),"中文点 · oscillator",response,excitation);
        return new([new(definition,new(frf,view:new(10,90,CurveKind.Magnitude),advancedModal:result))],definition.Id);
    }
    [Fact]
    public async Task DrivingPointRealModePreservesReceptanceAndRecoversPointNormalizedMassStiffnessDamping()
    {
        var project = Fixture(); var result = ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsParameters,ExportFormat.Csv));
        var model=result.Dynamics!;var mode=Assert.Single(model.Modes);
        Assert.Equal(2,mode.EffectiveMassKg!.Value,12);
        Assert.Equal(2*Math.Pow(2*Math.PI*40,2),mode.EffectiveStiffnessNPerM!.Value,7);
        Assert.Equal(2*.03*2*2*Math.PI*40,mode.EffectiveDampingNsPerM!.Value,10);
        foreach(var point in model.Measured)
        {
            var w=2*Math.PI*point.FrequencyHz;
            var independent=1/new Complex(mode.EffectiveStiffnessNPerM.Value-2*w*w,mode.EffectiveDampingNsPerM.Value*w)+1e-9-2e-5/(w*w);
            Assert.InRange((model.ResponseAt(point.FrequencyHz)-independent).Magnitude,0,1e-18);
        }
        var path=Path.Combine(directory,"params.csv");await new ResultExportWriter().WriteFileAsync(path,result);
        var row=Assert.Single(ExportCsv.Read(await File.ReadAllTextAsync(path)));
        Assert.Equal(.03,row.Number("damping_ratio"));Assert.Equal("original-identification",row["result_origin"]);
        Assert.Equal("可换算",row["conversion_status"]);Assert.Equal(2,row.Number("equivalent_mass_kg"),12);
    }
    [Theory]
    [InlineData("cross","point-or-direction-not-driving-point")]
    [InlineData("unknown","point-or-direction-not-driving-point")]
    [InlineData("opposite","point-or-direction-not-driving-point")]
    [InlineData("coordinate","point-or-direction-not-driving-point")]
    [InlineData("complex","complex-mode")]
    [InlineData("negative","nonpositive-modal-coefficient")]
    public async Task UnsupportedPhysicalConversionLeavesNullsAndPreservesTheFullComplexModel(string kind,string status)
    {
        var export=ResultExport.Prepare(Fixture(kind),new(ExportSource.AdvancedModes,ExportContent.DynamicsParameters,ExportFormat.Csv));
        var d=export.Dynamics!;var m=Assert.Single(d.Modes);
        Assert.Null(m.EffectiveMassKg);Assert.Null(m.EffectiveStiffnessNPerM);Assert.Null(m.EffectiveDampingNsPerM);Assert.Equal(status,m.PhysicalParameterStatus);
        Assert.All(d.Fitted,s=>Assert.InRange((s.Value-d.ResponseAt(s.FrequencyHz)).Magnitude,0,1e-18));
        var path=Path.Combine(directory,"params.csv");await new ResultExportWriter().WriteFileAsync(path,export);
        var row=Assert.Single(ExportCsv.Read(await File.ReadAllTextAsync(path)));
        if(kind=="complex") { Assert.Equal("",row["equivalent_mass_kg"]);Assert.Contains("复数留数",row["conversion_status"]); }
        else Assert.Equal(kind=="negative"?-2:2,row.Number("equivalent_mass_kg"),12);
    }
    [Fact]
    public async Task PackageIsSelfContainedAndAtomicAndIncludesOnlyTheChosenModel()
    {
        var project=Fixture();var export=ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsPackage,ExportFormat.Zip));
        var path=Path.Combine(directory,"model.zip");var writer=new ResultExportWriter();await writer.WriteFileAsync(path,export);
        using(var zip=ZipFile.OpenRead(path))
        {
            Assert.Equal(new[]{"README.txt","frf.csv","model.json","parameters.csv","reconstruct.py","reconstruct_model.m","模态参数.csv","频响曲线.csv"}.Order(StringComparer.Ordinal),zip.Entries.Select(e=>e.FullName).Order(StringComparer.Ordinal));
            using var json=JsonDocument.Parse(zip.GetEntry("model.json")!.Open());var root=json.RootElement;
            Assert.Equal("modal-dynamics-v1",root.GetProperty("schema").GetString());Assert.Equal("original-identification",root.GetProperty("result_origin").GetString());
            Assert.Equal("PositiveX",root.GetProperty("excitation").GetProperty("direction").GetString());
            Assert.Equal(2,root.GetProperty("modes")[0].GetProperty("effective_mass_kg").GetDouble(),12);
            foreach(var name in new[]{"reconstruct.py","reconstruct_model.m"}) Assert.True(zip.GetEntry(name)!.Length>1000);
        }
        var before=await File.ReadAllBytesAsync(path);
        await Assert.ThrowsAsync<IOException>(()=>writer.WriteFileAsync(path,export));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>writer.WriteFileAsync(path,export,true,new CancellationToken(true)));
        Assert.Equal(before,await File.ReadAllBytesAsync(path));Assert.Single(Directory.GetFiles(directory));
        Assert.Throws<ArgumentException>(()=>ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsPackage,ExportFormat.Csv)));
        Assert.Throws<ArgumentException>(()=>ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsParameters,ExportFormat.Csv,ResultSelection:DynamicsResultSelection.Refinement)));
        Assert.Throws<ArgumentException>(()=>ResultExport.Prepare(project,new(ExportSource.ImportedFrf,ExportContent.Curve,ExportFormat.Zip)));
        Assert.Throws<ArgumentException>(()=>ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsParameters,ExportFormat.Csv,ResultSelection:(DynamicsResultSelection)99)));
    }
    public void Dispose()=>Directory.Delete(directory,true);

    [Theory][InlineData("direct")][InlineData("cross")][InlineData("complex")]
    public async Task ChineseTablesPreserveNumbersExplainMissingMassAndRetainMachinePackage(string kind)
    {
        var project=Fixture(kind);
        var csv=ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsParameters,ExportFormat.Csv,TableLanguage:DynamicsTableLanguage.Chinese));
        var path=Path.Combine(directory,"中文.csv");await new ResultExportWriter().WriteFileAsync(path,csv);
        Assert.True((await File.ReadAllBytesAsync(path)).Take(3).SequenceEqual(new byte[]{0xef,0xbb,0xbf}));
        var row=Assert.Single(ExportCsv.Read(await File.ReadAllTextAsync(path)));
        Assert.Equal(40,row.Number("固有频率 (Hz)"));Assert.Equal(.03,row.Number("阻尼比 (无量纲)"));
        Assert.Equal("原识别结果",row["结果来源"]);Assert.Equal("正 X",row["响应方向"]);
        if(kind!="complex") Assert.Equal(2,row.Number("等效质量 m (kg)"),12);
        else { Assert.Equal("",row["等效质量 m (kg)"]);Assert.Contains("复数留数",row["换算状态"]); }
        if(kind=="cross") Assert.Contains("传递",row["参数含义"]);
        var packagePath=Path.Combine(directory,"双语.zip");
        await new ResultExportWriter().WriteFileAsync(packagePath,ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsPackage,ExportFormat.Zip)));
        using var zip=ZipFile.OpenRead(packagePath);
        using var chineseReader=new StreamReader(zip.GetEntry("模态参数.csv")!.Open());using var englishReader=new StreamReader(zip.GetEntry("parameters.csv")!.Open());
        var chinese=Assert.Single(ExportCsv.Read(await chineseReader.ReadToEndAsync()));var english=Assert.Single(ExportCsv.Read(await englishReader.ReadToEndAsync()));
        Assert.Equal(english.Number("frequency_hz"),chinese.Number("固有频率 (Hz)"));
        Assert.Equal(english["effective_mass_kg"],chinese["测点等效质量 (kg)"]);
        using var curvesReader=new StreamReader(zip.GetEntry("频响曲线.csv")!.Open());
        var curves=ExportCsv.Read(await curvesReader.ReadToEndAsync());Assert.Equal(csv.Dynamics!.Fitted[0].Value.Real,curves[0].Number("模型频响实部 (m/N)"));
        Assert.Equal(csv.Dynamics.Measured[0].FrequencyHz,curves[0].Number("频率 (Hz)"));
    }
}
