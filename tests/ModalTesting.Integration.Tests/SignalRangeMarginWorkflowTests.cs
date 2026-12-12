using System.IO;
using System.Security.Cryptography;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(5, 1)][InlineData(5, -1)][InlineData(10, 1)][InlineData(10, -1)]
    public Task SignalQualityExplainsAndLocatesH1RangeMargin(double range, int sign) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var path = files.Path("margin.mtsignal");
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Range margin fixture", "TEST", 4096, 4096,
            [new("边界电压", "test/0", "V", "DC", range, 0), new("备用", "test/1", "V", "DC", range, 0)]);
        await using (var writer = await SignalFileWriter.CreateAsync(path, header))
        {
            for (var start = 0; start < 8192; start += 4096)
            await writer.AppendAsync(new RawVoltageBlock(start, Enumerable.Range(start, 4096).Select(i => new RawVoltageSample(
                i == 501 ? sign * range * .9995 : .1 * Math.Sin(2 * Math.PI * 128 * i / 4096), 0))));
            await writer.CompleteAsync(new(8192, header.StartedUtc.AddSeconds(2), SignalCompletion.Stopped, ""));
        }
        var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        try
        {
            Assert.True(await vm.OpenSignalAsync(path), vm.ErrorMessage); await vm.AnalyzeSignalAsync();
            Assert.Equal(0, vm.SignalResult!.Quality!.OverloadCount);
            Assert.Contains("99.9%", vm.SignalQualitySummary);
            Assert.True(vm.CanLocateSignalOverload);
            await vm.LocateSignalOverloadAsync();
            Assert.Equal(501, vm.SignalTimeA!.Sample); Assert.Equal(sign * range * .9995, vm.SignalTimeA.Volts);
            await vm.SaveSignalOutputAsync(files.Path("before.csv"), "spectrum");
            var before = await File.ReadAllTextAsync(files.Path("before.csv"));
            Assert.Contains("\"at_or_above_range_count\",\"0\"", before);
            Assert.Contains("\"h1_range_screen_count\",\"1\"", before);
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.Contains("99.9%", vm.SignalQualitySummary);
            await vm.SaveSignalOutputAsync(files.Path("after.csv"), "spectrum");
            Assert.Equal(before, await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); Assert.Equal(0, hardware.OpenCalls);
        }
        finally { vm.DisposeSignals(); }
    });
}
