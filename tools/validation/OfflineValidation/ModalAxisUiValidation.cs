using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using ModalTesting.Desktop.Views;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateModalAxes(ModalComparisonWindow viewer, string prefix, string output, List<string> images)
    {
        var forms = Descendants(viewer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "联动曲线形式");
        forms.SelectedItem = "幅值 + 相位";
        viewer.Model.Cards[0].Primary.Axes[0].Zoom(26, 31);
        foreach (var card in viewer.Model.Cards) { card.Phase!.Axes[1].Zoom(45, 65); card.Phase.InvalidatePlot(false); }
        await Shot("phase-wide", 1280, 900); Check(viewer.Model.Cards[0].Phase!);
        foreach (var card in viewer.Model.Cards) Require(Math.Abs(card.Primary.PlotArea.Left - card.Phase!.PlotArea.Left) < .1, "Paired frequency axes are not aligned");
        await Shot("phase-small", 720, 540); Check(viewer.Model.Cards[0].Phase!);
        forms.SelectedItem = "实部";
        foreach (var card in viewer.Model.Cards)
        {
            var point = ((LineSeries)card.Primary.Series[0]).Points.First(p => p.X >= 29 && double.IsFinite(p.Y));
            card.Primary.Axes[1].Zoom(point.Y - .00000001, point.Y + .00000001); card.Primary.InvalidatePlot(false);
        }
        await Shot("precision-small", 720, 540); Check(viewer.Model.Cards[0].Primary);
        await Shot("precision-wide", 1280, 900); Check(viewer.Model.Cards[0].Primary);
        viewer.Model.ResetCommand.Execute(null);

        static void Check(PlotModel plot)
        {
            var axis = plot.Axes[1]; axis.GetTickValues(out var values, out _, out _);
            var visible = values.Where(v => v >= axis.ActualMinimum && v <= axis.ActualMaximum).ToArray();
            Require(visible.Length >= 2, "Too few visible ordinate ticks after zoom");
            Require(visible.Select(axis.FormatValue).Distinct().Count() == visible.Length, "Different ticks displayed the same number");
        }
        async Task Shot(string suffix, int width, int height)
        {
            var shot = Path.Combine(output, prefix + "-axis-" + suffix + ".png");
            await RenderVersionWindow(viewer, shot, width, height); images.Add(shot);
        }
    }
}
