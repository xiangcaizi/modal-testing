using System.IO;
using System.Globalization;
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
    public Task PreviousModalViewRestoresRangesWithoutChangingResults(int path, int kind) => OnDispatcher(async () =>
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
            Assert.False(model.PreviousViewCommand.CanExecute(null));
            Apply(26.1234567890123, 31.1234567890123); Apply(27, 30); Apply(27, 30);
            model.SelectedMode = model.Modes.Last(); model.LocateModeCommand.Execute(null);
            model.PreviousViewCommand.Execute(null); Check(27, 30);
            foreach (var card in model.Cards) { card.Primary.Axes[1].Zoom(-1, 1); card.Phase!.Axes[1].Zoom(-180, 180); }
            model.ViewMinimum = "bad"; model.PreviousViewCommand.Execute(null); Check(26.1234567890123, 31.1234567890123);
            Assert.Empty(model.ViewRangeError);
            foreach (var card in model.Cards) { Assert.Equal(-1, card.Primary.Axes[1].ActualMinimum); Assert.Equal(1, card.Primary.Axes[1].ActualMaximum); }
            model.PreviousViewCommand.Execute(null); Check(15, 60); Assert.False(model.PreviousViewCommand.CanExecute(null));
            model.Cards[0].Primary.Axes[0].Zoom(25, 40);
            model.Cards[0].Primary.Axes[0].Zoom(26, 39);
            model.Cards[^1].Phase!.Axes[0].Zoom(27, 38);
            model.PreviousViewCommand.Execute(null); Check(15, 60); Assert.False(model.PreviousViewCommand.CanExecute(null));
            Apply(26, 31); model.ResetCommand.Execute(null); model.ResetCommand.Execute(null);
            model.PreviousViewCommand.Execute(null); Check(26, 31);
            model.PreviousViewCommand.Execute(null); Check(15, 60); Assert.False(model.PreviousViewCommand.CanExecute(null));
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent); Assert.False(vm.IsDirty);

            Apply(26, 31); Apply(27, 30);
            model.Presentation = "虚部"; model.SelectedResultKey = "Original";
            model.PreviousViewCommand.Execute(null); Check(26, 31);
            model.SelectedResultKey = ((SingleModalResultKind)kind).ToString();
            model.PreviousViewCommand.Execute(null); Check(15, 60);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Apply(26, 31); Apply(27, 30);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            model.PreviousViewCommand.Execute(null); Check(26, 31);
            Assert.False(vm.IsDirty);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
            }
            Assert.Equal("Original", model.SelectedResultKey);
            model.PreviousViewCommand.Execute(null); Check(15, 60);
            Apply(27, 30);
            await new ProjectStore().SaveFileAsync(files.Path("another.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("another.mtproj")), vm.ErrorMessage);
            Assert.False(model.PreviousViewCommand.CanExecute(null)); Check(15, 60);
            Apply(27, 30); vm.NewProject(); Assert.False(model.PreviousViewCommand.CanExecute(null));
            Assert.Empty(model.ViewMinimum); Assert.Empty(model.Cards); Assert.Equal(0, hardware.OpenCalls);

            void Apply(double low, double high)
            {
                model.ViewMinimum = low.ToString("R", CultureInfo.InvariantCulture); model.ViewMaximum = high.ToString("R", CultureInfo.InvariantCulture);
                model.ApplyViewRangeCommand.Execute(null); Check(low, high);
            }
            void Check(double low, double high)
            {
                foreach (var card in model.Cards)
                    foreach (var plot in card.Phase is null ? new[] { card.Primary } : new[] { card.Primary, card.Phase })
                    {
                        ((IPlotModel)plot).Update(true); Assert.Equal(low, plot.Axes[0].ActualMinimum); Assert.Equal(high, plot.Axes[0].ActualMaximum);
                    }
                Assert.Equal(low, double.Parse(model.ViewMinimum, CultureInfo.InvariantCulture));
                Assert.Equal(high, double.Parse(model.ViewMaximum, CultureInfo.InvariantCulture));
            }
        }
        finally { vm.DisposeSignals(); }
    });
}

public sealed class ModalViewHistoryTests
{
    [Fact]
    public void ContinuousGesturesGroupButPausesExplicitChangesAndBackStartNewSteps()
    {
        var clock = new ViewClock(); var history = new ModalViewHistory(clock); history.Reset((15, 60));
        history.Record((20, 50), true); clock.Milliseconds += 100; history.Record((21, 49), true);
        clock.Milliseconds += 500; history.Record((22, 48), true);
        clock.Milliseconds += 501; history.Record((25, 40), true);
        Assert.Equal((22d, 48d), history.Back()); Assert.Equal((15d, 60d), history.Back()); Assert.Null(history.Back());
        history.Record((20, 50), true); history.BreakGroup(); history.Record((20, 50), false); history.Record((21, 49), true);
        Assert.Equal((20d, 50d), history.Back());
        history.Record((22, 48), true); Assert.Equal((20d, 50d), history.Back()); Assert.Equal((15d, 60d), history.Back());
    }
    [Fact]
    public void HistoryIsBoundedAndCannotCrossInputReset()
    {
        var history = new ModalViewHistory(); history.Reset((0, 100));
        for (var i = 1; i <= 40; i++) history.Record((i, 100 - i), false);
        for (var i = 39; i >= 8; i--) Assert.Equal(((double)i, 100d - i), history.Back());
        Assert.False(history.CanGoBack); Assert.Null(history.Back());
        history.Record((20, 50), false); history.Reset((10, 80)); Assert.False(history.CanGoBack);
        history.Record((20, 70), false); Assert.Equal((10d, 80d), history.Back()); history.Reset(null); Assert.False(history.CanGoBack);
    }
    private sealed class ViewClock : TimeProvider
    {
        public long Milliseconds { get; set; }
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }
}
