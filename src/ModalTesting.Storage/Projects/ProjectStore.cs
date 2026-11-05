using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Formats;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    public const string Format = "modal-testing-project";
    public const int FormatVersion = 2;
    public const int MaximumFileBytes = 64 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false, RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true, MaxDepth = 32,
        Converters = { new JsonStringEnumConverter<UnitOrigin>(allowIntegerValues: false),
            new JsonStringEnumConverter<CurveKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<SignalQuantity>(allowIntegerValues: false),
            new JsonStringEnumConverter<CaptureOrigin>(allowIntegerValues: false),
            new JsonStringEnumConverter<ImpactDecision>(allowIntegerValues: false) }
    };

    public Task<ModalProject> ReadFileAsync(string path, CancellationToken cancellationToken = default) =>
        Task.Run(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length > MaximumFileBytes) throw new FormatException("工程超过当前支持的 64 MiB 上限。");
            try
            {
                var document = await JsonSerializer.DeserializeAsync<ProjectDocument>(stream, Options, cancellationToken)
                    ?? throw new FormatException("工程内容为空。");
                cancellationToken.ThrowIfCancellationRequested();
                var project = FromDocument(document);
                cancellationToken.ThrowIfCancellationRequested();
                return project;
            }
            catch (JsonException error)
            {
                throw new FormatException($"工程 JSON 无效（路径 {error.Path ?? "$"}，行 {(error.LineNumber ?? 0) + 1}）：{error.Message}", error);
            }
            catch (ArgumentException error) { throw new FormatException("工程数据无效：" + error.Message, error); }
        }, cancellationToken);

    public Task SaveFileAsync(string path, ModalProject project, CancellationToken cancellationToken = default) =>
        Task.Run(async () =>
        {
            ArgumentNullException.ThrowIfNull(project);
            cancellationToken.ThrowIfCancellationRequested();
            var target = Path.GetFullPath(path);
            if (!string.Equals(Path.GetExtension(target), ".mtproj", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("工程文件须使用 .mtproj 扩展名。");
            var document = ToDocument(project);
            // Apply the same limits before writing as when reopening.
            ValidateDocument(document);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, Options);
            if (bytes.Length > MaximumFileBytes) throw new ArgumentException("工程超过当前支持的 64 MiB 上限。");
            cancellationToken.ThrowIfCancellationRequested();
            var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    65536, FileOptions.Asynchronous))
                {
                    await output.WriteAsync(bytes, cancellationToken);
                    await output.FlushAsync(cancellationToken);
                    output.Flush(flushToDisk: true);
                }
                cancellationToken.ThrowIfCancellationRequested();
                // Commit only after the complete same-directory temporary file has reached disk.
                // Do not fall back to deleting/truncating the previous project if replacement fails.
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { /* A leftover uniquely named temporary file is never loaded as a project. */ }
                catch (UnauthorizedAccessException) { }
            }
        }, cancellationToken);

    private static SampleDocument[] Samples(IEnumerable<FrfSample> samples) =>
        samples.Select(s => new SampleDocument(s.FrequencyHz, s.Value.Real, s.Value.Imaginary)).ToArray();
    private static IEnumerable<FrfSample> Samples(SampleDocument[] samples) =>
        samples.Select(s => new FrfSample(s.FrequencyHz, new Complex(s.Real, s.Imaginary)));

    private static ProjectDocument ToDocument(ModalProject project)
    {
        var frf = project.Frf;
        var cmp = project.Cmp;
        var fit = project.Fit;
        return new ProjectDocument(Format, FormatVersion,
            typeof(ProjectStore).Assembly.GetName().Version?.ToString() ?? "unknown", DateTimeOffset.UtcNow,
            frf is null ? null : new FrfDocument(frf.Source, frf.SourceUnit.Symbol, frf.UnitOrigin, Samples(frf.OriginalSamples)),
            cmp is null ? null : new CmpDocument(cmp.Source, cmp.SourceUnit.Identifier, cmp.UnitOrigin, cmp.OriginalLocations.ToArray(),
                cmp.OriginalModes.Select(m => new ModeDocument(m.FrequencyHz, m.DampingRatio, m.Mass, m.Stiffness, m.Shape.ToArray())).ToArray()),
            fit is null ? null : new FitDocument(SingleModeFitResult.Algorithm, fit.MinimumFrequencyHz, fit.MaximumFrequencyHz,
                fit.FrequencyHz, fit.DampingRatio, fit.StaticCompliance, fit.Background.Real, fit.Background.Imaginary,
                fit.RelativeError, fit.VariationError, Samples(fit.Samples), fit.Warnings.ToArray()),
            project.View, project.SelectedModeNumber, ToDocument(project.Acquisition));
    }

    private static ModalProject FromDocument(ProjectDocument document)
    {
        ValidateDocument(document);
        var frf = document.Frf is { } f ? new FrequencyResponse(Samples(f.Samples),
            FrfUnit.Parse(f.Unit) ?? throw new FormatException("不支持的 FRF 单位。"), f.UnitOrigin, f.Source) : null;
        var cmp = document.Cmp is { } c ? new ModalParameters(c.Modes.Select(m => new ModalMode(m.FrequencyHz,
            m.DampingRatio, m.Mass, m.Stiffness, m.Shape)), c.Locations,
            CmpUnitSystem.Parse(c.Unit) ?? throw new FormatException("不支持的 CMP 单位制。"), c.UnitOrigin, c.Source) : null;
        var fit = document.Fit is { } r ? new SingleModeFitResult(frf ?? throw new FormatException("拟合缺少 FRF 输入。"),
            r.MinimumHz, r.MaximumHz, r.FrequencyHz, r.DampingRatio, r.Compliance,
            new Complex(r.BackgroundReal, r.BackgroundImaginary), r.RelativeError, r.VariationError, Samples(r.Samples), r.Warnings) : null;
        return new ModalProject(frf, cmp, fit, document.View, document.SelectedModeNumber, FromDocument(document.Acquisition));
    }

    private static void ValidateDocument(ProjectDocument document)
    {
        if (document.Format != Format) throw new FormatException("这不是本软件的工程格式。");
        if (document.Version is not (1 or FormatVersion)) throw new FormatException($"不支持工程格式版本 {document.Version}，当前支持版本 1、{FormatVersion}。");
        if (document.Version == 1 && document.Acquisition is not null) throw new FormatException("版本 1 工程不能包含采集记录。");
        ValidateAcquisition(document.Acquisition);
        CheckText(document.ApplicationVersion, "应用版本");
        if (document.SavedUtc == default || document.SavedUtc.Offset != TimeSpan.Zero) throw new FormatException("保存时间必须为有效 UTC 时间。");
        if (document.Frf is { } f)
        {
            CheckText(f.Source, "FRF 来源"); CheckText(f.Unit, "FRF 单位");
            CheckSamples(f.Samples, 2, FrfReader.MaximumPoints);
        }
        if (document.Cmp is { } c)
        {
            CheckText(c.Source, "CMP 来源"); CheckText(c.Unit, "CMP 单位");
            if (c.Modes is null || c.Locations is null || c.Modes.Length is < 1 or > CmpReader.MaximumModes ||
                c.Locations.Length is < 1 or > CmpReader.MaximumPoints ||
                (long)c.Modes.Length * c.Locations.Length > CmpReader.MaximumShapeValues ||
                c.Modes.Any(m => m is null || m.Shape is null || m.Shape.Length != c.Locations.Length))
                throw new FormatException("CMP 阶次、测点数或振型数组无效或超限。");
        }
        if (document.Fit is { } r)
        {
            if (r.Algorithm != SingleModeFitResult.Algorithm) throw new FormatException("不支持的拟合算法版本。");
            CheckSamples(r.Samples, 12, 20_000);
            if (r.Warnings is null || r.Warnings.Length > 32) throw new FormatException("拟合质量提示无效。");
            foreach (var warning in r.Warnings) CheckText(warning, "拟合质量提示");
        }
    }

    private static void CheckText(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096) throw new FormatException($"{label}为空或过长。");
    }
    private static void CheckSamples(SampleDocument[]? samples, int minimum, int maximum)
    {
        if (samples is null || samples.Length < minimum || samples.Length > maximum || samples.Any(s => s is null))
            throw new FormatException("频响数据点数无效或超限。");
    }
}
