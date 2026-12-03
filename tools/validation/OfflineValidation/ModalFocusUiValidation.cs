using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Annotations;

internal static partial class Program
{
    private static async Task ValidateModalFocus(MainWindowViewModel vm, Window owner, bool common, bool matrix, string output, List<string> images)
    {
        var prefix = common ? matrix ? "matrix" : "shared" : "single";
        var path = Path.Combine(output, prefix + "-focus.mtproj");
        await new ProjectStore().SaveFileAsync(path, common ? ModalFocusFixture.Common(matrix) : ModalFocusFixture.Single());
        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = common ? 7 : 2;
        if (common) vm.CommonWorkflowStep = 2;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout();
        var table = common ? (DataGrid)Descendants(owner).OfType<CommonCurrentPanel>().Single().FindName("Parameters")
            : (DataGrid)Descendants(owner).OfType<ModalAnalysisView>().Single().FindName("CurrentParametersTable");
        var linked = new ModalComparisonWindow(common ? new CommonComparisonModel(vm) : new SingleComparisonModel(vm)) { Owner = owner };
        PrepareOffscreen(linked); linked.Show();
        try
        {
            var selector = (ComboBox)linked.FindName("SelectedMode");
            selector.SelectedItem = linked.Model.Modes[1];
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var key = linked.Model.SelectedModeKey; var selected = selector.SelectedItem;
            var first = linked.Model.Modes[0].Key;
            SetIncluded(first, false); await Reconstruct();
            Require(linked.Model.SelectedModeKey == key && ReferenceEquals(selected, selector.SelectedItem), "Removing an earlier mode changed the focused pole");
            CheckTableAndMarker(1);
            var shot = Path.Combine(output, prefix + "-focus-renumbered.png");
            await RenderVersionWindow(linked, shot, 760, 600); images.Add(shot);
            SetIncluded(first, true); await Reconstruct();
            Require(linked.Model.SelectedModeKey == key && ReferenceEquals(selected, selector.SelectedItem), "Readding an earlier mode changed the focused pole");
            CheckTableAndMarker(2);
            SetIncluded(key!, false); await Reconstruct();
            var fallback = linked.Model.Modes[0].Key;
            Require(linked.Model.SelectedModeKey == fallback, "Removing focused mode did not select the current first mode");
            CheckTableAndMarker(1);
            SetIncluded(key!, true); await Reconstruct();
            Require(linked.Model.SelectedModeKey == fallback, "Readding a removed pole resurrected the old focus");
            selector.SelectedItem = linked.Model.Modes.Last();
            var savedKey = linked.Model.SelectedModeKey;
            Require(await vm.SaveProjectAsync(path) && await vm.OpenProjectAsync(path), vm.ErrorMessage);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); linked.UpdateLayout();
            Require(linked.Model.SelectedModeKey == savedKey, "Reopening the same input changed the viewed mode");
            CheckTableAndMarker(linked.Model.Modes.Last().Number);
            var oldMode = linked.Model.SelectedMode;
            var otherPath = Path.Combine(output, prefix + "-focus-other.mtproj");
            await new ProjectStore().SaveFileAsync(otherPath, common ? ModalFocusFixture.Common(matrix, matrix ? .0002 : .0001) : ModalFocusFixture.Single());
            Require(await vm.OpenProjectAsync(otherPath), vm.ErrorMessage); vm.SelectedTab = common ? 7 : 2;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout();
            Require(!ReferenceEquals(oldMode, linked.Model.SelectedMode), "Different input reused the old modal choice");
            CheckTableAndMarker(1);
            shot = Path.Combine(output, prefix + "-focus-new-input.png");
            await RenderVersionWindow(linked, shot, 960, 700); images.Add(shot);

            vm.NewProject(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var resultSelector = Descendants(linked).OfType<ComboBox>().Single(c => c.GetBindingExpression(ComboBox.ItemsSourceProperty)?.ParentBinding.Path.Path == "Results");
            Require(resultSelector.Items.Count == 0 && resultSelector.SelectedIndex == -1 && selector.Items.Count == 0 && linked.Model.Cards.Count == 0,
                "New project retains the previous result in its viewer");
            shot = Path.Combine(output, prefix + "-focus-empty-project.png");
            await RenderVersionWindow(linked, shot, 760, 600); images.Add(shot);

            void CheckTableAndMarker(int number)
            {
                Require(linked.Model.SelectedMode?.Number == number, "Viewer has stale mode number");
                Require(table.CurrentCell.Item is SingleFrfParameter single && single.Number == number ||
                    table.CurrentCell.Item is CommonModalParameter shared && shared.Number == number, "Parameter current cell does not follow the focused mode");
                Require(Descendants(selector).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == linked.Model.SelectedMode!.Label),
                    $"Mode selector label is blank or stale: index={selector.SelectedIndex}; item={(selector.SelectedItem as ModalPlotMode)?.Label}; model={linked.Model.SelectedMode?.Label}; visible={string.Join("/", Descendants(selector).OfType<TextBlock>().Select(t => $"{t.Text}:{t.IsVisible}"))}");
                foreach (var card in linked.Model.Cards)
                    Require(card.Primary.Annotations.OfType<LineAnnotation>().Single().X == linked.Model.SelectedMode!.FrequencyHz, "Modal marker uses another pole");
            }
            void SetIncluded(string pole, bool value)
            {
                if (!common) vm.AdvancedRows.Single(r => r.Pole.Key == pole).Included = value;
                else if (matrix) vm.PolyCandidates.Single(r => r.Pole.Key == pole).Included = value;
                else vm.SharedAdvancedRows.Single(r => r.Pole.Key == pole).Included = value;
            }
            async Task Reconstruct()
            {
                if (!common) await vm.ReconstructAdvancedAsync();
                else if (matrix) await vm.ReconstructPolyreferenceAsync();
                else await vm.ReconstructSharedAdvancedAsync();
                Require(!vm.HasError, vm.ErrorMessage);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); linked.UpdateLayout();
            }
        }
        finally { linked.Close(); }
    }
}
