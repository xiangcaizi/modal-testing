using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;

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
            model.ExportCmifCommand.Execute(null);Check(await model.ExportResultsAsync(Path.Combine(directory,"cmif.csv")),model.ErrorMessage);
        }
        finally{model.DisposeSignals();}
    }
}
