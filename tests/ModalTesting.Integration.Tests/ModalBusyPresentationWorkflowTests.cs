using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public Task ModalViewingControlsStayInSyncDuringCancelledWork(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var page = path == 0 ? (FrameworkElement)new ModalAnalysisView() : new CommonCurrentPanel();
        var owner = new Window { Content = page, DataContext = vm, Width = 960, Height = 720,
            Left = -10000, Top = -10000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        ModalComparisonWindow? window = null;
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            owner.Show();
            if (path != 0) ((TabControl)page.FindName("ResultTabs")).SelectedIndex = 1;
            window = new(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm))
            { Owner = owner, Left = -10000, Top = -10000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var viewer = window.Model;
            var overlay = (CheckBox)window.FindName("OriginalComparisonToggle");
            var mainOverlay = (CheckBox)page.FindName(path == 0 ? "RefinementComparisonToggle" : "OriginalComparisonToggle");
            var curve = (ComboBox)page.FindName("ResultCurveSelector");
            Assert.Equal(kind != 0, overlay.IsEnabled); Assert.Equal(kind != 0, mainOverlay.IsEnabled);
            var resultKey = viewer.SelectedResultKey;
            var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
            viewer.ViewMinimum = path == 2 ? "50" : "25"; viewer.ViewMaximum = path == 2 ? "170" : "35";
            viewer.ApplyViewRangeCommand.Execute(null);
            var range = viewer.FrequencyRange;
            await File.WriteAllTextAsync(files.Path("cancel.frf"), "100 1 2\n200 3 4");
            var checkedBusy = false;
            await vm.ImportAsync(files.Path("cancel.frf"), _ =>
            {
                Drain(); Assert.True(vm.IsBusy);
                Assert.True(curve.IsEnabled);
                curve.SetCurrentValue(Selector.SelectedItemProperty, path == 0 ? vm.Curves.Single(c => c.Kind == CurveKind.Phase) : "相位");
                Drain();
                Assert.Equal("相位", path == 0 ? vm.AnalysisCurve.Label : vm.CommonCurve);
                Assert.Contains("相位", (path == 0 ? vm.AnalysisResultPlot : vm.CommonFitPlot)!.Axes[1].Title);
                if (kind != 0)
                {
                    foreach (var toggle in new[] { overlay, mainOverlay })
                    {
                        toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, true); Drain(); CheckOverlay(true);
                        toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, false); Drain(); CheckOverlay(false);
                    }
                }
                Assert.Equal(range, viewer.FrequencyRange); Assert.Equal(resultKey, viewer.SelectedResultKey);
                Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent);
                checkedBusy = true; return null;
            });
            Assert.True(checkedBusy); Assert.False(vm.IsBusy); Drain();
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); Drain();
            Assert.Equal(resultKey, viewer.SelectedResultKey);
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.ExportResultsAsync(files.Path("reopened.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("reopened.csv")));
            viewer.SelectedResultKey = viewer.Results[0].Key; Drain();
            Assert.False(overlay.IsEnabled); Assert.False(mainOverlay.IsEnabled);

            void CheckOverlay(bool expected)
            {
                Assert.Equal(expected, viewer.CompareOriginal);
                Assert.Equal(expected, overlay.IsChecked); Assert.Equal(expected, mainOverlay.IsChecked);
                Assert.All(viewer.Cards, card => Assert.Equal(expected, card.Channel.OriginalSamples is not null));
                Assert.Equal(expected, (path == 0 ? vm.AnalysisResultPlot : vm.CommonFitPlot)!.Series.OfType<LineSeries>().Any(s => s.Title == "原重构"));
            }
            void Drain()
            {
                var frame = new DispatcherFrame();
                owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame); owner.UpdateLayout(); window.UpdateLayout();
            }
        }
        finally { window?.Close(); vm.NewProject(); owner.DataContext = null; owner.Close(); vm.DisposeSignals(); }
    });
}
