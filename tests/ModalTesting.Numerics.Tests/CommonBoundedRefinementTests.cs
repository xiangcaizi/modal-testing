using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class CommonBoundedRefinementTests
{
    private static readonly Lazy<AdvancedSharedModalResult> Shared = new(() =>
    {
        var scan=AdvancedModalIdentifier.ScanShared(new(NoisySharedFixture.Create(),new(40,300,4,20),true));
        return AdvancedModalIdentifier.ReconstructShared(scan,NoisySharedFixture.Frequencies.Select(f=>scan.Scan.Poles.MinBy(p=>Math.Abs(p.FrequencyHz-f))!.Key));
    });
    private static ComplexModalSearchSettings SharedSettings(bool fixedParameters=false) => new(ComplexModalSeedSource.Original,20,.0001,.199,
        Shared.Value.Scan.SelectedPoles.Select((p,i)=>new RealModalBounds(p.Key,fixedParameters?NoisySharedFixture.Frequencies[i]:p.FrequencyHz*.8,
            fixedParameters?NoisySharedFixture.Frequencies[i]:p.FrequencyHz*1.2,fixedParameters?.02:.0001,fixedParameters?.02:.199)).ToArray());
    private static RealModalSearchSettings MatrixSettings(PolyreferenceReconstruction fit,bool fixedParameters=false) => new(RealModalSeedSource.Original,20,.0001,.199,
        fit.Selected.OrderBy(p=>p.FrequencyHz).Select((p,i)=>new RealModalBounds(p.Key,fixedParameters?MatrixDynamicsFixture.Frequencies[i]:p.FrequencyHz*.8,
            fixedParameters?MatrixDynamicsFixture.Frequencies[i]:p.FrequencyHz*1.2,fixedParameters?MatrixDynamicsFixture.Damping(i):.0001,fixedParameters?MatrixDynamicsFixture.Damping(i):.199)).ToArray());
    [Theory][InlineData(SharedRefinementWeighting.EqualChannel)][InlineData(SharedRefinementWeighting.H1OutputNoise)]
    public void SharedFixedParametersAndContinuationPreserveObjective(SharedRefinementWeighting weighting)
    {
        var settings=SharedSettings(true);
        var result=SharedModalRefiner.Refine(Shared.Value,weighting,true,searchSettings:settings);
        var first=result.Refinement!;
        Assert.Equal(SharedModalRefinement.SharedBoundedAlgorithm,first.Data.Algorithm);
        Assert.All(first.Boundaries,b=>{Assert.Equal(ModalBoundState.Fixed,b.FrequencyState);Assert.Equal(ModalBoundState.Fixed,b.DampingState);Assert.False(b.TouchesBoundary);});
        Assert.Equal(settings.Bounds.Select(b=>b.MinimumFrequencyHz),first.Data.Poles.Select(p=>p.FrequencyHz));
        var continued=SharedModalRefiner.Refine(result,weighting,true,searchSettings:settings with {SeedSource=ComplexModalSeedSource.PreviousComplex}).Refinement!;
        Assert.Equal(first.Data.Poles.Select(p=>p.FrequencyHz),continued.Data.Seeds!.Select(s=>s.FrequencyHz));
        Assert.True(continued.AfterWeightedError<=first.AfterWeightedError*(1+1e-8)+1e-12);
        Assert.Equal(SharedRefinementStop.Converged,continued.Data.Stop);
    }
    [Fact]
    public void FourthSharedModeDampingBoundaryIsIndependentOfStop()
    {
        var settings=SharedSettings();var b=settings.Bounds.ToArray();b[3]=b[3] with {MinimumDampingRatio=.0001,MaximumDampingRatio=.0002};
        var fit=SharedModalRefiner.Refine(Shared.Value,SharedRefinementWeighting.EqualChannel,searchSettings:settings with {Bounds=b}).Refinement!;
        Assert.Equal(ModalBoundState.Upper,fit.Boundaries[3].DampingState);Assert.Equal(4,fit.Boundaries[3].Number);
        Assert.NotEqual(SharedRefinementStop.Boundary,fit.Data.Stop);Assert.True(fit.AfterWeightedError<=fit.Data.InitialWeightedError*(1+1e-8)+1e-12);
    }
    [Fact]
    public void FixedMatrixPolesStillRecoverIndependentMassAndParticipation()
    {
        var baseline=MatrixDynamicsFixture.Create(signed:true).Reconstruction!;var settings=MatrixSettings(baseline,true);
        var fit=MatrixRealModalFitter.Fit(baseline,searchSettings:settings);
        Assert.Equal(MatrixRealModalFit.BoundedAlgorithm,fit.Data.Algorithm);
        Assert.InRange(fit.RelativeError,0,1e-7);
        for(var i=0;i<2;i++)
        {
            Assert.Equal(MatrixDynamicsFixture.Frequencies[i],fit.Data.Modes[i].FrequencyHz);
            Assert.Equal(MatrixDynamicsFixture.Damping(i),fit.Data.Modes[i].DampingRatio);
            Assert.InRange(Math.Abs(fit.Parameters[i].MassKg!.Value/MatrixDynamicsFixture.Masses[i]-1),0,1e-5);
            Assert.False(fit.Boundaries[i].TouchesBoundary);
        }
        Assert.NotEqual(SharedRefinementStop.Boundary,fit.Data.Stop);
    }
    [Fact]
    public void MatrixContinuationUsesPreviousFullVectorsAndRetainsSameObjective()
    {
        var baseline=MatrixDynamicsFixture.Create(noise:.01).Reconstruction!;var settings=MatrixSettings(baseline);
        var first=MatrixRealModalFitter.Fit(baseline,searchSettings:settings);
        var second=MatrixRealModalFitter.Fit(baseline,searchSettings:settings with {SeedSource=RealModalSeedSource.PreviousRealModal},previous:first);
        for(var i=0;i<2;i++)
        {
            Assert.Equal(first.Data.Modes[i].FrequencyHz,second.Data.InitialModes![i].FrequencyHz);
            Assert.Equal(first.Data.Modes[i].DampingRatio,second.Data.InitialModes[i].DampingRatio);
            Assert.All(first.Data.Modes[i].StaticVector.Zip(second.Data.InitialModes[i].StaticVector),p=>Assert.InRange(Math.Abs(p.First-p.Second),0,1e-18));
        }
        Assert.InRange(Math.Abs(second.Data.InitialRelativeError!.Value-first.RelativeError),0,1e-12);
        Assert.True(second.RelativeError<=first.RelativeError*(1+1e-8)+1e-12);
    }
    [Fact]
    public void MatrixReorderedFixedModesKeepKeysAndDisplayedNumbersTogether()
    {
        var baseline=MatrixDynamicsFixture.Create().Reconstruction!;var settings=MatrixSettings(baseline,true);var b=settings.Bounds.ToArray();
        b[0]=b[0] with {MinimumFrequencyHz=29.75,MaximumFrequencyHz=29.75,MinimumDampingRatio=.014,MaximumDampingRatio=.014};
        b[1]=b[1] with {MinimumFrequencyHz=27.25,MaximumFrequencyHz=27.25,MinimumDampingRatio=.012,MaximumDampingRatio=.012};
        var fit=MatrixRealModalFitter.Fit(baseline,searchSettings:settings with {Bounds=b});
        Assert.Equal(2,fit.Parameters[0].Number);Assert.Equal(1,fit.Parameters[1].Number);
        Assert.Equal(2,fit.Boundaries[0].Number);Assert.Equal(b[0].PoleKey,fit.Data.Modes[0].PoleKey);
        Assert.InRange(fit.RelativeError,0,1e-7);
        var seeds=fit.Data.Seeds.ToArray();seeds[0]=seeds[0] with {FrequencyHz=seeds[0].FrequencyHz+1};
        Assert.Throws<ArgumentException>(()=>new MatrixRealModalFit(baseline,fit.Data with {Seeds=seeds}));
    }
    [Fact]
    public void InvalidContinuationBoundsAndCancellationDoNotProduceResults()
    {
        var baseline=MatrixDynamicsFixture.Create().Reconstruction!;var settings=MatrixSettings(baseline);
        Assert.Throws<ArgumentException>(()=>MatrixRealModalFitter.Fit(baseline,searchSettings:settings with {SeedSource=RealModalSeedSource.PreviousRealModal}));
        Assert.Throws<ArgumentException>(()=>SharedModalRefiner.Refine(Shared.Value,SharedRefinementWeighting.EqualChannel,searchSettings:SharedSettings() with {SeedSource=ComplexModalSeedSource.PreviousComplex}));
        Assert.Throws<OperationCanceledException>(()=>MatrixRealModalFitter.Fit(baseline,new(true),searchSettings:settings));
        var invalid=settings.Bounds.ToArray();invalid[0]=invalid[0] with {MaximumFrequencyHz=1};
        Assert.Throws<ArgumentException>(()=>MatrixRealModalFitter.Fit(baseline,searchSettings:settings with {Bounds=invalid}));
    }
}
