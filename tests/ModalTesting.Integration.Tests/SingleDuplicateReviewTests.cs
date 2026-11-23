using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed class SingleDuplicateReviewTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory("duplicate-review-").FullName;
    private async Task<MainWindowViewModel> Prepare(bool refinement=false)
    {
        var first=DuplicateReviewFixture.Measurement(DuplicateReviewFixture.Create(committedBoth:!refinement,refined:refinement));
        var second=DuplicateReviewFixture.Measurement(DuplicateReviewFixture.Create(),"另一测量");
        var path=Path.Combine(directory,"review.mtproj");await new ProjectStore().SaveFileAsync(path,new([first,second],first.Definition.Id));
        var vm=new MainWindowViewModel();Assert.True(await vm.OpenProjectAsync(path),vm.ErrorMessage);
        vm.AnalysisMethod=vm.AnalysisMethods.Single(a=>a.Kind==AnalysisFitKind.Advanced);
        foreach(var row in vm.AdvancedRows)row.Included=DuplicateReviewFixture.DraftKeys.Contains(row.Pole.Key);
        Assert.True(vm.CanReviewSingleDuplicates,vm.SingleWorkflowStatus);return vm;
    }
    [Fact]
    public async Task PreviewApplyRestoreAndVersionPreserveCommittedRefinementUntilExplicitReconstruction()
    {
        var vm=await Prepare(true);var committed=vm.AdvancedModal!;Assert.NotNull(committed.Refinement);Assert.True(committed.RefinementAdopted,committed.RefinementAdoptionReason);
        using var review=new SingleDuplicateReviewModel(vm);var keys=vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
        await review.ComputeAsync();Assert.NotNull(review.Preview);Assert.False(review.ApplyCommand.CanExecute(null));Assert.Same(committed,vm.AdvancedModal);
        review.SelectedChoice=review.Choices.Single(c=>c.Choice==DuplicateChoice.OnlyA);Assert.True(review.ApplyCommand.CanExecute(null));review.ApplyCommand.Execute(null);
        Assert.Equal(new[]{"12:0","24:1"},vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key));Assert.Same(committed,vm.AdvancedModal);Assert.True(committed.RefinementAdopted);
        review.RestoreCommand.Execute(null);Assert.Equal(keys,vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key));
        review.SaveVersionCommand.Execute(null);var saved=Assert.Single(vm.AnalysisVersions);Assert.True(saved.Single!.RefinementAdopted);
        review.SelectedChoice=review.Choices[1];review.ApplyCommand.Execute(null);await vm.ReconstructAdvancedAsync();
        Assert.False(vm.HasError,vm.ErrorMessage);Assert.False(review.ApplyCommand.CanExecute(null));Assert.False(review.RestoreCommand.CanExecute(null));Assert.False(vm.AdvancedModal!.RefinementAdopted);
        var path=Path.Combine(directory,"committed.mtproj");Assert.True(await vm.SaveProjectAsync(path));Assert.True(await vm.OpenProjectAsync(path));
        Assert.Equal(new[]{"12:0","24:1"},vm.AdvancedModal!.Selected.Select(p=>p.PoleKey));Assert.True(Assert.Single(vm.AnalysisVersions).Single!.RefinementAdopted);
        vm.VersionA=vm.AnalysisVersions[0];Assert.True(vm.LoadAnalysisVersion());Assert.True(vm.AdvancedModal!.RefinementAdopted);
    }
    [Theory]
    [InlineData("draft")][InlineData("band")][InlineData("measurement")][InlineData("method")][InlineData("policy")]
    public async Task ContextChangesInvalidatePreviewAndNeverOverrideNewDraft(string change)
    {
        var vm=await Prepare();using var review=new SingleDuplicateReviewModel(vm);await review.ComputeAsync();review.SelectedChoice=review.Choices[1];
        switch(change)
        {
            case "draft": vm.AdvancedRows.First(r=>r.Pole.Key=="24:1").Included=false;break;
            case "band":vm.AnalysisMinimum="25";break;
            case "policy":vm.SingleCandidateNoiseConfirmed=!vm.SingleCandidateNoiseConfirmed;break;
            case "measurement":vm.SelectedMeasurement=vm.Measurements.Single(m=>m.Id!=vm.CurrentMeasurement!.Id);break;
            case "method":vm.AnalysisMethod=vm.AnalysisMethods.First(a=>a.Kind!=AnalysisFitKind.Advanced);break;
        }
        var scan=vm.AdvancedModal;var keys=vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
        Assert.False(review.IsCurrent);review.ApplyCommand.Execute(null);review.RestoreCommand.Execute(null);
        Assert.Same(scan,vm.AdvancedModal);Assert.Equal(keys,vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key));
    }
    [Fact]
    public async Task CancellationDisposalAndUnavailableBaselineKeepDraftAndResult()
    {
        var vm=await Prepare();var scan=vm.AdvancedModal;var keys=vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
        using(var review=new SingleDuplicateReviewModel(vm)){await review.ComputeAsync(new(true));Assert.Null(review.Preview);Assert.False(review.ApplyCommand.CanExecute(null));}
        var closing=new SingleDuplicateReviewModel(vm);var task=closing.ComputeAsync();closing.Dispose();await task;
        Assert.Same(scan,vm.AdvancedModal);Assert.Equal(keys,vm.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key));
        vm.AdvancedRows.Single(r=>r.Pole.Key=="10:0").Included=true;
        using var invalid=new SingleDuplicateReviewModel(vm);await invalid.ComputeAsync();Assert.Contains("同一稳定链",invalid.Failures);
        invalid.SelectedChoice=invalid.Choices[2];Assert.False(invalid.ApplyCommand.CanExecute(null));
    }
    [Fact]
    public async Task OpeningOrClosingWithoutApplyAndEmptyPairListDoNotModifyState()
    {
        var vm=await Prepare();var scan=vm.AdvancedModal;var dirty=vm.IsDirty;
        using(var review=new SingleDuplicateReviewModel(vm)){await review.ComputeAsync();review.SelectedChoice=review.Choices[2];}
        Assert.Same(scan,vm.AdvancedModal);Assert.Equal(dirty,vm.IsDirty);Assert.Empty(vm.AnalysisVersions);
        vm.AdvancedRows.Single(r=>r.Pole.Key=="12:0").Included=false;
        using var empty=new SingleDuplicateReviewModel(vm);Assert.Empty(empty.Pairs);Assert.False(empty.ComputeCommand.CanExecute(null));
    }
    public void Dispose()=>Directory.Delete(directory,true);
}
