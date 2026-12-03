using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalExportConsistency(MainWindowViewModel vm, MainWindow window, bool matrix, string output, List<string> images)
    {
        var prefix = matrix ? "matrix" : "shared";
        var path = Path.Combine(output, prefix + "-export-consistency.mtproj");
        await new ProjectStore().SaveFileAsync(path, ModalFocusFixture.Common(matrix));
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
        if (matrix) await vm.FitMatrixDynamicsAsync(); else await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        Require(!vm.HasError, vm.ErrorMessage);
        var kind = matrix ? CommonModalResultKind.RealModal : CommonModalResultKind.ComplexRefinement;
        vm.SelectedTab = 7; vm.CommonWorkflowStep = 2; await Idle();
        var panel = Descendants(window).OfType<CommonCurrentPanel>().Single();
        var tabs = (TabControl)panel.FindName("ResultTabs"); tabs.SelectedIndex = 1; await Idle();
        var errors = (DataGrid)panel.FindName("Errors");
        var copy = (Button)panel.FindName("CopyErrorsButton");
        var channel = vm.CommonChannels.Last();
        errors.SelectedCells.Clear();
        errors.SelectedCells.Add(new(channel, errors.Columns[0]));
        errors.SelectedCells.Add(new(channel, errors.Columns[3]));
        errors.CurrentCell = new(channel, errors.Columns[3]); await Idle();
        CommandManager.InvalidateRequerySuggested(); await Idle();
        Require(copy.IsEnabled && Equals(copy.Content, "复制选区"), "Error table copy is unavailable or inconsistent");
        Require(vm.CommonChannelId == channel.Definition.Id && Equals(((ComboBox)panel.FindName("ChannelSelector")).SelectedValue, channel.Definition.Id), "Error cell does not select its FRF");
        Require(ResultTableCopy.SelectedText(errors).Contains(channel.ErrorPercent!.Value.ToString("R", CultureInfo.InvariantCulture)), "Error copy lost precision");
        vm.CommonChannel = vm.CommonChannels.First(); await Idle();
        Require(Equals(errors.CurrentCell.Item, vm.CommonChannel) && errors.SelectedCells.Count == 2, "Channel selector lost focus or copy selection");
        foreach (var width in new[] { 1200, 760 })
        {
            window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle(); errors.BringIntoView(); await Idle();
            var shot = Path.Combine(output, prefix + "-error-copy-" + width + ".png");
            await RenderVersionWindow(window, shot, width, (int)window.Height); images.Add(shot);
        }
        vm.SelectCommonResult(CommonModalResultKind.Original); await Idle();
        if (matrix) vm.MatrixDynamicsExpanded = true;
        else ((Expander)Descendants(window).OfType<AdvancedSharedPanel>().Single().FindName("RefinementPanel")).IsExpanded = true;
        await Idle();
        var command = matrix ? vm.ExportMatrixDynamicsCommand : vm.ExportCommonRefinedCommand;
        var exportButton = Descendants(window).OfType<Button>().Single(b => b.IsVisible && ReferenceEquals(b.Command, command));
        Invoke(exportButton); await Idle();
        Require(vm.SelectedTab == 6 && vm.SelectedCommonResultKind == kind && vm.SelectedExportContentKind == ExportContent.CommonParameters, "Refinement export did not select the matching current result");
        var exportView = Descendants(window).OfType<ExportView>().Single();
        Require(((TextBlock)exportView.FindName("MassNotice")).Text.Contains("共同模态当前结果"), "Common export describes an individual measurement instead of the shared result");
        Require(((ComboBox)exportView.FindName("CommonResultSelector")).IsVisible && !((ComboBox)exportView.FindName("Units")).IsVisible, "Export shows an old result route or unrelated curve unit");
        Require(vm.ExportSummary.Contains(vm.CommonCurrent!.Review), "Export lost the current review information");
        var exported = Path.Combine(output, prefix + "-panel-parameters.csv");
        Require(await vm.ExportResultsAsync(exported), vm.ErrorMessage);
        var shotExport = Path.Combine(output, prefix + "-unified-export.png");
        await RenderVersionWindow(window, shotExport, 760, 600); images.Add(shotExport);
        Require(vm.PrepareCommonExport(), "Cannot prepare result export");
        var current = Path.Combine(output, prefix + "-current-parameters.csv");
        Require(await vm.ExportResultsAsync(current), vm.ErrorMessage);
        Require(await File.ReadAllTextAsync(exported) == await File.ReadAllTextAsync(current), "Export entrypoints disagree");
        if (matrix)
        {
            vm.SelectedTab = 7; vm.SelectCommonResult(CommonModalResultKind.Original); vm.MatrixSearch.Rows[0].MinimumHz = "unfinished"; await Idle();
            var matrixPanel = Descendants(window).OfType<MatrixDynamicsPanel>().Single();
            var remove = (Button)matrixPanel.FindName("RemoveRefinementButton");
            Require(remove.IsEnabled && !((Button)panel.FindName("RemoveCurrentRefinementButton")).IsEnabled, "Current and per-type removal have confused scopes");
            Invoke(remove); await Idle();
            Require(!remove.IsEnabled && vm.MatrixDynamics is null && vm.MatrixSearch.Rows[0].MinimumHz == "unfinished", "Matrix removal lost its scope or draft");
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        static void Invoke(Button button) => ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
    }
}
