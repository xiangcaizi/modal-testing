using System.Globalization;
using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Theory]
    [InlineData("order")][InlineData("tolerance")][InlineData("damping")]
    [InlineData("band")][InlineData("outside")][InlineData("points")]
    public async Task InvalidSingleScanDraftDisablesStartBeforeSubmitting(string field)
    {
        var vm = await Prepare(); var result = vm.AdvancedModal;
        Assert.True(vm.RunAnalysisCommand.CanExecute(null));
        var notifications = 0; vm.RunAnalysisCommand.CanExecuteChanged += (_, _) => notifications++;
        switch (field)
        {
            case "order": vm.AdvancedHighOrder = "4.0"; break;
            case "tolerance": vm.AdvancedFrequencyTolerance = "NaN"; break;
            case "damping": vm.AdvancedDampingTolerance = "Infinity"; break;
            case "band": vm.AnalysisMinimum = ""; break;
            case "outside": vm.AnalysisMaximum = (vm.Data!.MaximumFrequencyHz + 1).ToString("R", CultureInfo.InvariantCulture); break;
            case "points": vm.AnalysisMaximum = (double.Parse(vm.AnalysisMinimum, CultureInfo.InvariantCulture) + .00001).ToString("R", CultureInfo.InvariantCulture); break;
        }
        Assert.False(vm.CanRunAnalysis); Assert.False(vm.RunAnalysisCommand.CanExecute(null)); Assert.True(notifications > 0);
        Assert.NotEmpty(vm.SingleScanInputError);
        Assert.Same(result, vm.AdvancedModal); Assert.False(vm.IsDirty);
        Assert.True(vm.RestoreSingleScanSettings()); Assert.True(vm.RunAnalysisCommand.CanExecute(null));
        vm.DisposeSignals();
    }

    [Theory][InlineData(ModalIdentificationMethod.Lscf)][InlineData(ModalIdentificationMethod.VectorFitting)]
    public async Task ScanInputCorrectionRestoresBothAlgorithmsWithoutComputing(ModalIdentificationMethod method)
    {
        var vm = await Prepare(); vm.AdvancedIdentification = vm.ModalIdentificationMethods.Single(m => m.Method == method);
        var previous = vm.AdvancedHighOrder; vm.AdvancedHighOrder = "999999999999999999999999";
        Assert.False(vm.RunAnalysisCommand.CanExecute(null)); Assert.Contains("最高模型阶次", vm.SingleScanInputError);
        vm.AdvancedHighOrder = previous; Assert.Empty(vm.SingleScanInputError); Assert.True(vm.RunAnalysisCommand.CanExecute(null));
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Single);
        vm.AdvancedHighOrder = "bad"; Assert.Empty(vm.SingleScanInputError); Assert.True(vm.CanRunAnalysis);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
        Assert.Contains("最高模型阶次", vm.SingleScanInputError); Assert.False(vm.CanRunAnalysis);
        vm.DisposeSignals();
    }

    [Theory][InlineData(SingleModalResultKind.Original)][InlineData(SingleModalResultKind.ComplexRefinement)][InlineData(SingleModalResultKind.RealModal)]
    public async Task InvalidScanDraftKeepsCalculatedResultsAndExportsUsable(SingleModalResultKind kind)
    {
        var vm = await Prepare();
        if (kind == SingleModalResultKind.RealModal) await vm.FitRealModalAsync();
        else if (kind == SingleModalResultKind.ComplexRefinement) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.True(vm.SelectSingleModalResult(kind)); Assert.True(await vm.SaveProjectAsync(PathOf("valid.mtproj")), vm.ErrorMessage);
        var result = vm.AdvancedModal;
        Assert.True(await vm.ExportCurrentModalParametersAsync(PathOf("before.csv")), vm.ErrorMessage);
        vm.AdvancedHighOrder = "bad";
        await vm.RunAnalysisAsync(); Assert.Contains(vm.SingleScanInputError, vm.ErrorMessage);
        await vm.ScanAdvancedAsync(); Assert.Contains(vm.SingleScanInputError, vm.ErrorMessage);
        Assert.Same(result, vm.AdvancedModal); Assert.False(vm.IsDirty); Assert.False(vm.IsBusy);
        Assert.True(await vm.ExportCurrentModalParametersAsync(PathOf("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathOf("before.csv")), await File.ReadAllTextAsync(PathOf("after.csv")));
        Assert.True(await vm.SaveProjectAsync(PathOf("pending.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("pending.mtproj")), vm.ErrorMessage);
        Assert.Empty(vm.SingleScanInputError); Assert.Equal(kind, vm.AdvancedModal!.CurrentResult);
        Assert.True(vm.CanRunAnalysis); vm.DisposeSignals();
    }

    [Theory][InlineData(true)][InlineData(false)]
    public async Task NewInputRevalidatesZeroOrConstantFrfAndReopeningRestoresValidState(bool zero)
    {
        var vm = await Prepare(); Assert.Empty(vm.SingleScanInputError);
        var definition = MeasurementDefinition.Unspecified();
        var response = new FrequencyResponse(Enumerable.Range(10, 240).Select(f => new FrfSample(f, zero ? Complex.Zero : Complex.One)),
            FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "constant-input");
        var path = PathOf("constant.mtproj");
        await new ProjectStore().SaveFileAsync(path, new([new(definition, new(response, view: new(10, 249, CurveKind.Magnitude)))], definition.Id));
        Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
        Assert.Contains(zero ? "全零" : "变化不足", vm.SingleScanInputError); Assert.False(vm.CanRunAnalysis);
        Assert.True(await vm.OpenProjectAsync(PathOf("input.mtproj")), vm.ErrorMessage);
        Assert.Empty(vm.SingleScanInputError); Assert.True(vm.CanRunAnalysis); vm.DisposeSignals();
    }
}

public sealed partial class CommonCurrentWorkflowTests
{
    [Theory]
    [InlineData(false, "order", "最高模型阶次")][InlineData(true, "order", "最高次数")]
    [InlineData(false, "frequency", "频率容差")][InlineData(true, "frequency", "频率容差")]
    [InlineData(false, "band", "起始频率")][InlineData(true, "band", "起始频率")]
    public async Task CommonScanParsingNamesTheInvalidFieldInChinese(bool matrix, string field, string label)
    {
        var vm = await Open(matrix); var result = vm.CommonCurrent;
        var command = matrix ? vm.ScanPolyCommand : vm.ScanSharedAdvancedCommand;
        Assert.True(command.CanExecute(null));
        if (field == "order") { if (matrix) vm.PolyHighDegree = "bad"; else vm.SharedHighOrder = "bad"; }
        else if (field == "frequency") { if (matrix) vm.PolyFrequencyTolerance = "NaN"; else vm.SharedFrequencyTolerance = "NaN"; }
        else vm.SharedMinimum = "";
        Assert.False(command.CanExecute(null));
        Assert.Contains(label, matrix ? vm.PolyInputError : vm.SharedInputError);
        Assert.Same(result, vm.CommonCurrent); Assert.False(vm.IsDirty);
        Assert.True(vm.RestoreCommonScanSettings()); Assert.True(command.CanExecute(null));
        vm.DisposeSignals();
    }
}
