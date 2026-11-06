using System.IO;
using System.IO.Compression;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.Reporting;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using PdfSharp.Pdf.IO;

namespace ModalTesting.Integration.Tests;

public sealed class ReportWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-report-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);
    [Fact]
    public async Task PreviewUsesCommittedSharedScopeAndPreservesSavedState()
    {
        var items = SharedModalFixture.Create(); var geometry = new StructureGeometry(items.Zip(items.Skip(1), (a, b) => new StructureEdge(a.Definition.Id, b.Definition.Id)));
        await new ProjectStore().SaveFileAsync(PathFor("input.mtproj"), new(items, items[4].Definition.Id, sharedModal: SharedModalFixture.Exact(items), structure: geometry));
        var vm = new MainWindowViewModel(); Assert.True(await vm.OpenProjectAsync(PathFor("input.mtproj")));
        vm.SelectedExportSource = vm.ExportSources.Single(s => s.Kind == ExportSource.SharedModes);
        vm.SharedMinimum = "invalid draft"; var fingerprint = vm.SharedModal!.Input.Fingerprint;
        var prepared = await vm.PrepareReportAsync(); Assert.False(vm.HasError, vm.ErrorMessage); Assert.NotNull(prepared);
        Assert.Equal(12, prepared.Figures.Count); Assert.Empty(prepared.Notes); Assert.False(vm.IsDirty); Assert.False(vm.IsBusy);
        Assert.Equal(fingerprint, prepared.Snapshot.InputFingerprint); Assert.DoesNotContain(prepared.Snapshot.Fields, f => f.Value.Contains("invalid draft"));
        using var pdf = PdfReader.Open(new MemoryStream(prepared.Pdf.ToArray()), PdfDocumentOpenMode.Import);
        Assert.Equal(prepared.Pages.Count, pdf.PageCount); Assert.Contains(prepared.Snapshot.Id.ToString("D"), pdf.Info.Subject);
        using var zip = new ZipArchive(new MemoryStream(prepared.CreateFigureArchive())); Assert.Equal(13, zip.Entries.Count);
        using var manifest = JsonDocument.Parse(zip.GetEntry("report-manifest.json")!.Open());
        Assert.Equal(fingerprint, manifest.RootElement.GetProperty("InputFingerprint").GetString());
        vm.ClearSharedCommand.Execute(null); Assert.DoesNotContain(vm.ExportSources, s => s.Kind == ExportSource.SharedModes);
        Assert.Equal(5, prepared.Snapshot.Measurements.Count); Assert.Equal(fingerprint, prepared.Snapshot.InputFingerprint);
    }
    [Fact]
    public async Task RawReportIgnoresUncommittedExportRangeAndCancellationKeepsData()
    {
        var vm = new MainWindowViewModel(); await vm.ImportAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "isolated-mode-clean.frf"), _ => null);
        vm.ExportMinimum = "not a range"; var input = vm.Data;
        Assert.Null(await vm.PrepareReportAsync(new(true))); Assert.False(vm.IsBusy); Assert.True(vm.IsDirty);
        var result = await vm.PrepareReportAsync(); Assert.NotNull(result); Assert.Same(input, vm.Data);
        Assert.Equal(input!.Samples.Count, result.Snapshot.Charts[0].Frequencies.Count); Assert.True(vm.IsDirty);
        vm.NewProject(); Assert.Null(await vm.PrepareReportAsync());
    }
    [Fact]
    public async Task MissingGeometryAndHighErrorRemainVisibleInPreparedReport()
    {
        var items = SharedModalFixture.Create(wrongPhase: true); var project = new ModalProject(items, items[0].Definition.Id, sharedModal: SharedModalFixture.Exact(items));
        var result = await ReportRenderer.BuildAsync(AnalysisReport.Prepare(project, ExportSource.SharedModes, "误差示例", "已保存", "0.17.0"));
        Assert.Equal(10, result.Figures.Count); Assert.Contains(result.Notes, n => n.Contains("未定义结构连线"));
        Assert.Contains(result.Snapshot.Warnings, w => w.Contains("重构误差偏大"));
    }
    [Fact]
    public async Task AtomicOutputsPreserveExistingFileOnCancellationWrongExtensionAndConflict()
    {
        var target = PathFor("keep.pdf"); await File.WriteAllTextAsync(target, "keep");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PreparedReport.WriteFileAsync(target, new byte[] { 1 }, ".pdf", true, new(true)));
        await Assert.ThrowsAsync<IOException>(() => PreparedReport.WriteFileAsync(target, new byte[] { 1 }, ".pdf"));
        await Assert.ThrowsAsync<ArgumentException>(() => PreparedReport.WriteFileAsync(target, new byte[] { 1 }, ".png", true));
        Assert.Equal("keep", await File.ReadAllTextAsync(target)); Assert.Single(Directory.GetFiles(directory));
        await PreparedReport.WriteFileAsync(target, new byte[] { 1, 2, 3 }, ".pdf", true); Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(target));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
