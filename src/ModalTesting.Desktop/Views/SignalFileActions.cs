using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace ModalTesting.Desktop.Views;

internal static class SignalFileActions
{
    public static void Reveal(FrameworkElement view, string path) => Run(view, () =>
    {
        if (!File.Exists(path)) throw new IOException("原始记录已移动或无法访问。请在最近记录中定位文件。");
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            Arguments = "/select,\"" + Path.GetFullPath(path) + "\"", UseShellExecute = true
        });
    });

    public static void CopyPath(FrameworkElement view, string path) => Run(view, () =>
    {
        if (!string.IsNullOrWhiteSpace(path)) Clipboard.SetText(path);
    });

    private static void Run(FrameworkElement view, Action action)
    {
        try { action(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or ExternalException or ArgumentException)
        {
            MessageBox.Show(Window.GetWindow(view), e.Message, "记录位置", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
