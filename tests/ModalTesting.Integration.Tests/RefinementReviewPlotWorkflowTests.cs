using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory] [InlineData(false, false)] [InlineData(false, true)] [InlineData(true, false)] [InlineData(true, true)]
    public Task RefinementReviewPlotsMatchComplexResidualsMetricsAndSavedExports(bool shared, bool missingNoise) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            var items = NoisySharedFixture.Create(.001);
            if (missingNoise) items = items.Select(m => new Measurement(m.Definition, new(m.Data.Frf, view: m.Data.View))).ToArray();
            var path = files.Path("review.mtproj");
            await new ProjectStore().SaveFileAsync(path, shared ? new(items, items[0].Definition.Id) : new([items[1]], items[1].Definition.Id));
            Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            if (shared)
            {
                vm.UseSharedAdvanced = true; vm.SharedReferenceConfirmed = true; vm.SharedHighOrder = "20";
                await vm.ScanSharedAdvancedAsync(); vm.SuggestSharedAdvancedCommand.Execute(null); await vm.ReconstructSharedAdvancedAsync();
                await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            }
            else
            {
                vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20";
                await vm.RunAnalysisAsync(); vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync();
                await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            }
            Assert.False(vm.HasError, vm.ErrorMessage);
            SharedModalRefinement Refined() => shared ? vm.AdvancedSharedModal!.Refinement! : vm.AdvancedModal!.Refinement!;
            var refined = Refined(); var evidence = JsonSerializer.Serialize(refined.Review.Poles);
            async Task<string> Csv(string name, ExportContent content)
            {
                var file = files.Path(name);
                await new ResultExportWriter().WriteFileAsync(file, ResultExport.Prepare(vm.CaptureProject(),
                    new(shared ? ExportSource.AdvancedSharedModes : ExportSource.AdvancedModes, content, ExportFormat.Csv)));
                return await File.ReadAllTextAsync(file);
            }
            var beforeCsv = await Csv("before.csv", ExportContent.RefinementComparison);
            var parameters = await Csv("parameters.csv", ExportContent.RefinementParameters);
            foreach (var pole in refined.Review.Poles)
            {
                if (shared) vm.RefinementReviewPole = vm.RefinementReviewPoles.Single(r => r.Evidence.PoleKey == pole.PoleKey);
                else vm.SingleReviewSelection = vm.SingleReviewRows.Single(r => r.Evidence.PoleKey == pole.PoleKey);
                for (var c = 0; c < pole.Channels.Count; c++)
                {
                    if (shared) vm.RefinementReviewChannel = vm.RefinementReviewChannels.Single(r => r.Evidence.MeasurementId == pole.Channels[c].MeasurementId);
                    var baseline = shared ? vm.AdvancedSharedModal!.Channels[c] : vm.AdvancedModal!;
                    var plot = shared ? vm.RefinementReviewPlot! : vm.SingleReviewPlot!;
                    var indices = Enumerable.Range(0, baseline.Band.Count).Where(k => baseline.Band[k].FrequencyHz >= pole.MinimumHz && baseline.Band[k].FrequencyHz <= pole.MaximumHz).ToArray();
                    Assert.Equal(pole.Rows, indices.Length); Assert.Equal(missingNoise ? 2 : 3, plot.Series.Count);
                    var squaredInput = indices.Sum(k => Math.Pow(baseline.Band[k].Magnitude, 2));
                    var oldError = indices.Select(k => (baseline.Band[k].Value - baseline.Samples[k].Value).Magnitude).ToArray();
                    var newError = indices.Select(k => (baseline.Band[k].Value - refined.Samples[c][k].Value).Magnitude).ToArray();
                    Assert.Equal(Math.Sqrt(oldError.Sum(e => e * e) / squaredInput), pole.Channels[c].BeforeLocalError, 11);
                    Assert.Equal(Math.Sqrt(newError.Sum(e => e * e) / squaredInput), pole.Channels[c].AfterLocalError, 11);
                    if (!missingNoise)
                    {
                        var std = refined.Review.NoiseProfiles[c].Values!;
                        Assert.Equal(Math.Sqrt(indices.Select((k, j) => Math.Pow(newError[j] / std[k]!.Value, 2)).Average()), pole.Channels[c].AfterResidualToNoise!.Value, 10);
                    }
                    _ = new SvgExporter { Width = 900, Height = 480 }.ExportToString(plot);
                    foreach (var (series, index) in plot.Series.Cast<LineSeries>().Select((s, i) => (s, i)))
                    {
                        var expected = index == 0 ? oldError : index == 1 ? newError : indices.Select(k => refined.Review.NoiseProfiles[c].Values![k]!.Value).ToArray();
                        Assert.Equal(indices.Length, series.Points.Count);
                        for (var j = 0; j < indices.Length; j++)
                            if (expected[j] > 0) { Assert.Equal(baseline.Band[indices[j]].FrequencyHz, series.Points[j].X); Assert.Equal(expected[j], series.Points[j].Y); }
                        var a = series.Points[series.Points.Count / 2 - 1]; var b = series.Points[series.Points.Count / 2];
                        var target = series.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2));
                        var hit = series.GetNearestPoint(target, true) ?? series.GetNearestPoint(target, false);
                        Assert.NotNull(hit); Assert.Contains(hit.DataPoint, series.Points);
                        Assert.Contains("Hz", hit.Text); Assert.Contains("m/N", hit.Text); Assert.False(series.CanTrackerInterpolatePoints);
                    }
                    Assert.Equal(new[] { "原重构残差", "精修残差" }, plot.Series.Take(2).Select(s => s.Title));
                    CheckSignalAxisTicks(plot, 0, pole.BeforeHz, pole.BeforeHz + .00001);
                }
            }
            Assert.Equal(evidence, JsonSerializer.Serialize(Refined().Review.Poles)); Assert.Same(refined, Refined());
            Assert.Equal(beforeCsv, await Csv("after.csv", ExportContent.RefinementComparison));
            Assert.True(await vm.SaveProjectAsync(path), vm.ErrorMessage); Assert.True(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Assert.Equal(evidence, JsonSerializer.Serialize(Refined().Review.Poles));
            Assert.Equal(beforeCsv, await Csv("reopened.csv", ExportContent.RefinementComparison));
            Assert.Equal(parameters, await Csv("parameters-reopened.csv", ExportContent.RefinementParameters));
            if (shared) { vm.ClearSharedRefinementCommand.Execute(null); Assert.Null(vm.RefinementReviewPlot); }
            else { vm.ClearSingleRefinementCommand.Execute(null); Assert.Null(vm.SingleReviewPlot); }
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });
}
