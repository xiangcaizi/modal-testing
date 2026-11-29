using System.Globalization;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public Task ModalViewRangesStayPreciseAndDoNotChangeSavedResults(int path, int kind) => OnDispatcher(async () =>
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
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
            Assert.True(model.HasViewRange); Assert.Equal("15", model.ViewMinimum); Assert.Equal("60", model.ViewMaximum);

            // A selected mode outside a previously zoomed band needs an explicit way back into view.
            model.Cards[0].Primary.Axes[0].Zoom(26.5, 27.5);
            Assert.Equal("26.5", model.ViewMinimum); Assert.Equal("27.5", model.ViewMaximum);
            model.SelectedMode = model.Modes.Last(); Assert.True(model.SelectedMode!.FrequencyHz > 27.5);
            model.LocateModeCommand.Execute(null);
            Check(model.SelectedMode.FrequencyHz - .5, model.SelectedMode.FrequencyHz + .5);

            var plots = model.Cards.SelectMany(c => new[] { c.Primary, c.Phase! }).ToArray();
            foreach (var p in plots) p.Axes[1].Zoom(-1, 1);
            model.ViewMinimum = "2.71234567890123e1"; model.ViewMaximum = "27.1234567990123";
            Assert.Empty(model.ViewRangeError); model.ApplyViewRangeCommand.Execute(null);
            Check(27.1234567890123, 27.1234567990123);
            foreach (var p in plots) { Assert.Equal(-1, p.Axes[1].ActualMinimum); Assert.Equal(1, p.Axes[1].ActualMaximum); }
            Assert.Equal(27.1234567890123, double.Parse(model.ViewMinimum, CultureInfo.InvariantCulture));

            foreach (var (minimum, maximum, error) in new[]
            {
                ("", "30", "起始频率"), ("NaN", "30", "起始频率"), ("Infinity", "30", "起始频率"),
                ("26", "bad", "结束频率"), ("26", "1e999", "结束频率"), ("26", "NaN", "结束频率"),
                ("30", "26", "大于"), ("26", "26", "大于"), ("14", "30", "15—60"), ("26", "61", "15—60")
            })
            {
                model.ViewMinimum = minimum; model.ViewMaximum = maximum;
                Assert.Contains(error, model.ViewRangeError); Assert.False(model.ApplyViewRangeCommand.CanExecute(null));
                model.ApplyViewRangeCommand.Execute(null); Check(27.1234567890123, 27.1234567990123);
            }
            model.ViewMinimum = "bad"; model.Presentation = "相位";
            Assert.Equal("bad", model.ViewMinimum); Check(27.1234567890123, 27.1234567990123);
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent); Assert.False(vm.IsDirty);
            model.SelectedResultKey = "Original";
            Assert.Equal("bad", model.ViewMinimum); Assert.False(model.ApplyViewRangeCommand.CanExecute(null));
            model.SelectedResultKey = ((SingleModalResultKind)kind).ToString();
            model.ResetCommand.Execute(null); Check(15, 60); Assert.Empty(model.ViewRangeError);
            model.ViewMinimum = "bad"; model.ResetCommand.Execute(null); Assert.Equal("15", model.ViewMinimum);

            model.ViewMinimum = "15"; model.ViewMaximum = "59"; model.ApplyViewRangeCommand.Execute(null);
            model.SelectedMode = model.Modes.First(); model.LocateModeCommand.Execute(null); Check(15, 59);
            model.Presentation = "幅值 + 相位"; Check(15, 59);
            model.Cards[^1].Phase!.Axes[0].Zoom(25, 32); Check(25, 32);
            Assert.Equal("25", model.ViewMinimum); Assert.Equal("32", model.ViewMaximum);
            // Selecting another result is already an explicit project edit; save that selection before checking view-only edits.
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            model.ViewMinimum = "26"; model.ViewMaximum = "31"; model.ApplyViewRangeCommand.Execute(null);
            model.LocateModeCommand.Execute(null); Assert.False(vm.IsDirty);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.Equal(((SingleModalResultKind)kind).ToString(), model.SelectedResultKey);
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
            }
            Assert.Equal("Original", model.SelectedResultKey); Assert.True(model.LocateModeCommand.CanExecute(null));
            Assert.Empty(model.ViewRangeError); model.ApplyViewRangeCommand.Execute(null);
            vm.NewProject(); Assert.False(model.HasViewRange); Assert.Empty(model.ViewMinimum); Assert.Empty(model.ViewMaximum);
            Assert.Empty(model.ViewRangeError); Assert.False(model.ApplyViewRangeCommand.CanExecute(null)); Assert.False(model.LocateModeCommand.CanExecute(null));
            Assert.Equal(0, hardware.OpenCalls);

            void Check(double low, double high)
            {
                foreach (var card in model.Cards)
                    foreach (var p in card.Phase is null ? new[] { card.Primary } : new[] { card.Primary, card.Phase })
                    {
                        ((IPlotModel)p).Update(true);
                        Assert.Equal(low, p.Axes[0].ActualMinimum); Assert.Equal(high, p.Axes[0].ActualMaximum);
                    }
            }
        }
        finally { vm.DisposeSignals(); }
    });
}
