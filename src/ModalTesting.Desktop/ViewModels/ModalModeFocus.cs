namespace ModalTesting.Desktop.ViewModels;

// Pole keys are local to their input/scan. Display row numbers can change after reconstruction.
internal sealed class ModalModeFocus
{
    private object? scope;
    private string? key;
    public string? Resolve(object? input, IEnumerable<string> keys)
    {
        var available = keys.ToArray();
        if (!Equals(scope, input)) key = null;
        scope = input;
        if (key is null || !available.Contains(key)) key = available.FirstOrDefault();
        return key;
    }
    public bool Select(object? input, IEnumerable<string> keys, string? selected)
    {
        var available = keys.ToArray();
        var previous = Resolve(input, available);
        if (selected is null || !available.Contains(selected) || selected == previous) return false;
        key = selected; return true;
    }
}
