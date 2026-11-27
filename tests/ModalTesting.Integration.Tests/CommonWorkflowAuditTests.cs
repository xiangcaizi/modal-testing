using ModalTesting.Core.Models;
using System.IO;
using ModalTesting.Storage.Exports;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false,false)][InlineData(false,true)][InlineData(true,false)][InlineData(true,true)]
    public async Task SavedAnalysisSummaryAndDefaultExportUseItsSelectedCommonResult(bool matrix,bool original)
    {
        var vm=await Open(matrix);await Fit(vm,matrix);Assert.False(vm.HasError,vm.ErrorMessage);
        if(original)Assert.True(vm.SelectCommonResult(CommonModalResultKind.Original));
        var current=vm.CommonCurrent!;vm.AnalysisVersionName="保存当前结果";Assert.True(vm.SaveAnalysisVersion(),vm.ErrorMessage);
        Assert.Equal(current.Modes.Select(m=>m.FrequencyHz),vm.VersionAModes.Select(m=>m.FrequencyHz));
        Assert.Equal(current.Channels.Select(c=>c.RelativeError),current.Channels.Select(c=>vm.VersionA!.Errors[c.Definition.Id]));
        Assert.Contains(current.Label,vm.VersionAOrigin);
        Assert.Equal(ExportContent.CommonParameters,vm.VersionExportContent);
        Assert.True(await vm.ExportAnalysisVersionAsync(PathFor("version-current.csv"),vm.VersionExportContent),vm.ErrorMessage);
        var rows=ExportCsv.Read(await File.ReadAllTextAsync(PathFor("version-current.csv")));
        Assert.All(rows,r=>Assert.Equal(current.Label,r["结果来源"]));
        Assert.Equal(current.Modes.Select(m=>m.FrequencyHz),rows.Select(r=>r.Number("频率 Hz")));
        Assert.True(await vm.SaveProjectAsync(PathFor("named.mtproj")),vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("named.mtproj")),vm.ErrorMessage);
        Assert.Equal(current.Modes.Select(m=>m.FrequencyHz),vm.VersionAModes.Select(m=>m.FrequencyHz));
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task RemovingRefinementKeepsUnsubmittedCandidateAndRangeEdits(bool matrix)
    {
        var vm=await Open(matrix);await Fit(vm,matrix);Assert.False(vm.HasError,vm.ErrorMessage);
        if(matrix)vm.PolyCandidates[0].Included=!vm.PolyCandidates[0].Included;
        else vm.SharedAdvancedRows[0].Included=!vm.SharedAdvancedRows[0].Included;
        var selected=matrix?vm.PolyCandidates.Select(r=>r.Included).ToArray():vm.SharedAdvancedRows.Select(r=>r.Included).ToArray();
        var scan=matrix?(object)vm.Polyreference!.Scan:vm.AdvancedSharedModal!.Scan;
        var editor=matrix?vm.MatrixSearch:vm.SharedSearch;editor.Rows[0].MinimumHz="unfinished";
        vm.SharedMinimum="22.123";
        vm.ClearCommonRefinementCommand.Execute(null);
        Assert.Equal(selected,matrix?vm.PolyCandidates.Select(r=>r.Included):vm.SharedAdvancedRows.Select(r=>r.Included));
        Assert.Equal("22.123",vm.SharedMinimum);Assert.Equal("unfinished",editor.Rows[0].MinimumHz);
        Assert.Same(scan,matrix?(object)vm.Polyreference!.Scan:vm.AdvancedSharedModal!.Scan);
        Assert.Equal(CommonModalResultKind.Original,vm.CommonCurrent!.Kind);Assert.True(vm.CommonSelectionPending);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CorrectingInvalidBatchDefaultUnblocksValidPerModeRanges(bool matrix)
    {
        var vm=await Open(matrix);var editor=matrix?vm.MatrixSearch:vm.SharedSearch;var rows=editor.Rows;
        editor.FrequencyPercent="-1";editor.ApplyDefaults();Assert.NotEmpty(editor.Error);
        editor.FrequencyPercent="20";
        Assert.Empty(editor.Error);Assert.Same(rows,editor.Rows);
        Assert.True((matrix?vm.FitMatrixDynamicsCommand:vm.RefineSharedEqualCommand).CanExecute(null));
    }
}

public sealed partial class RealModalWorkflowTests
{
    [Theory]
    [InlineData(SingleModalResultKind.Original,"原识别结果")]
    [InlineData(SingleModalResultKind.ComplexRefinement,"复数精修结果")]
    [InlineData(SingleModalResultKind.RealModal,"实模态动力学结果")]
    public async Task NamedSingleVersionExportsItsSavedCurrentParametersAndCurves(SingleModalResultKind kind,string origin)
    {
        var vm=await Prepare();await vm.FitRealModalAsync();await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.False(vm.HasError,vm.ErrorMessage);Assert.True(vm.SelectSingleModalResult(kind));
        var result=vm.AdvancedModal!;vm.AnalysisVersionName="本次结果";Assert.True(vm.SaveSingleAnalysisVersion());
        Assert.True(await vm.SaveProjectAsync(PathOf("history.mtproj")),vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("history.mtproj")),vm.ErrorMessage);
        // Changing the working result must not change the saved version's export source.
        Assert.True(vm.SelectSingleModalResult(kind==SingleModalResultKind.Original?SingleModalResultKind.RealModal:SingleModalResultKind.Original));
        Assert.Equal(ExportContent.DynamicsParameters,vm.VersionExportContent);
        Assert.Equal(result.CurrentParameters.Select(p=>p.FrequencyHz),vm.VersionAModes.Select(p=>p.FrequencyHz));
        Assert.True(await vm.ExportAnalysisVersionAsync(PathOf("history-parameters.csv"),vm.VersionExportContent),vm.ErrorMessage);
        var rows=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("history-parameters.csv")));
        Assert.All(rows,r=>Assert.Equal(origin,r["结果来源"]));
        Assert.Equal(result.CurrentParameters.Select(p=>p.FrequencyHz),rows.Select(r=>r.Number("固有频率 (Hz)")));
        Assert.True(await vm.ExportAnalysisVersionAsync(PathOf("history-curves.csv"),ExportContent.DynamicsComparison),vm.ErrorMessage);
        var curves=ExportCsv.Read(await File.ReadAllTextAsync(PathOf("history-curves.csv")));
        Assert.Equal(result.CurrentSamples.Select(s=>s.FrequencyHz),curves.Select(r=>r.Number("频率 (Hz)")));
        Assert.Equal(result.CurrentSamples.Select(s=>s.Value.Real),curves.Select(r=>r.Number("模型频响实部 (m/N)")));
        Assert.Equal(result.CurrentSamples.Select(s=>s.Value.Imaginary),curves.Select(r=>r.Number("模型频响虚部 (m/N)")));
    }
}
