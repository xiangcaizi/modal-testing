using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory]
    [InlineData(false, "force")][InlineData(true, "force")]
    [InlineData(false, "response")][InlineData(true, "response")]
    [InlineData(false, "phase")][InlineData(true, "phase")]
    [InlineData(false, "partial")][InlineData(true, "partial")]
    public Task EmptyTransferChartsKeepDomainAndExplainMissingCurves(bool impact, string state) => OnDispatcher(async () =>
    {
        var vm = new MainWindowViewModel(new NoHardware());
        var s = H1BandFixture.EmptyPlotSpectrum(impact, state); var fingerprint = s.Fingerprint;
        var editor = new SignalTransferEditorModel(vm, s.Source.Header, s.Source.Options);
        foreach (var response in editor.Responses) response.Included = response.Index == s.Source.ResponseChannel;
        if (s.Source.Impacts is { } review) editor.RestoreImpacts(review);
        editor.Publish([s]); editor.TabIndex = 2;
        var view = new SignalTransferView(editor); var window = TransferTestWindow(view);
        try
        {
            window.Show(); await TransferIdle(window);
            if (state == "phase") editor.Curve = 1;
            var affected = state == "response" ? editor.ResponseSpectrumPlot! : editor.H1Plot!;
            ((IPlotModel)affected).Update(true);
            Assert.InRange(affected.Axes[0].ActualMaximum, 512, 518);
            foreach (var curve in new[] { 0, 1, 2, 3 })
            {
                editor.Curve = curve;
                foreach (var plot in TransferFocusPlots(editor))
                {
                    ((IPlotModel)plot).Update(true);
                    Assert.Equal(0, plot.Axes[0].ActualMinimum, 8); Assert.Equal(512, plot.Axes[0].ActualMaximum, 8);
                }
                editor.MinimumHz = "100"; editor.MaximumHz = "140"; editor.FocusBand();
                foreach (var plot in TransferFocusPlots(editor)) CheckFrequencyRange(plot, 100, 140);
                editor.ResetFrequencyZoom();
            }
            editor.Curve = 1; await TransferIdle(window);
            var notice = Assert.IsType<TextBlock>(view.FindName("H1Notice"));
            Assert.Equal(state != "partial", notice.Text.Length > 0);
            editor.ChartTabIndex = 2; await TransferIdle(window);
            Assert.Equal(state == "force", Assert.IsType<TextBlock>(view.FindName("ForceSpectrumNotice")).Text.Length > 0);
            editor.ChartTabIndex = 3; await TransferIdle(window);
            Assert.Equal(state == "response", Assert.IsType<TextBlock>(view.FindName("ResponseSpectrumNotice")).Text.Length > 0);
            if (state is "phase" or "response")
            {
                Assert.All(s.Bins, b => Assert.Equal(0, b.Magnitude));
                Assert.All(((LineSeries)editor.H1Plot!.Series[0]).Points, p => Assert.True(double.IsNaN(p.Y)));
                editor.Curve = 0; await TransferIdle(window); Assert.Empty(notice.Text);
                Assert.All(((LineSeries)editor.H1Plot!.Series[0]).Points, p => Assert.Equal(0, p.Y));
            }
            if (state == "phase") Assert.All(s.Bins, b => Assert.Equal(0, b.Coherence));
            if (state == "partial") Assert.All(s.Bins.Where(b => b.FrequencyHz is >= 100 and <= 140), b => Assert.Equal(2, b.Real));
            var restored = SignalTransferEditorModel.RestoreDraft(vm, editor.CaptureDraft(s.Source.Footer.SampleCount));
            restored.ResetFrequencyZoom();
            foreach (var plot in TransferFocusPlots(restored)) CheckFrequencyRange(plot, 0, 512);
            Assert.Equal(editor.H1Notice, restored.H1Notice);
            Assert.Equal(editor.ForceSpectrumNotice, restored.ForceSpectrumNotice);
            Assert.Equal(editor.ResponseSpectrumNotice, restored.ResponseSpectrumNotice);
            Assert.Equal(fingerprint, restored.SelectedResult!.Fingerprint);
            var archived = new SignalTransferEditorModel(vm, s.Source.Header, s.Source.Options, saved: true, savedResponse: s.Source.ResponseChannel);
            archived.Publish([s]); archived.Busy = true; archived.ResetFrequencyZoom();
            foreach (var plot in TransferFocusPlots(archived)) CheckFrequencyRange(plot, 0, 512);
            var healthy = H1BandFixture.Spectrum(impact); editor.Publish([healthy]); await TransferIdle(window);
            Assert.Empty(notice.Text); Assert.Equal(fingerprint, s.Fingerprint);
        }
        finally { view.DataContext = null; window.Close(); vm.DisposeSignals(); }
    });
}
