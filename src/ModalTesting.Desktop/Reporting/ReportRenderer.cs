using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ModalTesting.Storage.Exports;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ModalTesting.Desktop.Reporting;

/// <summary>One page layout is drawn to PDF and WPF preview. All rendering runs on a dedicated STA.</summary>
public static class ReportRenderer
{
    public static Task<PreparedReport> BuildAsync(AnalysisReport snapshot, CancellationToken token = default)
    {
        var completion = new TaskCompletionSource<PreparedReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(Build(snapshot, token)); }
            catch (OperationCanceledException) { completion.SetCanceled(token); }
            catch (Exception error) { completion.SetException(error); }
        }) { IsBackground = true, Name = "Modal report rendering" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
    private static PreparedReport Build(AnalysisReport report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var (figures, notes) = ReportFigures.Create(report, token);
        using var layout = new Layout(token);
        layout.Heading("模态分析报告", 22);
        layout.Text(report.ProjectName, 14);
        layout.Text($"{AnalysisReport.SourceLabel(report.Source)} | {report.Created:yyyy-MM-dd HH:mm:ss zzz}");
        layout.Text($"软件 {report.SoftwareVersion} | {report.ProjectState}");
        layout.Text($"报告 ID：{report.Id:D}", 9);
        layout.Heading("范围与分析设置");
        foreach (var field in report.Fields.Where(f => f.MeasurementId is null)) layout.Text(field.Name + "：" + field.Value);
        layout.Heading("质量提示与适用范围");
        foreach (var warning in report.Warnings.Concat(notes)) layout.Text("- " + warning, color: XColor.FromArgb(135, 70, 15));
        foreach (var table in report.Tables) layout.Table(table);
        layout.KeepTogether(report.Fields.Where(f => f.MeasurementId == report.Measurements[0].Definition.Id).Select(f => f.Name + "：" + f.Value), 50);
        layout.Heading("测点、来源与采样记录");
        foreach (var measurement in report.Measurements)
        {
            var fields = report.Fields.Where(f => f.MeasurementId == measurement.Definition.Id).ToArray();
            layout.KeepTogether(fields.Select(f => f.Name + "：" + f.Value));
            foreach (var field in fields) layout.Text(field.Name + "：" + field.Value);
        }
        if (report.Source == ExportSource.SharedModes)
        {
            layout.Heading("结构连接");
            var project = report.Project;
            foreach (var edge in project.Structure.Edges)
                layout.Text(project.Measurements.Single(m => m.Definition.Id == edge.Start).Definition.Response.Code + " ↔ " + project.Measurements.Single(m => m.Definition.Id == edge.End).Definition.Response.Code + $" ({edge.Start:D} / {edge.End:D})", 9);
            if (project.Structure.Edges.Count == 0) layout.Text("未定义连接；不根据编号自动连线。");
        }
        layout.NewPage(); layout.Heading("分析图表");
        foreach (var figure in figures) layout.Figure(figure);
        using var document = new PdfDocument(); document.Info.Title = report.ProjectName + " - 模态分析报告";
        document.Info.Subject = $"{AnalysisReport.Schema}; {report.Id:D}; {report.InputFingerprint}";
        document.Info.Creator = "ModalTesting " + report.SoftwareVersion;
        var previews = new List<byte[]>();
        for (var i = 0; i < layout.Pages.Count; i++)
        {
            token.ThrowIfCancellationRequested(); var page = document.AddPage(); page.Width = XUnit.FromPoint(Layout.Width); page.Height = XUnit.FromPoint(Layout.Height);
            void Draw(XGraphics g)
            {
                g.DrawRectangle(XBrushes.White, 0, 0, Layout.Width, Layout.Height);
                foreach (var item in layout.Pages[i]) item(g);
                g.DrawLine(new XPen(XColor.FromArgb(210, 220, 230), .6), 42, 795, 553, 795);
                g.DrawString($"模态测试 {report.SoftwareVersion} | 报告 {report.Id.ToString("N")[..12]} | {i + 1}/{layout.Pages.Count}", layout.Font(8), XBrushes.Gray, new XRect(42, 804, 511, 15), XStringFormats.TopLeft);
            }
            using (var g = XGraphics.FromPdfPage(page)) Draw(g);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            using (var g = XGraphics.FromDrawingContext(context, new XSize(Layout.Width, Layout.Height), XGraphicsUnit.Point)) Draw(g);
            var bitmap = new RenderTargetBitmap(794, 1123, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var image = new MemoryStream(); encoder.Save(image); previews.Add(image.ToArray());
        }
        token.ThrowIfCancellationRequested(); using var pdf = new MemoryStream(); document.Save(pdf, false); token.ThrowIfCancellationRequested();
        return new(report, pdf.ToArray(), previews.AsReadOnly(), figures, notes);
    }

    private sealed class Layout : IDisposable
    {
        public const double Width = 595.28, Height = 841.89;
        private const double Left = 42, Available = 511, Bottom = 776;
        private readonly CancellationToken token;
        private readonly XGraphics measure = XGraphics.CreateMeasureContext(new XSize(Width, Height), XGraphicsUnit.Point, XPageDirection.Downwards);
        private readonly Dictionary<double, XFont> fonts = [];
        private readonly Dictionary<double, XFont> fallbackFonts = [];
        private readonly GlyphTypeface primaryGlyphs = Glyphs("SimHei"), fallbackGlyphs = Glyphs("Arial");
        private readonly List<XImage> images = [];
        private readonly List<Stream> imageStreams = [];
        private double y = 42;
        public List<List<Action<XGraphics>>> Pages { get; } = [[]];
        public Layout(CancellationToken token) => this.token = token;
        public XFont Font(double size) => fonts.TryGetValue(size, out var font) ? font : fonts[size] = new XFont("SimHei", size, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
        private static GlyphTypeface Glyphs(string family) => new Typeface(family).TryGetGlyphTypeface(out var typeface) ? typeface : throw new InvalidOperationException($"报告需要 Windows 字体 {family}。");
        private IEnumerable<(string Text, XFont Font)> Runs(string text, double size)
        {
            var part = new StringBuilder(); bool? fallback = null;
            foreach (var rune in text.EnumerateRunes())
            {
                var useFallback = !primaryGlyphs.CharacterToGlyphMap.TryGetValue(rune.Value, out var primary) || primary == 0;
                if (useFallback && (!fallbackGlyphs.CharacterToGlyphMap.TryGetValue(rune.Value, out var glyph) || glyph == 0))
                    throw new ArgumentException($"报告字体无法表示字符 U+{rune.Value:X4}（{rune}），请调整相关名称或来源文字后重试。");
                if (fallback is not null && fallback != useFallback) { yield return (part.ToString(), FontFor(fallback.Value)); part.Clear(); }
                fallback = useFallback; part.Append(rune);
            }
            if (part.Length > 0) yield return (part.ToString(), FontFor(fallback!.Value));
            XFont FontFor(bool useFallback) => !useFallback ? Font(size) : fallbackFonts.TryGetValue(size, out var font) ? font : fallbackFonts[size] = new XFont("Arial", size, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
        }
        private double TextWidth(string text, double size) => Runs(text, size).Sum(run => measure.MeasureString(run.Text, run.Font).Width);
        public void NewPage()
        {
            token.ThrowIfCancellationRequested(); if (Pages[^1].Count == 0) return;
            if (Pages.Count >= 256) throw new ArgumentException("报告超过 256 页，请减少报告范围。");
            Pages.Add([]); y = 42;
        }
        private void Space(double height) { if (y + height > Bottom) NewPage(); }
        public void Heading(string text, double size = 14) { Space(size * 2 + 34); y += 10; Text(text, size, XColor.FromArgb(23, 50, 79)); y += 4; }
        public void KeepTogether(IEnumerable<string> lines, double extraHeight = 0)
        {
            var height = extraHeight + lines.Sum(text => Wrap(text, 10.5, Available).Length * 10.5 * 1.6 + 5);
            if (height <= Bottom - 42) Space(height);
        }
        private string[] Wrap(string text, double size, double width)
        {
            var lines = new List<string>(); var line = new StringBuilder();
            foreach (var rune in text.Replace("\r", "").EnumerateRunes())
            {
                token.ThrowIfCancellationRequested();
                if (rune.Value == '\n') { lines.Add(line.ToString()); line.Clear(); continue; }
                var part = Rune.IsControl(rune) ? " " : rune.ToString();
                if (line.Length > 0 && TextWidth(line.ToString() + part, size) > width) { lines.Add(line.ToString()); line.Clear(); }
                line.Append(part);
            }
            lines.Add(line.ToString()); return lines.ToArray();
        }
        private void Line(string text, double x, double top, double size, XColor color)
        {
            foreach (var run in Runs(text, size))
            {
                var left = x;
                Pages[^1].Add(g => g.DrawString(run.Text, run.Font, new XSolidBrush(color), new XRect(left, top, Available, size * 1.8), XStringFormats.TopLeft));
                x += measure.MeasureString(run.Text, run.Font).Width;
            }
        }
        public void Text(string text, double size = 10.5, XColor? color = null)
        {
            foreach (var line in Wrap(text, size, Available)) { Space(size * 1.6); Line(line, Left, y, size, color ?? XColor.FromArgb(35, 48, 65)); y += size * 1.6; } y += 5;
        }
        public void Table(ReportTable table)
        {
            Heading(table.Title);
            var widths = Enumerable.Repeat(Available / table.Columns.Count, table.Columns.Count).ToArray();
            if (table.Columns.Count == 2 && table.Columns[1].Contains("ID")) { widths[0] = 65; widths[1] = Available - 65; }
            void Row(IReadOnlyList<string> cells, bool header)
            {
                var wrapped = cells.Select((c, i) => Wrap(c, 9.5, widths[i] - 12)).ToArray(); var count = wrapped.Max(c => c.Length);
                for (var first = 0; first < count;)
                {
                    if (y + 25 > Bottom) { NewPage(); if (!header) Row(table.Columns, true); }
                    var take = Math.Min(count - first, Math.Max(1, (int)((Bottom - y - 9) / 15))); var height = take * 15 + 9; var top = y; double x = Left;
                    for (var column = 0; column < widths.Length; column++)
                    {
                        var rect = new XRect(x, top, widths[column], height);
                        Pages[^1].Add(g => g.DrawRectangle(new XPen(XColor.FromArgb(220, 226, 232), .5), new XSolidBrush(header ? XColor.FromArgb(235, 241, 247) : XColors.White), rect));
                        for (var j = 0; j < take && first + j < wrapped[column].Length; j++) Line(wrapped[column][first + j], x + 6, top + 4 + j * 15, 9.5, XColor.FromArgb(35, 48, 65));
                        x += widths[column];
                    }
                    y += height; first += take;
                }
            }
            Row(table.Columns, true); foreach (var row in table.Rows) Row(row, false); y += 10;
        }
        public void Figure(ReportFigure figure)
        {
            var caption = Wrap(figure.Caption, 9.5, Available); const double imageHeight = Available * 900 / 1600;
            Space(imageHeight + caption.Length * 15 + 22);
            var stream = new MemoryStream(figure.Png); imageStreams.Add(stream); var image = XImage.FromStream(stream); images.Add(image); var top = y;
            Pages[^1].Add(g => g.DrawImage(image, Left, top, Available, imageHeight)); y += imageHeight + 5;
            foreach (var line in caption) { Line(line, Left, y, 9.5, XColors.DimGray); y += 15; } y += 17;
        }
        public void Dispose() { foreach (var image in images) image.Dispose(); foreach (var stream in imageStreams) stream.Dispose(); measure.Dispose(); }
    }
}
