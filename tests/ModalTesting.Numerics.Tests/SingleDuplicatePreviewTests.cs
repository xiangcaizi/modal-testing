using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class SingleDuplicatePreviewTests
{
    [Fact]
    public void ReadOnlyComparisonKeepsOtherModesAndUsesOriginalComplexResiduals()
    {
        var scan=DuplicateReviewFixture.Create();var frozen=JsonSerializer.Serialize(scan);
        var pair=Assert.Single(SingleDuplicateCandidates.Find(scan,DuplicateReviewFixture.DraftKeys));
        Assert.Equal(14,pair.MissingOrder);Assert.False(pair.FailedOrder);Assert.False(pair.CoexistingPoles);
        var result=SingleDuplicatePreview.Calculate(scan,DuplicateReviewFixture.DraftKeys,pair.Key);
        Assert.Equal(3,result.Variants.Count);
        foreach(var v in result.Variants)
        {
            Assert.Null(v.Failure);Assert.Contains("24:1",v.Keys);Assert.NotNull(v.Model);
            var points=scan.Band.Where(p=>p.FrequencyHz>=result.MinimumHz&&p.FrequencyHz<=result.MaximumHz).ToArray();
            var squared=points.Sum(p=>{var d=p.Value-v.Model.ResponseAt(p.FrequencyHz);return d.Real*d.Real+d.Imaginary*d.Imaginary;});
            var energy=points.Sum(p=>p.Value.Real*p.Value.Real+p.Value.Imaginary*p.Value.Imaginary);
            Assert.Equal(Math.Sqrt(squared/energy),v.LocalError!.Value,10);
        }
        Assert.Equal(new[]{"12:0","24:1"},result.Variants[1].Keys);Assert.Equal(new[]{"24:0","24:1"},result.Variants[2].Keys);
        Assert.Equal(frozen,JsonSerializer.Serialize(scan));
    }
    [Fact]
    public void RealCloseModesAreComparedWithoutAutomaticSelectionEvenWhenRemovalWorsensFit()
    {
        var scan=DuplicateReviewFixture.Create(twoPhysical:true);var pair=Assert.Single(SingleDuplicateCandidates.Find(scan,DuplicateReviewFixture.DraftKeys));
        var result=SingleDuplicatePreview.Calculate(scan,DuplicateReviewFixture.DraftKeys,pair.Key);
        Assert.True(result.Variants[1].LocalError>result.Variants[0].LocalError+1e-5);
        Assert.True(result.Variants[2].LocalError>result.Variants[0].LocalError+1e-5);
        Assert.Equal(3,scan.Selected.Count);
    }
    [Fact]
    public void FailedGapAndCoexistenceAreVisibleEvidenceRatherThanHiddenDeletionRules()
    {
        var failed=Assert.Single(SingleDuplicateCandidates.Find(DuplicateReviewFixture.Create(failedGap:true),DuplicateReviewFixture.DraftKeys));
        Assert.True(failed.FailedOrder);Assert.Contains("计算失败",failed.Evidence);
        var coexist=Assert.Single(SingleDuplicateCandidates.Find(DuplicateReviewFixture.Create(coexist:true),DuplicateReviewFixture.DraftKeys));
        Assert.True(coexist.CoexistingPoles);Assert.Contains("同阶",coexist.Evidence);
    }
    [Fact]
    public void SameChainUnselectedAndInvalidPairsAreNotMistakenForDraftDuplicates()
    {
        var scan=DuplicateReviewFixture.Create();
        Assert.Empty(SingleDuplicateCandidates.Find(scan,["20:0","24:0"]));
        Assert.Empty(SingleDuplicateCandidates.Find(scan,["24:0","24:1"]));
        Assert.Throws<ArgumentException>(()=>SingleDuplicateCandidates.Find(scan,["12:0","12:0"]));
        Assert.Throws<ArgumentException>(()=>SingleDuplicatePreview.Calculate(scan,DuplicateReviewFixture.DraftKeys,"old/pair"));
        Assert.ThrowsAny<OperationCanceledException>(()=>SingleDuplicatePreview.Calculate(scan,DuplicateReviewFixture.DraftKeys,"12:0/24:0",new(true)));
    }
    [Fact]
    public void VariantFailuresAreReportedWithoutChangingOrPartiallyCommittingSelection()
    {
        var scan=DuplicateReviewFixture.Create();
        var result=SingleDuplicatePreview.Calculate(scan,["10:0","12:0","24:0"],"12:0/24:0");
        Assert.NotNull(result.Variants[0].Failure);Assert.NotNull(result.Variants[1].Failure);Assert.Null(result.Variants[2].Failure);
        Assert.Equal(3,scan.Selected.Count);
    }
}
