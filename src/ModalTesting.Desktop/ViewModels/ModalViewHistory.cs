namespace ModalTesting.Desktop.ViewModels;

// A viewing session only; never serialized as analysis input or result data.
internal sealed class ModalViewHistory(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly List<(double Low, double High)> previous = [];
    private (double Low, double High)? current;
    private long lastChange;
    private bool grouping;
    internal bool CanGoBack => previous.Count > 0;
    internal void Reset((double Low, double High)? range)
    {
        current = range; previous.Clear(); grouping = false;
    }
    internal void BreakGroup() => grouping = false;
    internal void Record((double Low, double High) range, bool group)
    {
        if (current == range) return;
        var now = clock.GetTimestamp();
        if (current is { } before && (!group || !grouping || clock.GetElapsedTime(lastChange, now) > TimeSpan.FromMilliseconds(500)))
        {
            if (previous.Count == 32) previous.RemoveAt(0);
            previous.Add(before);
        }
        current = range; grouping = group; lastChange = now;
    }
    internal (double Low, double High)? Back()
    {
        if (previous.Count == 0) return null;
        var range = previous[^1]; previous.RemoveAt(previous.Count - 1);
        current = range; grouping = false; return range;
    }
}
