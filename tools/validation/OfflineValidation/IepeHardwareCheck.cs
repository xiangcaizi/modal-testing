using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModalTesting.Acquisition.NiDaqmx;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Signals;

internal static partial class Program
{
    // Explicit opt-in only. Caller must confirm that recording has stopped and wiring matches this file.
    private static async Task CheckIepeHardware(string recordPath)
    {
        using var reader = await SignalFileReader.OpenAsync(Path.GetFullPath(recordPath));
        var header=reader.Header;
        if (header.Origin!=SignalOrigin.Hardware || header.Configuration is null)
            throw new ArgumentException("An actual hardware recording with channel configuration is required.");
        var model=new MainWindowViewModel(new NiDaqmxDeviceProvider());
        try
        {
            await model.RefreshVoltageDevicesAsync();
            var device=model.VoltageDevices.SingleOrDefault(d=>d.SerialNumber==header.SerialNumber && header.Device==d.Product+" / "+d.Name)
                ?? throw new IOException("The connected device does not match the saved recording. No task was opened.");
            model.SelectedVoltageDevice=device;
            model.VoltageRate=header.RequestedRateHz.ToString(System.Globalization.CultureInfo.InvariantCulture);
            model.ApplySignalSetup(new(model.SignalCaptureSetup.Id,model.SignalCaptureSetup.Revision+1,header.Configuration.Setup.Channels));
            Console.WriteLine("Checking current IEPE wiring using saved settings; no reset, AO, or signal recording.");
            await model.CheckIepeAsync();
            var directory=Path.GetFullPath("artifacts/hardware/iepe-diagnostics"); Directory.CreateDirectory(directory);
            var path=Path.Combine(directory,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".json");
            var options=new JsonSerializerOptions { WriteIndented=true, Converters={new JsonStringEnumConverter()} };
            var report=JsonSerializer.Serialize(new { SourceRecording=Path.GetFullPath(recordPath), Device=device.DisplayName,
                Settings=header.Channels, CompletedUtc=DateTimeOffset.UtcNow, model.HasError, model.ErrorMessage,
                model.IepeStatusText, model.IepeStatusDetail, Diagnostics=model.IepeDiagnostics,
                Limitation="One brief check of current wiring, not a calibration or proof of accurate vibration response." },options);
            await File.WriteAllTextAsync(path,report); Console.WriteLine(report); Console.WriteLine(path);
        }
        finally { model.DisposeSignals(); }
    }
}
