using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public Task FrequencyViewportH1KeepsBandAcrossFormsAndResponses(bool saved) => OnDispatcher(() =>
    {
        var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var first = SignalTransferFixture.Spectrum();
            var second = new SignalTransferSpectrum(first.Source with { ResponseChannel = 1 },
                first.Bins.Select(b => b.Density));
            var editor = new SignalTransferEditorModel(vm, first.Source.Header, first.Source.Options, saved, 0);
            editor.Publish(saved ? [first] : [first, second], 90, 150);
            var old = editor.H1Plot!; old.Axes[0].Zoom(100, 130);
            editor.Curve = 1; CheckAll();
            old.Axes[0].Zoom(10, 20); CheckAll(); // Detached charts cannot move the current view.
            if (!saved) editor.ResultIndex = 1;
            CheckAll();
            editor.CoherencePlot!.Axes[0].Zoom(105, 125);
            editor.Curve = 3; CheckAll(105, 125);
            Assert.Equal("90", editor.MinimumHz); Assert.Equal("150", editor.MaximumHz);
            Assert.Same(saved ? first : second, editor.SelectedResult);
            foreach (var p in Plots()) ((IPlotModel)p).Update(true);
            if (!saved)
            {
                var draft = editor.CaptureDraft(first.Source.Footer.SampleCount);
                var restored = SignalTransferEditorModel.RestoreDraft(vm, draft);
                CheckFrequencyRange(restored.H1Plot!, 105, 125);
                restored.Curve = 2;
                CheckFrequencyRange(restored.ResponseSpectrumPlot!, 105, 125);
            }
            editor.ResetFrequencyZoom();
            Assert.All(Plots(), CheckAutomaticFrequency);
            editor.Curve = 0;
            Assert.All(Plots(), CheckAutomaticFrequency);
            editor.H1Plot!.Axes[0].Zoom(100, 130);
            editor.Publish([first]);
            Assert.All(Plots(), CheckAutomaticFrequency);
            Assert.Same(first, editor.SelectedResult); Assert.Equal(0, hardware.OpenCalls);
            return Task.CompletedTask;

            PlotModel[] Plots() => [editor.H1Plot!, editor.CoherencePlot!, editor.ForceSpectrumPlot!, editor.ResponseSpectrumPlot!];
            void CheckAll(double low = 100, double high = 130)
            { foreach (var p in Plots()) CheckFrequencyRange(p, low, high); }
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task FrequencyViewportImportedFrfKeepsBandWithoutChangingAnalysisRange() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(0));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            var data = vm.Data; var low = vm.StartFrequency; var high = vm.EndFrequency;
            vm.Plot!.Axes[0].Zoom(25, 45); vm.SelectedCurve = vm.Curves[1];
            CheckFrequencyRange(vm.Plot!, 25, 45);
            Assert.Equal(-180, vm.Plot!.Axes[1].ActualMinimum); // Never reuse amplitude limits for phase.
            vm.SelectedCurve = vm.Curves[2]; CheckFrequencyRange(vm.Plot!, 25, 45);
            Assert.Same(data, vm.Data); Assert.Equal(low, vm.StartFrequency); Assert.Equal(high, vm.EndFrequency);
            vm.ResetZoomCommand.Execute(null); vm.SelectedCurve = vm.Curves[0];
            CheckAutomaticFrequency(vm.Plot!);
            vm.Plot!.Axes[0].Zoom(25, 45); vm.FullRangeCommand.Execute(null);
            CheckAutomaticFrequency(vm.Plot!);
            vm.Plot.Axes[0].Zoom(25, 45);
            vm.StartFrequency = "30"; vm.EndFrequency = "50"; vm.ApplyRangeCommand.Execute(null);
            CheckAutomaticFrequency(vm.Plot);
            vm.Plot.Axes[0].Zoom(35, 45); vm.ApplyRangeCommand.Execute(null);
            CheckFrequencyRange(vm.Plot, 30, 50);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")));
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")));
            Assert.Equal(data!.Samples, vm.Data!.Samples); Assert.False(vm.IsDirty);
            vm.NewProject(); Assert.Null(vm.Plot);
        }
        finally { vm.DisposeSignals(); }
    });

    [Fact]
    public Task FrequencyViewportLegacyH1LinksChartsAndKeepsBandAcrossForms() => OnDispatcher(async () =>
    {
        var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null);
            await vm.ComputeSpectraAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            var result = vm.Spectra;
            vm.CoherencePlot!.Axes[0].Zoom(100, 140);
            CheckFrequencyRange(vm.H1Plot!, 100, 140);
            vm.SpectralCurve = vm.Curves[1];
            CheckFrequencyRange(vm.H1Plot!, 100, 140); CheckFrequencyRange(vm.CoherencePlot!, 100, 140);
            vm.ResetSpectralZoomCommand.Execute(null); vm.SpectralCurve = vm.Curves[2];
            CheckAutomaticFrequency(vm.H1Plot!); CheckAutomaticFrequency(vm.CoherencePlot!);
            Assert.Same(result, vm.Spectra); Assert.Equal(0, hardware.OpenCalls);
            vm.NewProject(); Assert.Null(vm.H1Plot); Assert.Null(vm.CoherencePlot);
        }
        finally { vm.DisposeSignals(); }
    });

    private static void CheckFrequencyRange(PlotModel plot, double low, double high)
    {
        ((IPlotModel)plot).Update(true);
        Assert.Equal(low, plot.Axes[0].ActualMinimum); Assert.Equal(high, plot.Axes[0].ActualMaximum);
    }
    private static void CheckAutomaticFrequency(PlotModel plot)
    {
        ((IPlotModel)plot).Update(true);
        var low = plot.Axes[0].ActualMinimum; var high = plot.Axes[0].ActualMaximum;
        plot.Axes[0].Reset(); ((IPlotModel)plot).Update(true);
        Assert.Equal(low, plot.Axes[0].ActualMinimum); Assert.Equal(high, plot.Axes[0].ActualMaximum);
    }
}
