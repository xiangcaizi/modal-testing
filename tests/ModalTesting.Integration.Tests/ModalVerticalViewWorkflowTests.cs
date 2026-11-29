using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public Task ModalViewerKeepsEachChannelsVerticalZoomWhenChangingPresentation(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            using ModalComparisonModel model = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            vm.SelectedExportContentKind = path == 0 ? ExportContent.DynamicsComparison : ExportContent.CommonCurves;
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
            model.Cards[0].Primary.Axes[0].Zoom(26, 31);
            for (var i = 0; i < model.Cards.Count; i++)
            {
                model.Cards[i].Primary.Axes[1].Zoom(-.001 * (i + 1), .002 * (i + 1));
                model.Cards[i].Phase!.Axes[1].Zoom(-40 - i, 75 + i);
            }
            model.Presentation = "幅值";
            for (var i = 0; i < model.Cards.Count; i++) Check(model.Cards[i].Primary, -.001 * (i + 1), .002 * (i + 1));
            model.Presentation = "相位";
            for (var i = 0; i < model.Cards.Count; i++) Check(model.Cards[i].Primary, -40 - i, 75 + i);
            model.Presentation = "实部"; AssertAuto();
            for (var i = 0; i < model.Cards.Count; i++) model.Cards[i].Primary.Axes[1].Zoom(-.003 * (i + 1), .004 * (i + 1));
            var discardedRealAxis = model.Cards[0].Primary.Axes[1];
            model.Presentation = "虚部"; AssertAuto();
            discardedRealAxis.Zoom(-99, 99);
            for (var i = 0; i < model.Cards.Count; i++) model.Cards[i].Primary.Axes[1].Zoom(-.005 * (i + 1), .006 * (i + 1));
            model.Presentation = "实部";
            for (var i = 0; i < model.Cards.Count; i++) Check(model.Cards[i].Primary, -.003 * (i + 1), .004 * (i + 1));
            model.Presentation = "幅值 + 相位"; CheckPair();
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent); Assert.False(vm.IsDirty);
            if (model.CanCompareOriginal) { model.CompareOriginal = !model.CompareOriginal; CheckPair(); model.CompareOriginal = !model.CompareOriginal; CheckPair(); }
            model.SelectedResultKey = "Original"; CheckPair();
            model.SelectedResultKey = ((SingleModalResultKind)kind).ToString(); CheckPair();
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); CheckPair();
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                CheckPair();
            }
            // Resetting one ordinate by its axis gesture must also remove its remembered range.
            model.Cards[0].Primary.Axes[1].Reset(); model.Presentation = "幅值";
            AssertAuto(0);
            if (model.Cards.Count > 1) Check(model.Cards[1].Primary, -.002, .004);
            // Global reset clears the hidden curve forms too, while frequency history remains frequency-only.
            model.ResetCommand.Execute(null);
            foreach (var form in model.Presentations) { model.Presentation = form; AssertAuto(); }
            model.PreviousViewCommand.Execute(null);
            AssertAuto();
            model.Cards[0].Primary.Axes[1].Zoom(-7, 8);
            await new ProjectStore().SaveFileAsync(files.Path("another.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("another.mtproj")), vm.ErrorMessage); AssertAuto();
            vm.NewProject(); Assert.Empty(model.Cards); Assert.Equal(0, hardware.OpenCalls);

            void CheckPair()
            {
                for (var i = 0; i < model.Cards.Count; i++)
                {
                    Check(model.Cards[i].Primary, -.001 * (i + 1), .002 * (i + 1));
                    Check(model.Cards[i].Phase!, -40 - i, 75 + i);
                }
            }
            void Check(PlotModel plot, double low, double high)
            {
                ((IPlotModel)plot).Update(true);
                Assert.Equal(low, plot.Axes[1].ActualMinimum); Assert.Equal(high, plot.Axes[1].ActualMaximum);
                Assert.Equal(26, plot.Axes[0].ActualMinimum); Assert.Equal(31, plot.Axes[0].ActualMaximum);
            }
            void AssertAuto(int? onlyChannel = null)
            {
                using ModalComparisonModel reference = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
                reference.Presentation = model.Presentation;
                if (model.FrequencyRange is { } range) reference.Cards[0].Primary.Axes[0].Zoom(range.Low, range.High);
                for (var i = 0; i < model.Cards.Count; i++)
                {
                    if (onlyChannel is { } selected && selected != i) continue;
                    var card = model.Cards[i]; var expected = reference.Cards[i];
                    foreach (var pair in card.Phase is null ? new[] { (card.Primary, expected.Primary) } : new[] { (card.Primary, expected.Primary), (card.Phase, expected.Phase!) })
                    {
                        ((IPlotModel)pair.Item1).Update(true); ((IPlotModel)pair.Item2).Update(true);
                        Assert.Equal(pair.Item2.Axes[1].ActualMinimum, pair.Item1.Axes[1].ActualMinimum);
                        Assert.Equal(pair.Item2.Axes[1].ActualMaximum, pair.Item1.Axes[1].ActualMaximum);
                    }
                }
            }
        }
        finally { vm.DisposeSignals(); }
    });
}
