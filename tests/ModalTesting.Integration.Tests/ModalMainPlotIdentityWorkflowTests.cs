using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(1, 2)][InlineData(2, 0)][InlineData(2, 2)]
    public Task MainModalPlotsIdentifyCurrentAndOriginalCurvesConsistently(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 1 && kind == 2) await vm.RefineSharedRealAsync();
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            using ModalComparisonModel viewer = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            Assert.True(viewer.PrepareExport());
            vm.SelectedExportContentKind = path == 0 ? ExportContent.DynamicsComparison : ExportContent.CommonCurves;
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            foreach (var form in new[] { "幅值", "相位", "实部", "虚部" })
            {
                if (path == 0) vm.AnalysisCurve = vm.Curves.Single(c => c.Label == form); else vm.CommonCurve = form;
                viewer.Presentation = form;
                foreach (var overlay in new[] { false, true, false })
                {
                    viewer.CompareOriginal = overlay;
                    Check();
                }
            }
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            viewer.Presentation = path == 0 ? vm.AnalysisCurve.Label : vm.CommonCurve;
            Check();
            Assert.False(vm.IsDirty);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                Check();
            }
            Assert.Equal(0, hardware.OpenCalls);

            void Check()
            {
                var fit = path == 0 ? vm.AnalysisResultPlot! : vm.CommonFitPlot!;
                var residual = path == 0 ? vm.AnalysisResidualPlot! : vm.CommonResidualPlot!;
                Assert.Equal(LegendPosition.TopRight, Assert.Single(residual.Legends).LegendPosition);
                var fitLines = fit.Series.Cast<LineSeries>().ToArray();
                var residualLines = residual.Series.Cast<LineSeries>().ToArray();
                var card = viewer.Cards.First(c => path == 0 || c.Channel.Definition.Id == vm.CommonChannelId);
                var viewerLines = card.Primary.Series.Cast<LineSeries>().ToArray();
                Assert.Equal(viewerLines.Select(Identity), fitLines.Select(Identity));
                Assert.Equal(viewerLines.Select(l => l.TrackerFormatString), fitLines.Select(l => l.TrackerFormatString));
                Assert.Equal(fitLines.Skip(1).Select(Identity), residualLines.Select(Identity));
                Assert.All(residualLines, l => Assert.Contains("残差幅值", l.TrackerFormatString));
                Assert.Equal(card.Primary.DefaultFont, fit.DefaultFont);
                Assert.Equal(card.Primary.DefaultFontSize, fit.DefaultFontSize);
                Assert.Equal(fit.DefaultFontSize, residual.DefaultFontSize);
                var samples = new List<IReadOnlyList<FrfSample>> { card.Channel.Samples };
                if (card.Channel.OriginalSamples is { } original) samples.Add(original);
                for (var i = 0; i < samples.Count; i++)
                    Assert.Equal(card.Channel.Input.Select((s, k) => new DataPoint(s.FrequencyHz, (s.Value - samples[i][k].Value).Magnitude)), residualLines[i].Points);
            }
            static object Identity(LineSeries line) => (line.Title, line.Color, line.LineStyle, line.StrokeThickness);
        }
        finally { vm.DisposeSignals(); }
    });
}
