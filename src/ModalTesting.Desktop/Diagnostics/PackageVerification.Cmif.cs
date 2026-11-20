using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.Desktop.Diagnostics;
internal static partial class PackageVerification
{
    private static async Task VerifyCmif(string directory, PackageNoHardware hardware)
    {
        var items=Enumerable.Range(0,4).Select(cell=>
        {
            var response=new FrequencyResponse(Enumerable.Range(0,201).Select(k=>
            {
                var f=80+k*.2;var h=new FittedMode(cell==3 ? 102 : 100,.01,cell is 0 or 3 ? 1e-7 : 0).ResponseAt(f);return new FrfSample(f,h);
            }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Explicit CMIF package check");
            return new Measurement(new(Guid.NewGuid(),"Matrix "+cell,new("R"+cell/2,MeasurementDirection.PositiveZ),new("F"+cell%2,MeasurementDirection.PositiveZ)),new(response,view:new(80,120,CurveKind.Magnitude)));
        }).ToArray();
        var path=Path.Combine(directory,"matrix.mtproj");await new ProjectStore().SaveFileAsync(path,new ModalProject(items,items[0].Definition.Id));var model=new MainWindowViewModel(hardware);
        try
        {
            Check(await model.OpenProjectAsync(path),model.ErrorMessage);model.SharedMinimum="80";model.SharedMaximum="120";model.MatrixConditionsConfirmed=true;
            await model.CalculateCmifAsync();Check(model.Cmif?.SingularValues[0].Count==2,model.ErrorMessage);
            Check(await model.SaveProjectAsync(path),model.ErrorMessage);model.NewProject();Check(await model.OpenProjectAsync(path),model.ErrorMessage);
            Check(model.Cmif?.Input.Layout.Columns.Count==2 && !model.IsDirty,"CMIF did not reopen");
            Check(!model.CmifNeedsRecalculation,"Restored CMIF incorrectly stale");
            model.SharedMaximum="110";Check(model.CmifNeedsRecalculation && model.CmifSettingsStatus.Contains("计算频段"),"CMIF stale state not shown");model.SharedMaximum="120";
            model.CommonMethod=model.CommonMethods[2];model.PolyHighDegree="8";model.MatrixConditionsConfirmed=true;
            await model.ScanPolyreferenceAsync();Check(model.Polyreference is not null,model.ErrorMessage);
            var scan=model.Polyreference!.Scan;
            var poles=new[]{100d,102d}.Select(f=>scan.Orders.Last().Poles.MinBy(p=>Math.Abs(p.FrequencyHz-f))!).ToArray();
            Check(poles.All(p=>p is not null) && Math.Abs(poles[0].FrequencyHz-100)<.01 && Math.Abs(poles[1].FrequencyHz-102)<.01,"pLSCF core pole check failed");
            foreach(var row in model.PolyCandidates) row.Included=poles.Any(p=>p.Key==row.Pole.Key);
            await model.ReconstructPolyreferenceAsync();Check(model.Polyreference.Reconstruction is not null,model.ErrorMessage);
            var fit=model.Polyreference.Reconstruction!;
            Check(fit.RelativeErrors.Where(e=>e is not null).All(e=>e<.01),"pLSCF core reconstruction failed");
            Check(await model.SaveProjectAsync(path),model.ErrorMessage);model.NewProject();Check(await model.OpenProjectAsync(path),model.ErrorMessage);
            Check(model.UsePolyreference && model.PolyModes.Count==2 && !model.IsDirty,"pLSCF workflow did not reopen");
            Check(model.SaveAnalysisVersion(),model.ErrorMessage);Check(model.LoadAnalysisVersion(),model.ErrorMessage);Check(model.SaveAnalysisVersion(),model.ErrorMessage);
            Check(await model.SaveProjectAsync(path),model.ErrorMessage);model.NewProject();Check(await model.OpenProjectAsync(path),model.ErrorMessage);
            Check(model.AnalysisVersions.Count==2,"Named analyses did not reopen");
            Check(await model.ExportAnalysisVersionAsync(Path.Combine(directory,"version-comparison.csv"),ModalTesting.Storage.Exports.ExportContent.Comparison,comparison:true),model.ErrorMessage);
            model.ExportPolyCommand.Execute(null);Check(await model.ExportResultsAsync(Path.Combine(directory,"polyreference.csv")),model.ErrorMessage);
            model.ExportCmifCommand.Execute(null);Check(await model.ExportResultsAsync(Path.Combine(directory,"cmif.csv")),model.ErrorMessage);
            model.MeasurementSetup.Name="Renamed matrix item";Check(model.ApplyMeasurement(),model.ErrorMessage);
            Check(model.LoadAnalysisVersion(),model.ErrorMessage);Check(model.CurrentMeasurement?.Name=="Renamed matrix item","Historical copy overwrote display name");
            var repeatedItems=items.Select((m,cell)=>new Measurement(m.Definition,new(new FrequencyResponse(
                Enumerable.Range(0,201).Select(k=>new FrfSample(80+k*.2,new FittedMode(100,.01,cell is 0 or 3 ? 1e-7 : 0).ResponseAt(80+k*.2))),
                FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Explicit repeated group package check"),view:new(80,120,CurveKind.Magnitude)))).ToArray();
            var repeatedPath=Path.Combine(directory,"repeated.mtproj");await new ProjectStore().SaveFileAsync(repeatedPath,new ModalProject(repeatedItems,repeatedItems[0].Definition.Id));
            Check(await model.OpenProjectAsync(repeatedPath),model.ErrorMessage);model.CommonMethod=model.CommonMethods[2];model.SharedMinimum="80";model.SharedMaximum="120";model.PolyHighDegree="8";model.MatrixConditionsConfirmed=true;
            await model.ScanPolyreferenceAsync();Check(model.PolyGroups.Count>0 && model.PolyGroups.All(g=>!g.Recommended && g.SubspaceOverlap is null),"Full reference span was recommended");
            model.PolyGroup=model.PolyGroups.Last();model.SelectPolyGroupCommand.Execute(null);await model.ReconstructPolyreferenceAsync();
            Check(model.PolyModes.Count==2,model.ErrorMessage);Check(await model.SaveProjectAsync(repeatedPath),model.ErrorMessage);model.NewProject();Check(await model.OpenProjectAsync(repeatedPath),model.ErrorMessage);
            Check(model.PolyGroups.Count>0 && model.PolyModes.Count==2,"Repeated groups did not reopen");
            model.ExportPolyCommand.Execute(null);Check(await model.ExportResultsAsync(Path.Combine(directory,"repeated-groups.csv")),model.ErrorMessage);
        }
        finally{model.DisposeSignals();}
    }
}
