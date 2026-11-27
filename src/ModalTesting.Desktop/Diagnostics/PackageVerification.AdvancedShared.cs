using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Desktop.Diagnostics;

internal static partial class PackageVerification
{
    // Explicit package diagnostics only, with isolated analytic inputs and no hardware provider calls.
    private static async Task VerifyAdvancedShared(string directory, PackageNoHardware hardware)
    {
        var measurements=Enumerable.Range(0,2).Select(channel=>
        {
            var response=new FrequencyResponse(Enumerable.Range(0,1001).Select(i=>
            {
                var f=10+i*.49;var h=new Complex(1e-9,0);
                foreach(var hz in new[]{100d,200,310}) h+=new FittedMode(hz,.012,(channel==0 ? 1 : hz==200 ? -.5 : .3)*1e-7).ResponseAt(f);
                return new FrfSample(f,h);
            }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Package analytic shared response");
            return new Measurement(new(Guid.NewGuid(),$"Check {channel}",new($"P{channel}",MeasurementDirection.PositiveZ),new("F1",MeasurementDirection.PositiveZ)),new(response,view:new(10,500,CurveKind.Magnitude)));
        }).ToArray();
        var path=Path.Combine(directory,"shared-advanced.mtproj");await new ProjectStore().SaveFileAsync(path,new ModalProject(measurements,measurements[0].Definition.Id));
        var model=new MainWindowViewModel(hardware);
        try
        {
            Check(await model.OpenProjectAsync(path),model.ErrorMessage);model.UseSharedAdvanced=true;model.SharedHighOrder="16";model.SharedReferenceConfirmed=true;
            await model.ScanSharedAdvancedAsync();Check(model.AdvancedSharedModal is not null,model.ErrorMessage);
            model.SuggestSharedAdvancedCommand.Execute(null);await model.ReconstructSharedAdvancedAsync();
            Check(model.AdvancedSharedModal!.Scan.Selected.Count==3 && model.AdvancedSharedModal.EqualChannelError<.02,model.ErrorMessage);
            await model.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            Check(model.AdvancedSharedModal.Refinement is not null, model.ErrorMessage);
            Check(await model.SaveProjectAsync(path),model.ErrorMessage);model.NewProject();Check(await model.OpenProjectAsync(path),model.ErrorMessage);
            Check(model.AdvancedSharedModal?.Scan.Selected.Count==3 && model.AdvancedSharedModal.Consistency?.Evidence.Any(e=>e.Consecutive>=2)==true && !model.IsDirty,"Shared advanced result did not reopen.");
            Check(model.AdvancedSharedModal!.Refinement is not null, "Shared refinement did not reopen.");
            Check(model.RefinementReviewPoles.Count==3 && model.RefinementReviewPoles.All(p=>p.Evidence.Status!=RefinementReviewStatus.ConditionalFit),"Imported FRF refinement review must show missing noise evidence.");
            Check(!model.SharedCandidateAllOrders && model.FilteredSharedAdvancedRows.Count<model.SharedAdvancedRows.Count,"Shared candidate chains did not collapse.");
            Check(model.AdvancedSharedModal.Consistency?.Review is not null,"Candidate review did not reopen.");
            model.SharedCandidateNoiseConfirmed=true;await model.AssessSharedConsistencyAsync();
            Check(model.AdvancedSharedModal!.Consistency!.Review!.Evidence.All(e=>e.Status!=SharedCandidateStatus.Recommended),"Imported FRF must not invent H1 noise evidence.");
            Check(model.AdvancedSharedModal.Scan.Selected.Count==3 && model.AdvancedSharedModal.Refinement is not null,"Review changed committed reconstruction/refinement.");
            model.SharedCandidateNoiseConfirmed=false;await model.AssessSharedConsistencyAsync();
            model.ExportSharedAdvancedCommand.Execute(null);Check(await model.ExportResultsAsync(Path.Combine(directory,"shared-advanced.csv")),model.ErrorMessage);
            model.ShowExportDiagnostics=true;
            model.SelectedExportContent=model.ExportContents.Single(c=>c.Kind==Storage.Exports.ExportContent.ModePairs);
            Check(await model.ExportResultsAsync(Path.Combine(directory,"shared-mode-pairs.csv")),model.ErrorMessage);
            model.SelectedExportContent=model.ExportContents.Single(c=>c.Kind==Storage.Exports.ExportContent.RefinementComparison);
            Check(await model.ExportResultsAsync(Path.Combine(directory,"shared-refinement.csv")),model.ErrorMessage);
            model.SelectedExportContent=model.ExportContents.Single(c=>c.Kind==Storage.Exports.ExportContent.RefinementParameters);
            var reviewPath=Path.Combine(directory,"shared-refinement-review.csv");Check(await model.ExportResultsAsync(reviewPath),model.ErrorMessage);
            Check((await File.ReadAllTextAsync(reviewPath)).Contains(SharedRefinementReview.Algorithm),"Refinement review CSV missing.");
        }
        finally{model.DisposeSignals();}
    }
}
