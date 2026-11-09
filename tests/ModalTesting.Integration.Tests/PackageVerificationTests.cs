using System.IO;
using System.Text.Json;
using ModalTesting.Desktop.Diagnostics;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task PackageVerificationExercisesIsolatedRecordingRenderingAndExports() => OnDispatcher(async () =>
    {
        using var files = new Files(); var output = files.Path("package-check");
        await PackageVerification.RunAsync(output);
        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(System.IO.Path.Combine(output, "package-check.json")));
        Assert.Equal("passed", report.RootElement.GetProperty("Status").GetString());
        Assert.Equal(0, report.RootElement.GetProperty("HardwareCalls").GetInt32());
        Assert.Empty(report.RootElement.GetProperty("BindingErrors").EnumerateArray());
        Assert.Equal(.5, report.RootElement.GetProperty("BandMeanSquare").GetDouble(), 9);
        Assert.True(report.RootElement.GetProperty("RawUnchanged").GetBoolean());
        Assert.True(report.RootElement.GetProperty("CollectionRecomputed").GetBoolean());
        Assert.True(new FileInfo(System.IO.Path.Combine(output, "workbench.png")).Length > 10000);
        var pdf = await File.ReadAllBytesAsync(System.IO.Path.Combine(output, "dependency-check.pdf"));
        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));
    });

    [Fact]
    public async Task PackageVerificationRejectsExistingOrRelativeOutputsWithoutChangingThem()
    {
        using var files = new Files(); var sentinel = files.Path("existing/sentinel.txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(sentinel)!); await File.WriteAllTextAsync(sentinel, "keep");
        await Assert.ThrowsAsync<IOException>(() => PackageVerification.RunAsync(System.IO.Path.GetDirectoryName(sentinel)!));
        await Assert.ThrowsAsync<ArgumentException>(() => PackageVerification.RunAsync("relative-folder"));
        Assert.Equal("keep", await File.ReadAllTextAsync(sentinel));
        Assert.Single(Directory.EnumerateFiles(System.IO.Path.GetDirectoryName(sentinel)!));
    }
}
