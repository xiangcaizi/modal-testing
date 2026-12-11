using System.IO;
using ModalTesting.Storage.Signals;

namespace ModalTesting.TestSupport;

// Isolated capture failure with explicit recovery before testing project persistence.
internal sealed class CapturePreviewSpaceProbe : ISignalSpaceProbe
{
    private int calls;
    public bool FailBeforeOpen { get; set; }
    public bool FailAfterPreflight { get; set; }
    public long AvailableBytes(string directory)
    {
        var count = Interlocked.Increment(ref calls);
        if (FailBeforeOpen) return 0;
        if (FailAfterPreflight && count > 1) throw new IOException("离线检查：容量查询暂时不可用");
        return 2L * 1024 * 1048576;
    }
    public void Recover() { FailBeforeOpen = false; FailAfterPreflight = false; }
}
