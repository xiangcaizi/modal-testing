using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;

internal static partial class Program
{
    private static async Task ValidateDynamicsExport(string projectPath, bool fitReal = false)
    {
        var before=SHA256.HashData(await File.ReadAllBytesAsync(projectPath));
        var project=await new ProjectStore().ReadFileAsync(projectPath);
        var output=Path.GetFullPath("artifacts/validation/dynamics-export/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        if(fitReal)
        {
            var m=project.SelectedMeasurement;var r=m.Data.AdvancedModal ?? throw new ArgumentException("No advanced result");
            var fit=RealModalFitter.Fit(r,RealModalBasis.TransferUnitMass);
            var fitted=new AdvancedModalResult(r.Input,r.Options,r.Orders,r.Selected,r.UpperResidual,r.LowerResidual,r.Refinement?.Data,m.Data.SignalTransfer,r.CandidateReview?.Data,r.RefinementAdopted,fit.Data);
            var data=new MeasurementData(r.Input,view:m.Data.View,signalTransfer:m.Data.SignalTransfer,advancedModal:fitted);
            project=new([new(m.Definition,data)],m.Definition.Id);
            await new ProjectStore().SaveFileAsync(Path.Combine(output,"real-modal-result.mtproj"),project);
        }
        var results=new List<object>();
        foreach(var selection in new[]{DynamicsResultSelection.Original,DynamicsResultSelection.Refinement,DynamicsResultSelection.RealModal})
        {
            if(selection==DynamicsResultSelection.Refinement && project.SelectedMeasurement.Data.AdvancedModal?.Refinement is null) continue;
            if(selection==DynamicsResultSelection.RealModal && project.SelectedMeasurement.Data.AdvancedModal?.RealModal is null) continue;
            var export=ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsPackage,ExportFormat.Zip,ResultSelection:selection));
            var path=Path.Combine(output,selection+".zip");await new ResultExportWriter().WriteFileAsync(path,export);
            var chinese=ResultExport.Prepare(project,new(ExportSource.AdvancedModes,ExportContent.DynamicsParameters,ExportFormat.Csv,ResultSelection:selection,TableLanguage:DynamicsTableLanguage.Chinese));
            await new ResultExportWriter().WriteFileAsync(Path.Combine(output,selection+"-中文参数.csv"),chinese);
            var model=export.Dynamics!;
            var difference=model.Fitted.Max(s=>(s.Value-model.ResponseAt(s.FrequencyHz)).Magnitude);
            Require(difference<=model.Fitted.Max(s=>s.Magnitude)*1e-10+1e-30,"Export coefficients do not reconstruct the saved curve");
            results.Add(new{Path=path,Selection=selection.ToString(),model.ReviewStatus,model.RelativeComplexError,model.Adopted,
                Modes=model.Modes.Count,PhysicalModes=model.Modes.Count(m=>m.EffectiveMassKg is not null),MaxDifferenceMPerN=difference,RealModalParameters=model.RealFit?.Parameters});
        }
        var after=SHA256.HashData(await File.ReadAllBytesAsync(projectPath));
        Require(before.SequenceEqual(after),"Source project changed");
        await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{Source=Path.GetFullPath(projectPath),SHA256=Convert.ToHexString(before),HardwareCalls=0,SourceUnchanged=true,Results=results},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("Dynamics export validation passed: "+output);
    }
}
