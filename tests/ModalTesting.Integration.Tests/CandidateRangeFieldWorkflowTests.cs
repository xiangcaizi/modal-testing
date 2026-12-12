using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)]
    public Task CandidateRangeFieldsIdentifyErrorsAndRecoverWithoutChangingSavedResults(int method) => OnDispatcher(async () =>
    {
        var path = method < 2 ? 0 : method - 1;
        using var files = new Files(); var project = files.Path($"candidate-fields-{method}.mtproj");
        await new ProjectStore().SaveFileAsync(project, ModalPlotFixture.Create(path));
        var vm = new MainWindowViewModel(new NoHardware());
        var window = new MainWindow(vm) { Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            Assert.True(await vm.OpenProjectAsync(project), vm.ErrorMessage);
            vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 1;
            if (method == 1) vm.AdvancedIdentification = vm.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.VectorFitting);
            window.Show(); await Idle();
            var range = Children(window).OfType<CandidateDampingRange>().Single(c => c.IsVisible);
            TextBox Field(string property) => Children(range).OfType<TextBox>().Single(t => BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == property);
            var minimum = Field("MinimumText"); var maximum = Field("MaximumText");
            var command = path == 0 ? vm.RunAnalysisCommand : path == 1 ? vm.ScanSharedAdvancedCommand : vm.ScanPolyCommand;
            var source = path == 0 ? ExportSource.AdvancedModes : path == 1 ? ExportSource.AdvancedSharedModes : ExportSource.PolyreferenceModes;
            async Task<string> Export()
            {
                var target = files.Path("check.csv");
                await new ResultExportWriter().WriteFileAsync(target, ResultExport.Prepare(vm.CaptureProject(), new(source, ExportContent.Stability, ExportFormat.Csv)), overwrite: true);
                return await File.ReadAllTextAsync(target);
            }
            var before = await Export();
            foreach (var (low, high, lowError, highError) in new[] {
                ("0", "100", false, true), ("-1", "20", true, false), ("bad", "20", true, false),
                ("0", "NaN", false, true), ("30", "20", true, true), ("20", "20", true, true),
                ("0", "0", false, true), ("0", "40", false, false) })
            {
                Edit(minimum, low); Edit(maximum, high); await Idle();
                Assert.Equal(lowError, Validation.GetHasError(minimum)); Assert.Equal(highError, Validation.GetHasError(maximum));
                Assert.Equal(!lowError && !highError, command.CanExecute(null));
                Assert.Equal(low, range.MinimumText); Assert.Equal(high, range.MaximumText);
                foreach (var field in new[] { minimum, maximum }.Where(Validation.GetHasError))
                {
                    Assert.NotEmpty(System.Windows.Automation.AutomationProperties.GetHelpText(field));
                    Assert.NotNull(field.ToolTip);
                }
                Assert.Equal(before, await Export());
            }
            Edit(minimum, "30"); Edit(maximum, "20"); await Idle();
            // Correcting one endpoint must clear both range-order errors, without stealing focus.
            Edit(maximum, "40"); await Idle();
            Assert.False(Validation.GetHasError(minimum)); Assert.False(Validation.GetHasError(maximum));
            Assert.False(range.IsKeyboardFocusWithin);
            Edit(maximum, "100"); await Idle();
            Assert.True(path == 0 ? vm.RestoreSingleScanSettings() : vm.RestoreCommonScanSettings()); await Idle();
            Assert.False(Validation.GetHasError(minimum)); Assert.False(Validation.GetHasError(maximum));
            Assert.True(command.CanExecute(null)); Assert.Equal(before, await Export());
            Assert.True(await vm.SaveProjectAsync(project), vm.ErrorMessage);
            Edit(maximum, "100"); await Idle();
            Assert.True(await vm.OpenProjectAsync(project), vm.ErrorMessage); await Idle();
            Assert.False(Validation.GetHasError(minimum)); Assert.False(Validation.GetHasError(maximum));
            Assert.Equal(before, await Export());
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        static void Edit(TextBox box, string value) { box.SetCurrentValue(TextBox.TextProperty, value); box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
        static IEnumerable<DependencyObject> Children(DependencyObject root)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var item in Children(child)) yield return item; }
        }
    });
}
