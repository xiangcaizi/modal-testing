using System.IO;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(true)][InlineData(false)]
    public async Task WorkflowAuditComputingOneRefinementPreservesTheOtherDraft(bool computeReal)
    {
        var vm=await Prepare();
        await vm.FitRealModalAsync();await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        var rows=computeReal?vm.ComplexBoundRows:vm.RealModalBoundRows;
        rows[1].MaximumDampingPercent="42";rows[0].MinimumHz="unfinished";
        if(computeReal)
        {
            vm.SelectedComplexSeedSource=vm.ComplexSeedSources.Single(s=>s.Kind==ComplexModalSeedSource.PreviousComplex);
            vm.SingleNoiseConfirmed=true;
            vm.SelectedComplexWeighting=vm.ComplexWeightings.Single(w=>w.Kind==SharedRefinementWeighting.H1OutputNoise);
            await vm.FitRealModalAsync();
            Assert.Equal(ComplexModalSeedSource.PreviousComplex,vm.SelectedComplexSeedSource.Kind);
            Assert.Equal(SharedRefinementWeighting.H1OutputNoise,vm.SelectedComplexWeighting.Kind);
            Assert.True(vm.SingleNoiseConfirmed);
        }
        else
        {
            vm.SelectedRealModalSeedSource=vm.RealModalSeedSources.Single(s=>s.Kind==RealModalSeedSource.PreviousRealModal);
            vm.RealModalNonnegative=true;vm.RealModalReverseForce=true;
            await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            Assert.Equal(RealModalSeedSource.PreviousRealModal,vm.SelectedRealModalSeedSource.Kind);
            Assert.True(vm.RealModalNonnegative);Assert.True(vm.RealModalReverseForce);
        }
        Assert.False(vm.HasError,vm.ErrorMessage);
        Assert.Equal("42",(computeReal?vm.ComplexBoundRows:vm.RealModalBoundRows)[1].MaximumDampingPercent);
        Assert.Equal("unfinished",(computeReal?vm.ComplexBoundRows:vm.RealModalBoundRows)[0].MinimumHz);
        var other=computeReal?SingleModalResultKind.ComplexRefinement:SingleModalResultKind.RealModal;
        Assert.True(vm.SelectSingleModalResult(other));Assert.True(await vm.SaveProjectAsync(PathOf("drafts.mtproj")),vm.ErrorMessage);
        Assert.True(vm.PrepareCurrentDynamicsExport());Assert.True(await vm.ExportResultsAsync(PathOf("applied.csv")),vm.ErrorMessage);
        var exported=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("applied.csv")));
        Assert.Equal(.199,exported[1].Number("搜索阻尼上限 (无量纲)"),12);
        Assert.True(await vm.OpenProjectAsync(PathOf("drafts.mtproj")),vm.ErrorMessage);
        Assert.Equal(other,vm.AdvancedModal!.CurrentResult);Assert.False(vm.IsDirty);
        Assert.Equal("19.9",(computeReal?vm.ComplexBoundRows:vm.RealModalBoundRows)[1].MaximumDampingPercent);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task WorkflowAuditMeasurementSwitchPreservesIndependentRefinementDrafts()
    {
        var vm=await Prepare();var first=vm.CurrentMeasurement!.Id;
        vm.RealModalBoundRows[1].MaximumDampingPercent="42";
        vm.ComplexBoundRows[0].MinimumHz="unfinished";
        Assert.True(vm.AddMeasurement());var second=vm.CurrentMeasurement!.Id;
        Assert.Empty(vm.RealModalBoundRows);Assert.Empty(vm.ComplexBoundRows);
        vm.SelectedMeasurement=vm.Measurements.Single(m=>m.Id==first);
        Assert.Equal("42",vm.RealModalBoundRows[1].MaximumDampingPercent);
        Assert.Equal("unfinished",vm.ComplexBoundRows[0].MinimumHz);
        vm.SelectedMeasurement=vm.Measurements.Single(m=>m.Id==second);
        Assert.Empty(vm.RealModalBoundRows);Assert.Empty(vm.ComplexBoundRows);
        vm.DisposeSignals();
    }

    [Fact]
    public async Task WorkflowAuditReopenedResultSelectionMatchesBothCsvExports()
    {
        var vm=await Prepare();await vm.FitRealModalAsync();await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.True(await vm.SaveProjectAsync(PathOf("all-results.mtproj")));Assert.True(await vm.OpenProjectAsync(PathOf("all-results.mtproj")));
        foreach(var kind in new[]{SingleModalResultKind.Original,SingleModalResultKind.RealModal,SingleModalResultKind.ComplexRefinement})
        {
            Assert.True(vm.SelectSingleModalResult(kind));Assert.True(vm.PrepareCurrentDynamicsExport());vm.EnglishDynamicsTable=true;
            var file=PathOf(kind+"-parameters.csv");Assert.True(await vm.ExportResultsAsync(file),vm.ErrorMessage);
            var parameters=ExportCsv.Read(await File.ReadAllTextAsync(file));
            for(var i=0;i<parameters.Count;i++)
            {
                Assert.Equal(vm.CurrentEquivalentParameters[i].FrequencyHz,parameters[i].Number("frequency_hz"));
                Assert.Equal(vm.CurrentEquivalentParameters[i].DampingRatio,parameters[i].Number("damping_ratio"));
                if(vm.CurrentEquivalentParameters[i].MassKg is { } mass)Assert.Equal(mass,parameters[i].Number("equivalent_mass_kg"));
                else Assert.Equal("",parameters[i]["equivalent_mass_kg"]);
            }
            vm.SelectedExportContentKind=ExportContent.DynamicsComparison;file=PathOf(kind+"-curves.csv");
            Assert.True(await vm.ExportResultsAsync(file),vm.ErrorMessage);var curves=ExportCsv.Read(await File.ReadAllTextAsync(file));
            Assert.Equal(vm.AdvancedModal!.CurrentSamples.Count,curves.Count);
            for(var i=0;i<curves.Count;i++)
            {
                Assert.Equal(vm.AdvancedModal.CurrentSamples[i].Value.Real,curves[i].Number("model_real_m_per_n"));
                Assert.Equal(vm.AdvancedModal.CurrentSamples[i].Value.Imaginary,curves[i].Number("model_imaginary_m_per_n"));
            }
        }
        vm.DisposeSignals();
    }
}

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task WorkflowAuditExportPreviewDoesNotOverwriteMeasurementDrafts()=>OnDispatcher(async()=>
    {
        using var files=new Files();var vm=new MainWindowViewModel(new NoHardware());
        var preview=new TextBlock{DataContext=vm};preview.SetBinding(TextBlock.TextProperty,new Binding(nameof(vm.ExportSummary)));
        try
        {
            var path=files.Path("input.mtproj");await new ProjectStore().SaveFileAsync(path,RealModalFixture.Project(RealModalFixture.Create(true)));
            Assert.True(await vm.OpenProjectAsync(path));Assert.True(vm.PrepareCurrentDynamicsExport());var id=vm.CurrentMeasurement!.Id;
            vm.RealModalBoundRows[1].MaximumDampingPercent="42";vm.ComplexBoundRows[0].MinimumHz="unfinished";
            Assert.True(vm.AddMeasurement());await Dispatcher.Yield(DispatcherPriority.DataBind);
            vm.SelectedMeasurement=vm.Measurements.Single(m=>m.Id==id);await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal("42",vm.RealModalBoundRows[1].MaximumDampingPercent);
            Assert.Equal("unfinished",vm.ComplexBoundRows[0].MinimumHz);
        }
        finally{BindingOperations.ClearAllBindings(preview);preview.DataContext=null;vm.DisposeSignals();}
    });
    [Fact]
    public Task WorkflowAuditMeasurementMetadataRefreshesDisplayedAndExportedInterpretation()=>OnDispatcher(async()=>
    {
        using var files=new Files();var vm=new MainWindowViewModel(new NoHardware());
        try
        {
            var path=files.Path("input.mtproj");
            await new ProjectStore().SaveFileAsync(path,RealModalFixture.Project(RealModalFixture.Create(true)));
            Assert.True(await vm.OpenProjectAsync(path),vm.ErrorMessage);await vm.FitRealModalAsync();
            vm.SelectedEquivalentParameter=vm.CurrentEquivalentParameters[1];
            var detail=new TextBlock{DataContext=vm};detail.SetBinding(TextBlock.TextProperty,new Binding(nameof(vm.CurrentEquivalentDetail)));
            await Dispatcher.Yield(DispatcherPriority.DataBind);Assert.Contains("带符号传递等效参数",detail.Text);
            vm.MeasurementSetup.ResponsePoint=vm.MeasurementSetup.ExcitationPoint;
            vm.MeasurementSetup.ResponseDirection=vm.MeasurementSetup.ExcitationDirection;
            Assert.True(vm.ApplyMeasurement(),vm.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Contains("带符号数学等效参数",detail.Text);
            Assert.True(vm.PrepareCurrentDynamicsExport());Assert.True(await vm.ExportResultsAsync(files.Path("参数.csv")),vm.ErrorMessage);
            var rows=ExportCsv.Read(await File.ReadAllTextAsync(files.Path("参数.csv")));
            Assert.Contains(rows[1]["参数含义"],detail.Text);
            BindingOperations.ClearAllBindings(detail);detail.DataContext=null;
        }
        finally {vm.DisposeSignals();}
    });
}
