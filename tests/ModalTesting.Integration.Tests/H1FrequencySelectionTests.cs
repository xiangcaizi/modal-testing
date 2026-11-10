using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.TestSupport;
using OxyPlot.Annotations;

namespace ModalTesting.Integration.Tests;
public class H1FrequencySelectionTests
{
    [Fact]
    public void InitialBandIsOnlyCandidateAndTextDragAndFourPlotsAgree()
    {
        var r=SignalTransferFixture.Spectrum(); var vm=new MainWindowViewModel(); var editor=new SignalTransferEditorModel(vm,r.Source.Header,r.Source.Options);
        editor.Responses[1].Included=false;
        editor.Publish([r]); Assert.Contains("仅满足计算条件",editor.BandState); Assert.Contains("Welch 平均",editor.EvidenceSummary);
        Assert.NotNull(editor.ForceSpectrumPlot); Assert.NotNull(editor.ResponseSpectrumPlot);
        editor.SetBandFromPlot(150.8,90.1); Assert.Equal("91",editor.MinimumHz); Assert.Equal("150",editor.MaximumHz); Assert.Contains("用户所选",editor.BandState);
        foreach(var plot in new[]{editor.H1Plot,editor.CoherencePlot,editor.ForceSpectrumPlot,editor.ResponseSpectrumPlot})
        { var mark=Assert.Single(plot!.Annotations.OfType<RectangleAnnotation>()); Assert.Equal(91,mark.MinimumX); Assert.Equal(150,mark.MaximumX); }
        editor.MinimumHz="0"; Assert.Contains("正频率",editor.BandError);
        editor.MinimumHz="-"; Assert.NotEmpty(editor.BandError); Assert.Empty(editor.H1Plot!.Annotations.OfType<RectangleAnnotation>());
        editor.ResetInitialBand(); Assert.Equal("70",editor.MinimumHz); Assert.Equal("170",editor.MaximumHz);
        Assert.Contains("缺口 0",editor.BandEvidence); editor.ChartTabIndex=3; var draft=editor.CaptureDraft(r.Source.Footer.SampleCount);
        var restored=SignalTransferEditorModel.RestoreDraft(vm,draft); Assert.Equal(3,restored.ChartTabIndex); Assert.NotNull(restored.ResponseSpectrumPlot);
    }
    [Fact]
    public void MultiResponseGapNamesTheLimitingResponseAndMissingCoherenceStaysUnavailable()
    {
        var r=SignalTransferFixture.Spectrum(); var source=r.Source with { ResponseChannel=1 };
        var second=new SignalTransferSpectrum(source,r.Bins.Select((b,i)=>i==125?new SpectralDensity():b.Density));
        var editor=new SignalTransferEditorModel(new(),r.Source.Header,r.Source.Options); editor.Publish([r,second]);
        editor.MinimumHz="100"; editor.MaximumHz="150";
        Assert.Contains("响应 2",editor.BandError); Assert.Contains("缺口 1",editor.BandEvidence);
        var one=new SignalTransferSpectrum(r.Source with { Options=r.Source.Options with {SampleCount=1024} },r.Bins.Select(b=>b.Density));
        editor.Publish([one]); Assert.Contains("不可用，未补零",editor.BandEvidence);
    }
    [Fact]
    public void SavedSourceBandCannotBeEdited()
    {
        var r=SignalTransferFixture.Spectrum(); var editor=new SignalTransferEditorModel(new(),r.Source.Header,r.Source.Options,true,0); editor.Publish([r],90,150);
        editor.MinimumHz="80"; editor.SetBandFromPlot(100,120); editor.ResetInitialBand(); Assert.Equal("90",editor.MinimumHz); Assert.Equal("150",editor.MaximumHz);
        Assert.Contains("已归档实际频段",editor.BandState);
    }
}
