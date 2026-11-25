using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.Views;
using System.Windows.Threading;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;

namespace ModalTesting.Desktop.Diagnostics;
internal static partial class PackageVerification
{
    private static async Task VerifySingleRefinement(string directory, PackageNoHardware hardware)
    {
        var response=new FrequencyResponse(Enumerable.Range(0,1001).Select(i=>
        {
            var f=10+i*.49;var h=new Complex(1e-9,0);
            foreach(var hz in new[]{100d,200,310})h+=new FittedMode(hz,.012,1e-7).ResponseAt(f);
            return new FrfSample(f,h);
        }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Package single response diagnostic");
        var path=Path.Combine(directory,"single-refinement.mtproj");await new ProjectStore().SaveFileAsync(path,new ModalProject(response,null,null,new(10,500,CurveKind.Magnitude),null));
        var model=new MainWindowViewModel(hardware);
        try
        {
            Check(await model.OpenProjectAsync(path),model.ErrorMessage);model.AnalysisMethod=model.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);model.AdvancedHighOrder="16";
            await model.RunAnalysisAsync();model.SuggestAdvancedCommand.Execute(null);await model.ReconstructAdvancedAsync();
            Check(model.AdvancedModal?.Selected.Count==3,model.ErrorMessage);
            Check(model.AdvancedModal!.CandidateReview is not null && model.FilteredSingleCandidateRows.Count<model.AdvancedRows.Count,"Single candidate review or chain folding missing.");
            model.AnalysisVersionName="单响应原重构";Check(model.SaveSingleAnalysisVersion(),model.ErrorMessage);
            model.AnalysisMethod=model.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Single);
            Check(!model.SaveSingleAnalysisVersionCommand.CanExecute(null) && !model.SaveSingleAnalysisVersion(),"Hidden advanced result can be saved as current.");
            model.AnalysisMethod=model.AnalysisMethods.Single(m=>m.Kind==AnalysisFitKind.Advanced);
            Check(model.SingleDiagnostics is not null && model.SingleDiagnostics.Chains.Count>0,"Single scan diagnostics missing.");
            var originalScan=model.AdvancedModal;
            Check(model.ModalInput is not null && model.CanReviewModalInput && !model.CanReturnModalInput,"Modal input diagnosis/source guard missing.");
            Check(model.VersionInputComparison.Contains("最大频点间隔"),"Version input evidence missing.");
            Check(model.SingleRepresentatives?.Choices.Count==3 && model.SingleChainTrendPlot is not null,"Representative assessment or linked trend missing.");
            model.SuggestCentralRepresentativesCommand.Execute(null);
            Check(ReferenceEquals(originalScan,model.AdvancedModal),"Representative selection changed committed result.");
            model.SuggestAdvancedCommand.Execute(null);
            Check(!model.SingleSelectionPending,"Default representative restoration changed selection.");
            await model.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Check(model.HasSingleRefinement,model.ErrorMessage);
            Check(!model.AdvancedModal!.RefinementAdopted, "New refinement was automatically adopted.");
            model.ExportAnalysisCommand.Execute(null);Check(model.SelectedExportContent.Kind==Storage.Exports.ExportContent.DynamicsParameters && model.SelectedDynamicsResult.Kind==Storage.Exports.DynamicsResultSelection.Refinement, "Current refinement and default export disagree.");
            Check(model.SetSingleRefinementAdoption(true),model.ErrorMessage);
            model.ExportAnalysisCommand.Execute(null);Check(model.SelectedExportContent.Kind==Storage.Exports.ExportContent.DynamicsParameters && model.SelectedDynamicsResult.Kind==Storage.Exports.DynamicsResultSelection.Refinement, "Adopted refinement did not become default export.");
            Check(await model.SaveProjectAsync(path),model.ErrorMessage);model.NewProject();Check(await model.OpenProjectAsync(path),model.ErrorMessage);
            Check(model.HasSingleRefinement && model.AdvancedModal!.RefinementAdopted && model.SingleReviewRows.Count==3 && !model.IsDirty,"Single refinement adoption did not reopen.");
            Check(model.AdvancedModal!.CandidateReview is not null && model.AdvancedModal.CandidateReview.Noise.Values is null,"Single candidate review did not reopen or invented noise.");
            var snapshot=System.Text.Json.JsonSerializer.Serialize(model.AdvancedModal.Refinement!.Data);
            model.SingleCandidateNoiseConfirmed=true;await model.ReviewSingleCandidatesAsync();
            Check(model.AdvancedRows.All(r=>r.SingleReview?.Status!=SharedCandidateStatus.Recommended),"Missing H1 recommended by noise policy.");
            Check(snapshot==System.Text.Json.JsonSerializer.Serialize(model.AdvancedModal!.Refinement!.Data),"Candidate review changed refinement.");
            model.AnalysisVersionName="单响应精修与规则对照";Check(model.SaveSingleAnalysisVersion(),model.ErrorMessage);
            Check(await model.SaveProjectAsync(path),model.ErrorMessage);Check(await model.OpenProjectAsync(path),model.ErrorMessage);
            Check(model.AnalysisVersions.Count==2 && model.HasVersionCurves && model.CanCompareSingleCandidates,"Single analysis version comparison did not reopen.");
            Check(model.VersionDisplayRows.Count<=model.VersionCandidateRows.Count,"Chain display lost grouping.");
            Check(await model.ExportSingleVersionComparisonAsync(Path.Combine(directory,"single-version-curves.csv"),false),model.ErrorMessage);
            Check(await model.ExportSingleVersionComparisonAsync(Path.Combine(directory,"single-version-candidates.csv"),true),model.ErrorMessage);
            model.VersionA=model.AnalysisVersions[1];Check(model.LoadAnalysisVersion(),model.ErrorMessage);
            Check(model.SelectedTab==2 && model.HasSingleRefinement && !model.SingleScanPending,"Single version copy did not restore applied settings.");
            Check(model.SingleReviewRows.All(p=>p.Evidence.Status!=RefinementReviewStatus.ConditionalFit),"Imported FRF invented statistical noise evidence.");
            model.ExportSingleRefinementCommand.Execute(null);Check(await model.ExportResultsAsync(Path.Combine(directory,"single-refinement.csv")),model.ErrorMessage);
            Check(model.ExportContents.All(c=>c.Kind!=Storage.Exports.ExportContent.DynamicsPackage),"Developer package exposed in normal UI.");
            var dynamicsPath=Path.Combine(directory,"single-dynamics.zip");
            await new Storage.Exports.ResultExportWriter().WriteFileAsync(dynamicsPath, Storage.Exports.ResultExport.Prepare(model.CaptureProject(),new(Storage.Exports.ExportSource.AdvancedModes,Storage.Exports.ExportContent.DynamicsPackage,Storage.Exports.ExportFormat.Zip,ResultSelection:Storage.Exports.DynamicsResultSelection.Refinement)));
            using(var package=System.IO.Compression.ZipFile.OpenRead(dynamicsPath))
            {
                Check(package.Entries.Count==8 && package.GetEntry("模态参数.csv") is not null && package.GetEntry("频响曲线.csv") is not null && package.GetEntry("reconstruct.py") is not null && package.GetEntry("reconstruct_model.m") is not null,"Dynamics tables/templates missing from portable package.");
                using var metadata=System.Text.Json.JsonDocument.Parse(package.GetEntry("model.json")!.Open());
                Check(metadata.RootElement.GetProperty("result_origin").GetString()=="refinement","Dynamics package exported the wrong result.");
            }
            model.ShowExportDiagnostics=true;
            model.SelectedExportContent=model.ExportContents.Single(c=>c.Kind==Storage.Exports.ExportContent.RefinementComparison);
            Check(await model.ExportResultsAsync(Path.Combine(directory,"single-refinement-curves.csv")),model.ErrorMessage);
            await model.FitRealModalAsync();Check(model.HasRealModal,model.ErrorMessage);
            Check(model.RealModalParameters.All(p=>p.MassKg==1),"Transfer model silently claimed identified modal mass.");
            Check(model.AdvancedModal!.RealModal!.Data.SearchSettings is not null,"Portable build lost search settings.");
            model.SelectedRealModalSeedSource=model.RealModalSeedSources.Single(s=>s.Kind==Core.Models.RealModalSeedSource.PreviousRealModal);
            model.RealMaximumDampingPercent="40";model.ApplyRealModalDefaults();
            await model.FitRealModalAsync();Check(model.AdvancedModal!.RealModal!.Data.SeedSource=="real-modal",model.ErrorMessage);
            model.ExportRealModalCommand.Execute(null);
            Check(await model.ExportResultsAsync(Path.Combine(directory,"real-modal.csv")),model.ErrorMessage);
            Check(await model.SaveProjectAsync(path),model.ErrorMessage);Check(await model.OpenProjectAsync(path),model.ErrorMessage);
            Check(model.HasRealModal && model.AdvancedModal!.Refinement is not null,"Real and complex modal results did not survive save/reopen.");
            var view=new ModalAnalysisView {DataContext=model};
            try
            {
                foreach(var real in new[]{true,false,true})
                {
                    ((TabItem)view.FindName(real?"RealDynamicsPanel":"SingleRefinementPanel")).IsSelected=true;
                    view.Measure(new Size(1000,750));view.Arrange(new Rect(0,0,1000,750));view.UpdateLayout();
                    var details=real?(Expander)Descendants(view).OfType<RealModalPanel>().Single().FindName("AppliedDetails"):(Expander)view.FindName("ComplexAppliedDetails");
                    details.IsExpanded=true;view.UpdateLayout();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);details.IsExpanded=false;view.UpdateLayout();
                }
                var complex=System.Text.Json.JsonSerializer.Serialize(model.AdvancedModal!.Refinement!.Data);
                model.ClearRealModalCommand.Execute(null);Check(!model.HasRealModal && System.Text.Json.JsonSerializer.Serialize(model.AdvancedModal!.Refinement!.Data)==complex,"Removing real refinement affected complex result.");
                model.ClearSingleRefinementCommand.Execute(null);Check(!model.HasSingleRefinement && model.HasAdvancedReconstruction,"Removing complex refinement removed reconstruction.");
            }
            finally{view.DataContext=null;}
        }
        finally { model.DisposeSignals(); }
    }
}
