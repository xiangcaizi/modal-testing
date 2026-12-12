using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

/// <summary>Clip screen geometry before WPF receives it; very large offscreen paths can disappear.</summary>
internal sealed class ViewportLineSeries : LineSeries
{
    protected override void RenderLine(IRenderContext rc, IList<ScreenPoint> points)
    {
        var clip = GetClippingRect();
        // Keep stroke joins outside the actual viewport. Never clamp source points or change trackers.
        var margin = Math.Max(2, StrokeThickness * 2);
        var bounds = new OxyRect(clip.Left - margin, clip.Top - margin, clip.Width + 2 * margin, clip.Height + 2 * margin);
        if (points.All(p => bounds.Contains(p))) { base.RenderLine(rc, points); return; }
        var run = new List<ScreenPoint>();
        for (var i = 1; i < points.Count; i++)
        {
            if (!ClipSegment(bounds, points[i - 1], points[i], out var first, out var last)) { Flush(); continue; }
            if (run.Count > 0 && !run[^1].Equals(first)) Flush();
            if (run.Count == 0) run.Add(first);
            run.Add(last);
        }
        Flush();
        void Flush() { if (run.Count > 1) base.RenderLine(rc, run); run.Clear(); }
    }

    internal static bool ClipSegment(OxyRect box, ScreenPoint first, ScreenPoint last, out ScreenPoint a, out ScreenPoint b)
    {
        a = b = default;
        if (!double.IsFinite(first.X) || !double.IsFinite(first.Y) || !double.IsFinite(last.X) || !double.IsFinite(last.Y)) return false;
        // Scale before differences to avoid overflow from large but finite transformed coordinates.
        var scale = Math.Max(1, Math.Max(Math.Max(Math.Abs(first.X), Math.Abs(first.Y)), Math.Max(Math.Abs(last.X), Math.Abs(last.Y))));
        var x = first.X / scale; var y = first.Y / scale;
        var dx = last.X / scale - x; var dy = last.Y / scale - y; var low = 0d; var high = 1d;
        if (!Edge(-dx, x - box.Left / scale) || !Edge(dx, box.Right / scale - x)
            || !Edge(-dy, y - box.Top / scale) || !Edge(dy, box.Bottom / scale - y)) return false;
        a = low == 0 ? first : At(low); b = high == 1 ? last : At(high); return true;
        ScreenPoint At(double t) => new(Math.Clamp((x + t * dx) * scale, box.Left, box.Right), Math.Clamp((y + t * dy) * scale, box.Top, box.Bottom));
        bool Edge(double p, double q)
        {
            if (p == 0) return q >= 0;
            var t = q / p;
            if (p < 0) { if (t > high) return false; low = Math.Max(low, t); }
            else { if (t < low) return false; high = Math.Min(high, t); }
            return true;
        }
    }
}
