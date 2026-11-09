using System.Windows;

namespace ModalTesting.Desktop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() == "--verify-package")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (e.Args.Length != 2) { Shutdown(2); return; }
            try { await Diagnostics.PackageVerification.RunAsync(e.Args[1]); Shutdown(0); }
            catch (Exception error) { Console.Error.WriteLine(error); Shutdown(1); }
            return;
        }
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
