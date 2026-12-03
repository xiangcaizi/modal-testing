using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateCommonCurrent()
    {
        var output = Path.GetFullPath("artifacts/validation/common-current/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var root = (FrameworkElement)window.Content; var images = new List<string>();
        try
        {
            window.Show();
            var sharedItems = NoisySharedFixture.Create();
            var scan = AdvancedModalIdentifier.ScanShared(new(sharedItems, new(40, 300, 4, 20), true));
            var baseline = AdvancedModalIdentifier.ReconstructShared(scan, NoisySharedFixture.Frequencies.Select(f => scan.Scan.Poles.MinBy(p => Math.Abs(p.FrequencyHz - f))!.Key));
            var bounds=baseline.Scan.SelectedPoles.Select(p=>new RealModalBounds(p.Key,p.FrequencyHz*.8,p.FrequencyHz*1.2,.0001,.199)).ToArray();
            var shared = SharedModalRefiner.Refine(baseline, SharedRefinementWeighting.EqualChannel,searchSettings:new(ComplexModalSeedSource.Original,20,.0001,.199,bounds)).WithCurrentResult(CommonModalResultKind.ComplexRefinement);
            var sharedPath = Path.Combine(output, "shared.mtproj"); await new ProjectStore().SaveFileAsync(sharedPath, new(sharedItems, sharedItems[0].Definition.Id, advancedSharedModal: shared));
            foreach (var matrix in new[] { false, true })
            {
                var path = sharedPath;
                if (matrix) { path = Path.Combine(output, "matrix.mtproj"); await new ProjectStore().SaveFileAsync(path, MatrixDynamicsFixture.Project(MatrixDynamicsFixture.Create(8, signed: true))); }
                Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 7;
                if (matrix) await vm.FitMatrixDynamicsAsync();
                Require(vm.HasCommonCurrent, vm.ErrorMessage);
                var prefix = matrix ? "matrix" : "shared";
                await Render(prefix + "-entry", 1200, 820);
                var panel = Descendants(root).OfType<CommonCurrentPanel>().Single();
                var tabs = (TabControl)panel.FindName("ResultTabs"); var selector = (ComboBox)panel.FindName("ResultSelector");
                foreach (var (width, height) in new[] { (1200, 820), (960, 700), (760, 600) })
                {
                    vm.CommonWorkflowStep = 2; tabs.SelectedIndex = 0;
                    await Render(prefix + "-parameters-" + width, width, height, panel);
                    Require(selector.ActualWidth > 100 && selector.IsVisible, "Current result selector unavailable");
                    Require(selector.SelectedItem is CommonResultOption choice && choice.Kind==vm.CommonCurrent!.Kind,"Current result selector is blank or stale");
                    Require(Descendants(selector).OfType<TextBlock>().Any(t=>t.IsVisible && t.Text==vm.SelectedCommonResult.Label),
                        $"Current result label blank: index={selector.SelectedIndex}; box={selector.SelectionBoxItem}; text={string.Join("|",Descendants(selector).OfType<TextBlock>().Select(t=>$"'{t.Text}' {t.IsVisible} {t.DataContext}"))}");
                    var parameters = (DataGrid)panel.FindName("Parameters"); Require(parameters.Items.Count == vm.CommonModes.Count, "Parameter table stale");
                    tabs.SelectedIndex = 1; vm.CommonCurve = "相位";
                    await Render(prefix + "-phase-" + width, width, height, (FrameworkElement)panel.FindName("FitPlot"));
                    Require(((ComboBox)panel.FindName("ChannelSelector")).SelectedValue is Guid id && id == vm.CommonChannelId, "FRF selector lost the current channel");
                    Require(((FrameworkElement)panel.FindName("FitPlot")).ActualWidth > 350, "Common FRF plot too narrow");
                    tabs.SelectedIndex = 2; await Render(prefix + "-components-" + width, width, height, panel);
                    Require(((ComboBox)panel.FindName("ModeSelector")).SelectedValue is string key && key == vm.CommonModeKey, "Mode selector lost the current mode");
                }
                await ValidateCommonPresentation(vm, window, panel, output, prefix, images);
                selector.SelectedItem = vm.CommonResults.First(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(vm.CommonCurrent!.Kind == CommonModalResultKind.Original, "Selector did not change model");
                var removeCurrent = (Button)panel.FindName("RemoveCurrentRefinementButton");
                Require(!removeCurrent.IsEnabled, "Original result must not offer removal of a hidden refinement");
                selector.SelectedItem = vm.CommonResults.Last(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(vm.CommonCurrent.Kind != CommonModalResultKind.Original, "Refinement not selectable");
                Require(removeCurrent.IsEnabled && Equals(removeCurrent.Content, "移除当前精修"), "Removal must identify and follow the current refinement");
                tabs.SelectedIndex = 0;
                foreach (var expander in Descendants(panel).OfType<Expander>()) expander.IsExpanded = true;
                await Render(prefix + "-details", 960, 700, panel);
                if(matrix) vm.MatrixDynamicsExpanded=true;
                else ((Expander)Descendants(root).OfType<AdvancedSharedPanel>().Single().FindName("RefinementPanel")).IsExpanded=true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
                var editor=matrix?vm.MatrixSearch:vm.SharedSearch;
                var searchPanel=Descendants(root).OfType<CommonSearchPanel>().Single(p=>ReferenceEquals(p.DataContext,editor));
                var grid=(DataGrid)((ModalBoundsEditor)searchPanel.FindName("SearchBounds")).FindName("BoundsTable");
                Require(grid.IsEnabled && grid.Items.Count==vm.CommonModes.Count,"Editable search ranges unavailable");
                foreach(var (width,height) in new[]{(1200,820),(960,700),(760,600)})
                    await Render(prefix+"-bounds-"+width,width,height,searchPanel);
                // Inputs are always visible, with no double-click or DataGrid edit mode needed.
                grid.ScrollIntoView(grid.Items[0]);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
                var edit=Descendants(grid).OfType<TextBox>().First(t=>t.IsVisible);var oldMinimum=editor.Rows[0].MinimumHz;
                edit.Text="bad";edit.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Require(editor.Error.Length>0 && !(matrix?vm.FitMatrixDynamicsCommand:vm.RefineSharedEqualCommand).CanExecute(null),"Invalid WPF edit did not disable fitting");
                if (!matrix)
                {
                    var resultKind = vm.CommonCurrent!.Kind;
                    vm.SharedCandidateAllOrders = true; vm.SharedCandidate = vm.SharedAdvancedRows.Last(); var focus = vm.SharedCandidate!.Pole.Key;
                    Require(vm.PrepareCommonExport(), "Cannot prepare common export"); vm.SelectedExportContentKind = ExportContent.CommonCurves; vm.SelectedTab = 7;
                    await vm.AssessSharedConsistencyAsync(); Require(!vm.HasError, vm.ErrorMessage);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
                    Require(Descendants(grid).OfType<TextBox>().First(t => t.IsVisible).Text == "bad", "Candidate assessment erased visible common bounds");
                    var candidates = (DataGrid)Descendants(root).OfType<AdvancedSharedPanel>().Single().FindName("Candidates");
                    Require(candidates.SelectedItem is AdvancedPoleRow focused && focused.Pole.Key == focus && vm.SharedCandidateAllOrders,
                        "Common candidate focus or expanded orders were reset");
                    Require(vm.CommonCurrent!.Kind == resultKind && vm.SelectedExportContentKind == ExportContent.CommonCurves,
                        "Candidate assessment changed the current common result or export content");
                    await Render("shared-after-candidate-review", 960, 700, searchPanel);
                    edit = Descendants(grid).OfType<TextBox>().First(t => t.IsVisible);
                }
                await ValidateRefinementRecovery(vm, window, searchPanel, grid, true, matrix, oldMinimum, output, images);
                await ValidateRefinementInput(vm, window, searchPanel, grid, true, matrix, output, images);
                edit = Descendants(grid).OfType<TextBox>().First(t => t.IsVisible);
                Require(editor.Error.Length==0,"Valid WPF edit not applied");
                Descendants(searchPanel).OfType<Expander>().Single().IsExpanded=true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);root.UpdateLayout();
                var defaultFrequency=Descendants(searchPanel).OfType<TextBox>().Single(t=>t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path=="FrequencyPercent");
                defaultFrequency.Text="-1";defaultFrequency.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                editor.ApplyDefaultsCommand.Execute(null);Require(editor.Error.Length>0,"Invalid defaults accepted");
                defaultFrequency.Text="20";defaultFrequency.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Require(editor.Error.Length==0 && (matrix?vm.FitMatrixDynamicsCommand:vm.RefineSharedEqualCommand).CanExecute(null),"Corrected defaults left fitting disabled");
                var continueBox=Descendants(searchPanel).OfType<CheckBox>().Single();Require(continueBox.IsEnabled,"Continuation unavailable");
                continueBox.IsChecked=true;await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);Require(editor.ContinuePrevious,"Continuation checkbox not bound");
                var firstMeasurement = vm.CurrentMeasurement!.Id;
                var measurementSelector = (ComboBox)window.FindName("MeasurementSelector");
                edit.Text = "unfinished"; edit.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                foreach (var id in new[] { vm.Measurements.First(m => m.Id != firstMeasurement).Id, firstMeasurement })
                {
                    measurementSelector.SelectedItem = vm.Measurements.Single(m => m.Id == id);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Require(edit.Text == "unfinished" && editor.Rows[0].MinimumHz == "unfinished" && continueBox.IsChecked == true,
                        "Common bounds or continuation lost during measurement navigation");
                }
                edit.Text = oldMinimum; edit.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                await Render(prefix + "-navigation-drafts", 960, 700, searchPanel);
                var selected = vm.SelectedCommonResult.Kind; Require(await vm.SaveProjectAsync(path), vm.ErrorMessage);
                Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); Require(selected == vm.SelectedCommonResult.Kind && !vm.IsDirty, "Selected result not restored");
                vm.SelectedTab = 7; vm.CommonWorkflowStep = 0; await Render(prefix + "-input", 960, 700);
                vm.CommonWorkflowStep = 1; await Render(prefix + "-identify", 960, 700);
                if (!matrix) await ValidateCandidateVisibility(vm, window, true, output, images);
                await ValidateModalScanDraft(vm, window, true, matrix, output, images);
                vm.CommonWorkflowStep = 2; Require(vm.PrepareCommonExport(), "Export not available");
                await Render(prefix + "-export", 760, 600);
                Require(await vm.ExportResultsAsync(Path.Combine(output, prefix + "-参数.csv")), vm.ErrorMessage);
                vm.AnalysisVersionName=prefix+" · 当前结果";Require(vm.SaveAnalysisVersion(),vm.ErrorMessage);
                var saved=vm.CommonCurrent!;var history=new AnalysisVersionsWindow(vm,false);PrepareOffscreen(history);history.Show();
                try
                {
                    var shot=Path.Combine(output,prefix+"-saved-history.png");await RenderVersionWindow(history,shot,960,700);images.Add(shot);
                    Require(((ComboBox)history.FindName("ExportKind")).SelectedItem is ExportContentOption {Kind:ExportContent.CommonParameters},"Saved common default export lost current source");
                    Require(saved.Modes.Select(m=>m.FrequencyHz).SequenceEqual(vm.VersionAModes.Select(m=>m.FrequencyHz)),"History parameters differ from saved current model");
                    Require(await vm.ExportAnalysisVersionAsync(Path.Combine(output,prefix+"-历史参数.csv"),vm.VersionExportContent),vm.ErrorMessage);
                }
                finally{history.Close();}
                if(matrix)vm.PolyCandidates[0].Included=!vm.PolyCandidates[0].Included;
                else vm.SharedAdvancedRows[0].Included=!vm.SharedAdvancedRows[0].Included;
                var pending=matrix?vm.PolyCandidates.Select(r=>r.Included).ToArray():vm.SharedAdvancedRows.Select(r=>r.Included).ToArray();
                vm.SelectedTab=7;vm.ClearCommonRefinementCommand.Execute(null);
                Require(vm.CommonCurrent!.Kind==CommonModalResultKind.Original && vm.CommonSelectionPending,"Removing refinement reset pending selection");
                Require(pending.SequenceEqual(matrix?vm.PolyCandidates.Select(r=>r.Included):vm.SharedAdvancedRows.Select(r=>r.Included)),"Candidate draft changed on removal");
                await Render(prefix+"-removed-with-pending-selection",960,700);
            }
            foreach (var matrix in new[] { false, true }) await ValidateModalFocus(vm, window, true, matrix, output, images);
            foreach (var matrix in new[] { false, true }) await ValidateExportInteraction(vm, window, true, matrix, output, images);
            await ValidateCommonMethodNavigation(vm, window, output, images);
            foreach (var matrix in new[] { false, true }) await ValidateModalExportConsistency(vm, window, matrix, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateRefinementResultNavigation(vm, window, path, output, images);
            await ValidateRefinementTables(vm, window, true, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateBoundFields(vm, window, path, output, images);
            foreach (var matrix in new[] { false, true }) await ValidateModalResultReset(vm, window, true, matrix, output, images);
            foreach (var matrix in new[] { false, true }) await ValidateModalScanInput(vm, window, true, matrix, output, images);
            await ValidateCommonReadiness(vm, window, output, images);
            foreach (var matrix in new[] { false, true }) await ValidateModalSelection(vm, window, true, matrix, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalPlots(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalTableReturn(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalTableSort(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalViewerLayout(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalViewerActions(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalViewRange(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalViewHistory(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalVerticalView(vm, window, path, output, images);
            foreach (var path in new[] { 1, 2 }) await ValidateModalViewerScroll(vm, window, path, output, images);
            await ValidateLocalSharedPresentation(vm, window, output, images);
            await ValidateCommonViewerMethods(vm, window, output, images);
            foreach (var path in new[] { 1, 2, 3 }) await ValidateModalPageReturn(vm, window, path, output, images);
            Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages)); Require(hardware.Calls == 0, "Hardware accessed");
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, SavedSelectionRestored = true, CorrectedDefaultsUnblockFit=true, RemovingRefinementPreservesDraft=true, SavedHistoryMatchesCurrent=true, LinkedFrequencyAndModeSelection=true, FullPrecisionCopyMatchesCsv=true, CellRangeCopyVerified=true, SystemClipboardModified=false, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Common current UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Render(string name, int width, int height, FrameworkElement? target = null)
        {
            window.Width = width; window.Height = height; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            if (target is CommonCurrentPanel) target.BringIntoView(new Rect(0, 0, target.ActualWidth, Math.Min(250, target.ActualHeight))); else target?.BringIntoView();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); var file = Path.Combine(output, name + ".png");
            using var stream = File.Create(file); encoder.Save(stream); images.Add(file);
        }
    }
}
