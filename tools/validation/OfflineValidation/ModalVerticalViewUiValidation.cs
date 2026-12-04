using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

internal static partial class Program
{
    private static async Task ValidateModalVerticalView(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-vertical-view.mtproj");
        await new ProjectStore().SaveFileAsync(file, ModalPlotFixture.Create(path));
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (path == 0) await vm.FitRealModalAsync();
        else if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else await vm.FitMatrixDynamicsAsync();
        Require(!vm.HasError, vm.ErrorMessage); Require(await vm.SaveProjectAsync(file), vm.ErrorMessage);
        var viewer = new ModalComparisonWindow(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm)) { Owner = owner };
        PrepareOffscreen(viewer); viewer.Show();
        try
        {
            var forms = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动曲线形式");
            var results = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动窗口当前结果");
            var overlay = Descendants(viewer).OfType<CheckBox>().Single(c => Equals(c.Content, "叠加原重构"));
            var reset = Descendants(viewer).OfType<Button>().Single(b => ReferenceEquals(b.Command, viewer.Model.ResetCommand));
            await Idle(); viewer.Model.Cards[0].Primary.Axes[0].Zoom(26, 31);
            for (var i = 0; i < viewer.Model.Cards.Count; i++)
            {
                viewer.Model.Cards[i].Primary.Axes[1].Zoom(-.00002 * (i + 1), .0006 * (i + 1));
                viewer.Model.Cards[i].Phase!.Axes[1].Zoom(-50 - i * 10, 80 + i * 10);
            }
            forms.SelectedItem = "幅值"; await Idle(); Check("幅值"); await Shot("magnitude", 720, 540);
            forms.SelectedItem = "相位"; await Idle(); Check("相位"); await Shot("phase", 720, 540);
            forms.SelectedItem = "幅值 + 相位"; await Idle(); Check("幅值 + 相位");
            var kind = results.SelectedValue;
            overlay.IsChecked = !overlay.IsChecked; await Idle(); Check("幅值 + 相位");
            results.SelectedValue = "Original"; await Idle(); Check("幅值 + 相位");
            results.SelectedValue = kind; await Idle(); Check("幅值 + 相位");
            viewer.Hide(); viewer.ShowForReview(); await Idle(); Check("幅值 + 相位");
            await Shot("pair", 1280, 900);
            ((IInvokeProvider)new ButtonAutomationPeer(reset).GetPattern(PatternInterface.Invoke)!).Invoke(); await Idle();
            forms.SelectedItem = "相位"; await Idle();
            using ModalComparisonModel reference = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            reference.Presentation = "相位";
            for (var i = 0; i < viewer.Model.Cards.Count; i++)
            {
                var actual = viewer.Model.Cards[i].Primary; var expected = reference.Cards[i].Primary;
                ((IPlotModel)expected).Update(true);
                Require(actual.Axes[1].ActualMinimum == expected.Axes[1].ActualMinimum && actual.Axes[1].ActualMaximum == expected.Axes[1].ActualMaximum,
                    "Reset retained a hidden phase zoom");
            }
            await Shot("reset", 720, 540);
            await ValidateModalAxes(viewer, prefix, output, images);
            Require(await vm.SaveProjectAsync(file), vm.ErrorMessage);

            await ValidateModalMainPlotIdentity(vm, owner, path, output, images);

            void Check(string form)
            {
                for (var i = 0; i < viewer.Model.Cards.Count; i++)
                {
                    var card = viewer.Model.Cards[i];
                    var low = form == "相位" ? -50 - i * 10 : -.00002 * (i + 1);
                    var high = form == "相位" ? 80 + i * 10 : .0006 * (i + 1);
                    Require(card.Primary.Axes[1].ActualMinimum == low && card.Primary.Axes[1].ActualMaximum == high, "Primary ordinate zoom changed");
                    if (form == "幅值 + 相位") Require(card.Phase!.Axes[1].ActualMinimum == -50 - i * 10 && card.Phase.Axes[1].ActualMaximum == 80 + i * 10,
                        "Paired phase ordinate zoom changed");
                    Require(card.Primary.Axes[0].ActualMinimum == 26 && card.Primary.Axes[0].ActualMaximum == 31, "Frequency view changed with ordinate preservation");
                }
            }
            async Task Shot(string suffix, int width, int height)
            {
                var shot = Path.Combine(output, prefix + "-vertical-view-" + suffix + ".png");
                await RenderVersionWindow(viewer, shot, width, height); images.Add(shot);
            }
        }
        finally { viewer.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); viewer.UpdateLayout(); }
    }
}
