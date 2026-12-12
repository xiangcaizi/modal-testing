using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(1, 2)][InlineData(2, 0)][InlineData(2, 2)]
    [InlineData(3, 0)][InlineData(4, 0)]
    public Task ModalViewRangeErrorsIdentifyTheirFieldsAndPreserveResults(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        ModalComparisonWindow? window = null;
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
                await vm.RunAnalysisAsync();
            }
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 1 && kind == 2) await vm.RefineSharedRealAsync();
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            using ModalComparisonModel model = path is 0 or 4 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            Assert.True(model.PrepareExport()); Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")));
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var expectedCsv = await File.ReadAllTextAsync(files.Path("before.csv"));
            window = new(model) { ShowActivated = false, ShowInTaskbar = false, Left = -32000, Top = -32000, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show(); await Idle();
            var minimum = (TextBox)window.FindName("ViewMinimum"); var maximum = (TextBox)window.FindName("ViewMaximum");
            var apply = (Button)window.FindName("ApplyViewRange");
            var low = model.ViewMinimum; var high = model.ViewMaximum; var range = model.FrequencyRange;
            var card = model.Cards[0]; var points = card.Primary.Series.Cast<OxyPlot.Series.LineSeries>().SelectMany(s => s.Points).ToArray();
            foreach (var invalid in new[] { "", "bad", "NaN", "Infinity", "1e999", "-1" })
            {
                minimum.Text = invalid; await Idle(); CheckError(minimum, true); CheckError(maximum, false);
                Assert.False(apply.IsEnabled); model.ApplyViewRangeCommand.Execute(null); Assert.Equal(range, model.FrequencyRange);
                minimum.Text = low; await Idle(); CheckError(minimum, false); Assert.True(apply.IsEnabled);
                maximum.Text = invalid; await Idle(); CheckError(maximum, true); CheckError(minimum, false);
                maximum.Text = high; await Idle(); CheckError(maximum, false); Assert.True(apply.IsEnabled);
            }
            minimum.Text = high; maximum.Text = low; await Idle(); CheckError(minimum, true); CheckError(maximum, true);
            minimum.Text = low; maximum.Text = low; await Idle(); CheckError(minimum, true); CheckError(maximum, true);
            maximum.Text = high; await Idle(); CheckError(minimum, false); CheckError(maximum, false);
            maximum.Text = "1e6"; await Idle(); CheckError(maximum, true); CheckError(minimum, false);
            minimum.Text = "bad"; await Idle(); CheckError(minimum, true); CheckError(maximum, true);
            model.Presentation = "相位"; await Idle(); Assert.Equal("bad", minimum.Text); CheckError(minimum, true);
            model.ResetCommand.Execute(null); await Idle(); CheckError(minimum, false); CheckError(maximum, false);
            Assert.Equal(low, minimum.Text); Assert.Equal(high, maximum.Text);
            // Viewing remains usable during background work; it must never alter the fitted data.
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, true);
            minimum.Text = "bad"; await Idle(); CheckError(minimum, true); Assert.False(apply.IsEnabled);
            model.ResetCommand.Execute(null); await Idle(); Assert.True(apply.IsEnabled);
            typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false);
            Assert.Equal(points, card.Primary.Series.Cast<OxyPlot.Series.LineSeries>().SelectMany(s => s.Points));
            Assert.False(vm.IsDirty); Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")));
            Assert.Equal(expectedCsv, await File.ReadAllTextAsync(files.Path("after.csv")));
            minimum.Text = "bad"; await Idle(); Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")));
            await Idle(); CheckError(minimum, true); Assert.Equal("bad", minimum.Text);
            model.ResetCommand.Execute(null); Assert.True(await vm.ExportResultsAsync(files.Path("reopen.csv")));
            Assert.Equal(expectedCsv, await File.ReadAllTextAsync(files.Path("reopen.csv")));
            if (kind > 0)
            {
                minimum.Text = "bad"; await Idle();
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                await Idle(); CheckError(minimum, true); Assert.Equal("Original", model.SelectedResultKey);
            }
            vm.NewProject(); await Idle(); CheckError(minimum, false); CheckError(maximum, false);
            Assert.False(apply.IsEnabled); Assert.Empty(model.ViewRangeError); Assert.Equal(0, hardware.OpenCalls);

            async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
            static void CheckError(TextBox input, bool expected)
            {
                Assert.Equal(expected, Validation.GetHasError(input));
                if (expected)
                {
                    var message = Assert.IsType<string>(Validation.GetErrors(input)[0].ErrorContent);
                    Assert.NotEmpty(message); Assert.Equal(message, input.ToolTip); Assert.Equal(message, AutomationProperties.GetHelpText(input));
                }
                else Assert.Empty(AutomationProperties.GetHelpText(input));
            }
        }
        finally { window?.Close(); typeof(MainWindowViewModel).GetProperty(nameof(vm.IsBusy))!.SetValue(vm, false); vm.DisposeSignals(); }
    });
}
