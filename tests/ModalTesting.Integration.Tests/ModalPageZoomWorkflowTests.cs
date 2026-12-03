using ModalTesting.Core.Models;
using System.IO;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(1, 2)][InlineData(2, 0)][InlineData(2, 2)]
    [InlineData(3, 0)][InlineData(4, 0)]
    public Task MainModalPlotsKeepIndependentVerticalZoomLikeTheLinkedViewer(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            var local = SharedModalFixture.Create();
            var project = path == 3 ? new ModalProject(local, local[0].Definition.Id, sharedModal: SharedModalFixture.Exact(local)) :
                path == 4 ? new ModalProject([local[2]], local[2].Definition.Id) : ModalPlotFixture.Create(path);
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), project);
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 4)
            {
                vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = "205"; vm.AnalysisSeeds = "120,175";
                await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            }
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 1 && kind == 2) await vm.RefineSharedRealAsync();
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            using ModalComparisonModel viewer = path is 0 or 4 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            Assert.True(viewer.PrepareExport());
            vm.SelectedExportContentKind = path == 0 ? ExportContent.DynamicsComparison : path < 3 ? ExportContent.CommonCurves : ExportContent.Comparison;
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            SetForm("幅值");
            var fit = Fit(); var residual = Residual();
            var low = fit.Axes[0].Minimum + 1; var high = fit.Axes[0].Maximum - 1;
            fit.Axes[0].Zoom(low, high);
            fit.Axes[1].Zoom(-.001, .002); residual.Axes[1].Zoom(0, .0003);
            SetForm("相位");
            fit.Axes[1].Zoom(-99, 99); // Old plot instances must no longer affect the retained range.
            Fit().Axes[1].Zoom(-30, 60); Residual().Axes[1].Zoom(0, .0007);
            SetForm("幅值");
            Check(Fit(), -.001, .002); Check(Residual(), 0, .0007);
            SetForm("相位"); Check(Fit(), -30, 60); Check(Residual(), 0, .0007);
            if (path is 1 or 2 or 3)
            {
                SelectChannel(1); AssertAuto(); Fit().Axes[1].Zoom(-80, 100); Residual().Axes[1].Zoom(0, .009);
                SelectChannel(0); Check(Fit(), -30, 60); Check(Residual(), 0, .0007);
                SelectChannel(1); Check(Fit(), -80, 100); Check(Residual(), 0, .009);
                SelectChannel(0);
            }
            if (kind > 0)
            {
                viewer.CompareOriginal = true; Check(Fit(), -30, 60); Check(Residual(), 0, .0007);
                viewer.SelectedResultKey = "Original"; Check(Fit(), -30, 60);
                viewer.SelectedResultKey = ((SingleModalResultKind)kind).ToString(); Check(Fit(), -30, 60);
            }
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            SetForm("相位"); Check(Fit(), -30, 60); Check(Residual(), 0, .0007);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.False(vm.IsDirty);
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                Check(Fit(), -30, 60); Check(Residual(), 0, .0007);
            }
            // The axis reset clears only that quantity; global reset clears hidden forms and channels as well.
            Fit().Axes[1].Reset(); SetForm("幅值"); Check(Fit(), -.001, .002);
            SetForm("相位"); AssertAuto(includeResidual: false);
            (path is 0 or 4 ? vm.ResetAnalysisZoomCommand : path == 3 ? vm.ResetSharedLocalZoomCommand : vm.ResetCommonZoomCommand).Execute(null);
            foreach (var form in new[] { "幅值", "相位", "实部", "虚部" }) { SetForm(form); AssertAuto(); }
            if (path is 1 or 2 or 3) { SelectChannel(1); SetForm("相位"); AssertAuto(); }
            Fit().Axes[1].Zoom(-7, 8);
            vm.NewProject();
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            SetForm("相位"); AssertAuto();

            void SelectChannel(int index)
            {
                if (path == 3) vm.SelectedSharedPoint = vm.SharedPoints[index];
                else vm.CommonChannel = vm.CommonChannels[index];
            }
            void AssertAuto(bool includeResidual = true)
            {
                foreach (var plot in includeResidual ? new[] { Fit(), Residual() } : new[] { Fit() })
                {
                    ((IPlotModel)plot).Update(true);
                    var actual = (plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum);
                    plot.Axes[1].Reset(); ((IPlotModel)plot).Update(true);
                    Assert.Equal(actual, (plot.Axes[1].ActualMinimum, plot.Axes[1].ActualMaximum));
                }
            }
        }
        finally { vm.DisposeSignals(); }
        PlotModel Fit() => path is 0 or 4 ? vm.AnalysisResultPlot! : path == 3 ? vm.SharedFitPlot! : vm.CommonFitPlot!;
        PlotModel Residual() => path is 0 or 4 ? vm.AnalysisResidualPlot! : path == 3 ? vm.SharedResidualPlot! : vm.CommonResidualPlot!;
        void SetForm(string form)
        {
            if (path is 0 or 4) vm.AnalysisCurve = vm.Curves.Single(c => c.Label == form);
            else if (path == 3) vm.SharedLocalCurve = form;
            else vm.CommonCurve = form;
        }
        static void Check(PlotModel plot, double low, double high)
        {
            ((IPlotModel)plot).Update(true);
            Assert.Equal(low, plot.Axes[1].ActualMinimum); Assert.Equal(high, plot.Axes[1].ActualMaximum);
        }
    });
}
