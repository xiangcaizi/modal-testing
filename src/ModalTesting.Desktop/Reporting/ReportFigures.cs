using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.Reporting;

public sealed record ReportFigure(string Name, string Caption, byte[] Png);
internal static class ReportFigures
{
    public static (IReadOnlyList<ReportFigure> Figures, IReadOnlyList<string> Notes) Create(AnalysisReport report, CancellationToken token)
    {
        var figures = new List<ReportFigure>(); var notes = new List<string>();
        foreach (var chart in report.Charts)
        {
            token.ThrowIfCancellationRequested();
            var model = ChartModel(chart, report);
            figures.Add(Render(model, chart.Title + "；" + chart.Unit + "。线段缺口表示不可用数值；质量提示见报告。", figures.Count));
        }
        if (report.Source == ExportSource.SharedModes)
        {
            var project = report.Project; var shared = project.SharedModal!;
            if (project.Structure.Edges.Count == 0) notes.Add("未定义结构连线，未生成结构变形图；相对振型数值仍保留。");
            else for (var mode = 1; mode <= shared.Modes.Count; mode++)
            {
                token.ThrowIfCancellationRequested();
                StructureModeScene scene;
                try { scene = new(project.Structure, project.Measurements, shared, mode); }
                catch (ArgumentException error) { notes.Add("结构图不可用：" + error.Message); break; }
                var model = Model($"第 {mode} 阶 / {shared.Modes[mode - 1].FrequencyHz:G8} Hz / 相对振型", report); model.PlotType = PlotType.Cartesian;
                model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "等轴测投影水平 (m)", StringFormat = "G4" });
                model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = "等轴测投影竖直 (m)", StringFormat = "G4" });
                var positions = scene.Nodes.Select(n => StructureModeScene.Project(n.Position, StructureProjection.Isometric)).ToArray();
                var deformed = scene.Frame(0, .15).Select(p => StructureModeScene.Project(p, StructureProjection.Isometric)).ToArray();
                var index = scene.Nodes.Select((n, i) => (n.MeasurementId, i)).ToDictionary(p => p.MeasurementId, p => p.i);
                foreach (var edge in project.Structure.Edges)
                {
                    var a = index[edge.Start]; var b = index[edge.End];
                    foreach (var (points, original) in new[] { (positions, true), (deformed, false) })
                    {
                        var line = new LineSeries { Title = model.Series.Count < 2 ? original ? "原形" : "显示变形" : null, Color = original ? OxyColors.Gray : OxyColor.Parse("#245E91"), LineStyle = original ? LineStyle.Dash : LineStyle.Solid, MarkerType = MarkerType.Circle, MarkerSize = 4, StrokeThickness = 2 };
                        line.Points.Add(new(points[a].X, points[a].Y)); line.Points.Add(new(points[b].X, points[b].Y)); model.Series.Add(line);
                    }
                }
                foreach (var (node, i) in scene.Nodes.Select((n, i) => (n, i))) model.Annotations.Add(new TextAnnotation { Text = node.Label, TextPosition = new(positions[i].X, positions[i].Y), Stroke = OxyColors.Transparent, TextVerticalAlignment = VerticalAlignment.Top });
                var caption = $"第 {mode} 阶：正 {scene.Axis} 方向相对实振型。等轴测、相位 0°、显示幅度 15% × 结构跨度；不是实际位移。仅显示明确连接的 {scene.Nodes.Count}/{shared.Channels.Count} 个参与点。";
                model.Subtitle += "\n相位 0° · 显示幅度 15% × 跨度 · 非实际位移";
                figures.Add(Render(model, caption, figures.Count));
            }
        }
        return (figures.AsReadOnly(), notes.Distinct().ToList().AsReadOnly());
    }
    internal static PlotModel ChartModel(ReportChart chart, AnalysisReport report)
    {
        var model = Model(chart.Title, report);
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", StringFormat = "G6" });
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = chart.Unit, StringFormat = "G5", Minimum = chart.Unit.StartsWith("相干") ? -.02 : 0, Maximum = chart.Unit.StartsWith("相干") ? 1.02 : double.NaN });
        if (chart.Frequencies.Count > 1 && chart.Traces.All(t => t.Values.All(v => v is null)))
        {
            // Empty traces have no autoscale extent. Retain the recorded frequency domain, as in the live view.
            var axis = model.Axes[0]; axis.Minimum = chart.Frequencies[0]; axis.Maximum = chart.Frequencies[^1];
            axis.MinimumPadding = axis.MaximumPadding = 0;
            if (chart.Unit.StartsWith("相干")) model.Annotations.Add(new TextAnnotation
            {
                Text = "相干不可用；原因见报告质量说明", TextPosition = new((axis.Minimum + axis.Maximum) / 2, .5),
                Stroke = OxyColors.Transparent, TextColor = OxyColor.Parse("#566278"), FontSize = 18,
                TextHorizontalAlignment = HorizontalAlignment.Center
            });
        }
        for (var i = 0; i < chart.Traces.Count; i++)
        {
            var trace = chart.Traces[i]; var line = new LineSeries { Title = trace.Label, Color = i == 0 ? OxyColor.Parse("#245E91") : OxyColor.Parse("#D57B20"), StrokeThickness = 2, LineStyle = i == 0 ? LineStyle.Solid : LineStyle.Dash };
            // Undefined rows break lines rather than join over missing H1 or coherence.
            for (var j = 0; j < chart.Frequencies.Count; j++) line.Points.Add(trace.Values[j] is { } value ? new(chart.Frequencies[j], value) : DataPoint.Undefined);
            model.Series.Add(line);
        }
        return model;
    }
    internal static PlotModel Model(string title, AnalysisReport report)
    {
        // Use the same verified origin as the report body, including recorded H1.
        var origin = string.Join(" / ", report.Fields.Where(f => f.Name.EndsWith(" / 数据来源")).Select(f => f.Value.StartsWith("导入") ? "导入 FRF（采集方式未记录）" : f.Value).Distinct());
        var wrappedTitle = string.Join("\n", title.Chunk(36).Select(c => new string(c)));
        var model = new PlotModel { Title = wrappedTitle, TitleFontSize = 21, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 18, SubtitleFontSize = 15,
            Subtitle = $"{AnalysisReport.SourceLabel(report.Source)} · {origin}\n报告 {report.Id:D} · 输入 {report.InputFingerprint}", Background = OxyColors.White, Padding = new OxyThickness(20) };
        model.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight, LegendBackground = OxyColor.FromAColor(220, OxyColors.White), LegendFontSize = 17 }); return model;
    }
    private static ReportFigure Render(PlotModel model, string caption, int number)
    {
        using var stream = new MemoryStream(); new OxyPlot.Wpf.PngExporter { Width = 1600, Height = 900 }.Export(model, stream);
        return new($"figure-{number + 1:000}.png", caption, stream.ToArray());
    }
}
