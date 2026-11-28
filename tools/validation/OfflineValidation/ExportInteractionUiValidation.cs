using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateExportInteraction(MainWindowViewModel vm, Window window, bool common, bool matrix, string output, List<string> images)
    {
        var prefix = common ? matrix ? "matrix" : "shared" : "single";
        var path = Path.Combine(output, prefix + "-export-interaction.mtproj");
        await new ProjectStore().SaveFileAsync(path, common ? ModalFocusFixture.Common(matrix) : RealModalFixture.Project(RealModalFixture.Create(true)));
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        Require(common ? vm.PrepareCommonExport() : vm.PrepareCurrentDynamicsExport(), "Export entry unavailable");
        await Settle();
        var view = Descendants(window).OfType<ExportView>().Single();
        var content = (ComboBox)view.FindName("Contents");
        var resultSelector = (ComboBox)view.FindName(common ? "CommonResultSelector" : "DynamicsResultSelector");
        var expected = common ? ExportContent.CommonCurves : ExportContent.DynamicsComparison;
        content.SetCurrentValue(ComboBox.SelectedValueProperty, expected);
        foreach (var real in common ? new[] { matrix } : new[] { false, true })
        {
            if (common)
            {
                if (matrix) await vm.FitMatrixDynamicsAsync(); else await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            }
            else if (real) await vm.FitRealModalAsync(); else await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            Require(!vm.HasError, vm.ErrorMessage); vm.SelectedTab = 6; await Settle();
            CheckContent();
            await Shot(prefix + (real ? "-real" : "-complex") + "-curves-after-calculation", 760, 600);
            var refinedKind = resultSelector.SelectedValue;
            resultSelector.SetCurrentValue(ComboBox.SelectedValueProperty, common ? (object)CommonModalResultKind.Original : DynamicsResultSelection.Original);
            await Settle(); CheckContent();
            Require(common ? vm.CommonCurrent!.Kind == CommonModalResultKind.Original : vm.AdvancedModal!.CurrentResult == SingleModalResultKind.Original, "Export selector did not update the current result");
            resultSelector.SetCurrentValue(ComboBox.SelectedValueProperty, refinedKind);
            await Settle(); CheckContent();
        }
        Require(await vm.SaveProjectAsync(path), vm.ErrorMessage);
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 6; await Settle();
        CheckContent();
        if (common) vm.ClearCommonRefinementCommand.Execute(null); else vm.ClearRealModalCommand.Execute(null);
        vm.SelectedTab = 6; await Settle(); CheckContent();
        if (!common) { vm.ClearSingleRefinementCommand.Execute(null); await Settle(); CheckContent(); }
        await Shot(prefix + "-export-after-removal", 960, 700);
        Require(common ? vm.PrepareCommonExport() : vm.PrepareCurrentDynamicsExport(), "Parameter export entry unavailable");
        await Settle();
        Require(Equals(content.SelectedValue, common ? ExportContent.CommonParameters : ExportContent.DynamicsParameters), "Explicit parameter export kept curve content");
        if (common) return;

        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.ImportedFrf);
        await Shot("export-valid-range", 760, 600);
        var low = (TextBox)view.FindName("MinimumFrequency"); var high = (TextBox)view.FindName("MaximumFrequency");
        var error = (TextBlock)view.FindName("RangeError"); var save = (Button)view.FindName("SaveExportButton");
        var preview = (Button)view.FindName("PreviewReportButton");
        var savedLow = low.Text; var savedHigh = high.Text;
        var y = low.TransformToAncestor(window).Transform(new Point()).Y;
        low.Text = ""; await Settle();
        CheckRange(false);
        Require(preview.IsVisible && preview.IsEnabled, "CSV/FRF draft unexpectedly blocked the complete report");
        Require(Math.Abs(low.TransformToAncestor(window).Transform(new Point()).Y - y) < 1, "Invalid range moved the input controls");
        await Shot("export-empty-range", 760, 600);
        low.Text = "NaN"; await Settle(); CheckRange(false);
        await Shot("export-nonfinite-range", 960, 700);
        low.Text = savedLow; high.Text = savedHigh; await Settle(); CheckRange(true);
        await Shot("export-corrected-range", 1200, 820);

        var input = new SignalTransferInput(SignalTransferFixture.Spectrum(), 70, 170);
        var item = new Measurement(MeasurementDefinition.Unspecified(), new(input.Response, view: new(70, 170, CurveKind.Magnitude), signalTransfer: input));
        path = Path.Combine(output, "export-h1-gaps.mtproj");
        await new ProjectStore().SaveFileAsync(path, new([item], item.Definition.Id));
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 6;
        await Settle();
        ((ComboBox)view.FindName("Sources")).SelectedItem = vm.ExportSources.Single(s => s.Kind == ExportSource.SignalH1);
        var formats = (ComboBox)view.FindName("Formats");
        formats.SelectedItem = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Frf); await Settle(); CheckRange(false);
        Require(error.Text.Contains("缺口"), "H1 gap reason missing");
        await Shot("export-h1-gap-small", 760, 600);
        CheckRange(false);
        formats.SelectedItem = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Csv); await Settle(); CheckRange(true);
        formats.SelectedItem = vm.ExportFormats.Single(f => f.Kind == ExportFormat.Frf);
        low.Text = "80"; high.Text = "90"; await Settle(); CheckRange(true);
        await Shot("export-h1-valid-subrange", 960, 700);

        void CheckContent()
        {
            Require(vm.SelectedExportContentKind == expected && Equals(content.SelectedValue, expected) && content.SelectedIndex >= 0,
                "Recalculation or reopening replaced the selected curve export");
            Require(Descendants(content).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == vm.SelectedExportContent.Label), "Export content label blank");
            Require(((Button)view.FindName("SaveExportButton")).IsEnabled, "Valid curve export disabled");
            var selected = common ? (object)vm.SelectedCommonExportResult : vm.SelectedDynamicsResult;
            var label = common ? vm.SelectedCommonExportResult.Label : vm.SelectedDynamicsResult.Label;
            Require(Equals(resultSelector.SelectedItem, selected) && resultSelector.SelectedIndex >= 0 &&
                Descendants(resultSelector).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == label),
                "Export result selector is blank or differs from the current result");
        }
        void CheckRange(bool valid)
        {
            Require(vm.CanExport == valid && save.IsEnabled == valid && MainWindow.ExportResultsCommand.CanExecute(null, window) == valid,
                "Export button/command disagree with range validity");
            Require(error.IsVisible != valid && (valid || error.Text.Length > 0), "Inline range error is stale");
            if (!valid)
            {
                var scroll = Descendants(view).OfType<ScrollViewer>().First();
                foreach (var control in new FrameworkElement[] { low, high, error })
                {
                    var top = control.TransformToAncestor(scroll).Transform(new Point()).Y;
                    Require(top >= 0 && top + control.ActualHeight <= scroll.ActualHeight, "Export range or error clipped at compact size");
                }
            }
            Require(low.GetBindingExpression(TextBox.TextProperty) is not null && high.GetBindingExpression(TextBox.TextProperty) is not null, "Range binding lost");
        }
        async Task Settle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Shot(string name, int width, int height)
        {
            var shot = Path.Combine(output, name + ".png");
            await RenderVersionWindow(window, shot, width, height); images.Add(shot);
        }
    }
}
