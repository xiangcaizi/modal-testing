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
    public const int FormatVersion = 43;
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
            new JsonStringEnumConverter<ImpactDecision>(allowIntegerValues: false),
            new JsonStringEnumConverter<SpectralWindow>(allowIntegerValues: false),
            new JsonStringEnumConverter<InputCoupling>(allowIntegerValues: false),
            new JsonStringEnumConverter<MultiModeSource>(allowIntegerValues: false),
            new JsonStringEnumConverter<JointTrialKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<MeasurementDirection>(allowIntegerValues: false),
            new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public async Task<ModalProject> ReadFileAsync(string path, CancellationToken cancellationToken = default) =>
        (await ReadFileWithVersionAsync(path, cancellationToken)).Project;

    public Task<(ModalProject Project, int Version)> ReadFileWithVersionAsync(string path, CancellationToken cancellationToken = default) =>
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
                // Check the actual file version before internal v7 measurement adapters are constructed.
                if (document.Version < 43 && HasInitialSettings(document)) throw new FormatException("初次拟合搜索范围与候选阻尼范围需要工程格式版本 43。");
                var project = FromDocument(ResolveSignalPaths(document, path));
                cancellationToken.ThrowIfCancellationRequested();
                return (project, document.Version);
            }
            catch (JsonException error)
            {
                throw new FormatException($"工程 JSON 无效（路径 {error.Path ?? "$"}，行 {(error.LineNumber ?? 0) + 1}）：{error.Message}", error);
            }
            catch (ArgumentException error) { throw new FormatException("工程数据无效：" + error.Message, error); }
            catch (NotSupportedException error) { throw new FormatException("工程包含不受支持的采集配置：" + error.Message, error); }
        }, cancellationToken);

    private Task SaveManifestAsync(string path, ModalProject project, CancellationToken cancellationToken = default) =>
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
            var bytes = JsonSerializer.SerializeToUtf8Bytes(RelativeSignalPaths(document, target), Options);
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

    private static ProjectDocument ToLegacyDocument(ModalProject project)
    {
        var frf = project.Frf;
        var cmp = project.Cmp;
        var fit = project.Fit;
        return new ProjectDocument(Format, 7,
            typeof(ProjectStore).Assembly.GetName().Version?.ToString() ?? "unknown", DateTimeOffset.UtcNow,
            frf is null ? null : new FrfDocument(frf.Source, frf.SourceUnit.Symbol, frf.UnitOrigin, Samples(frf.OriginalSamples)),
            cmp is null ? null : new CmpDocument(cmp.Source, cmp.SourceUnit.Identifier, cmp.UnitOrigin, cmp.OriginalLocations.ToArray(),
                cmp.OriginalModes.Select(m => new ModeDocument(m.FrequencyHz, m.DampingRatio, m.Mass, m.Stiffness, m.Shape.ToArray())).ToArray()),
            fit is null ? null : ToDocument(fit),
            project.View, project.SelectedModeNumber, ToDocument(project.Acquisition),
            new SpectralDocument(project.SpectralOptions.Window, project.SpectralOptions.RemovePreTriggerMean,
                project.Spectra is not { } spectra ? null : new SpectralResultDocument(SpectralAnalysis.Algorithm, spectra.InputFingerprint, spectra.RecordIds.ToArray(),
                    spectra.Bins.Select(b => new SpectralDensityDocument(b.Density.Force, b.Density.Response, b.Density.Cross.Real, b.Density.Cross.Imaginary)).ToArray())),
            ToDocument(project.VoltageRecord), project.SpectralFit is not { } spectralFit ? null :
                new SpectralFitDocument(SpectralFitInput.Conversion, spectralFit.Input.SourceFingerprint, ToDocument(spectralFit.Fit)),
            ToDocument(project.MultiMode));
    }

    private static ModalProject FromDocument(ProjectDocument document)
    {
        ValidateDocument(document);
        if (document.Version >= 8) return FromMeasurements(document);
        var frf = document.Frf is { } f ? new FrequencyResponse(Samples(f.Samples),
            FrfUnit.Parse(f.Unit) ?? throw new FormatException("不支持的 FRF 单位。"), f.UnitOrigin, f.Source) : null;
        var cmp = document.Cmp is { } c ? new ModalParameters(c.Modes.Select(m => new ModalMode(m.FrequencyHz,
            m.DampingRatio, m.Mass, m.Stiffness, m.Shape)), c.Locations,
            CmpUnitSystem.Parse(c.Unit) ?? throw new FormatException("不支持的 CMP 单位制。"), c.UnitOrigin, c.Source) : null;
        var fit = document.Fit is { } r ? new SingleModeFitResult(frf ?? throw new FormatException("拟合缺少 FRF 输入。"),
            r.MinimumHz, r.MaximumHz, r.FrequencyHz, r.DampingRatio, r.Compliance,
            new Complex(r.BackgroundReal, r.BackgroundImaginary), r.RelativeError, r.VariationError, Samples(r.Samples), r.Warnings, r.SearchSettings) : null;
        var acquisition = FromDocument(document.Acquisition);
        var spectralOptions = document.Spectral is { } s ? new SpectralOptions(s.Window, s.RemovePreTriggerMean) : SpectralOptions.Default;
        SpectralAnalysis? spectra = null;
        if (document.Spectral?.Result is { } result)
        {
            if (acquisition is null || !result.RecordIds.SequenceEqual(acquisition.Entries
                .Where(e => e.Decision == ImpactDecision.Accepted).Select(e => e.Record.Id)))
                throw new FormatException("谱结果来源与已接受记录不一致。");
            spectra = new SpectralAnalysis(acquisition, spectralOptions, result.Bins.Select(b =>
                new SpectralDensity(b.Force, b.Response, new Complex(b.CrossReal, b.CrossImaginary))));
            if (spectra.InputFingerprint != result.InputFingerprint) throw new FormatException("谱结果与原始记录或处理设置的校验不一致，请使用未修改的工程。");
        }
        return new ModalProject(frf, cmp, fit, document.View, document.SelectedModeNumber, acquisition, spectralOptions, spectra,
            FromDocument(document.RawVoltage), FromDocument(document.SpectralFit, spectra), FromDocument(document.MultiMode, frf, spectra));
    }

    private static void ValidateDocument(ProjectDocument document)
    {
        if (document.Format != Format) throw new FormatException("这不是本软件的工程格式。");
        if (document.Version < 18 && document.Workbench is not null) throw new FormatException("旧工程版本不能包含工作位置与频响草稿。");
        if (document.Version < 19 && document.Workbench?.Background is not null) throw new FormatException("旧工程版本不能包含背景诊断基线。");
        FromDocument(document.Workbench)?.Validate(document.Signals is null ? null : new(document.Signals.ActiveId, document.Signals.Records));
        if (document.SignalSensors is { } sensors)
        {
            if (document.Version < 14) throw new FormatException("旧工程版本不能包含传感器档案。");
            sensors.ValidateBindings(document.SignalSetup);
        }
        else if (document.Version >= 14 && document.SignalSetup?.Channels.Any(c => c.Sensor is not null) == true)
            throw new FormatException("工程缺少已绑定传感器的档案。");
        if (document.Version is < 1 or > FormatVersion) throw new FormatException($"不支持工程格式版本 {document.Version}，当前支持版本 1—{FormatVersion}。");
        if (document.Version < 42 && document.Workbench?.SingleAnalysis is not null)
            throw new FormatException("旧版本不能包含单条模态的来源与方法查看位置。");
        if (document.Version < 41 && new[] { document.AdvancedSharedModal }.Concat(document.AnalysisVersions?.Select(v => v?.Shared) ?? []).Any(s => s?.RealRefinement is not null))
            throw new FormatException("单参考共同实模态精修需要工程格式版本 41。");
        if (document.Version < 40 && (
            new[] { document.AdvancedSharedModal }.Concat(document.AnalysisVersions?.Select(v => v?.Shared) ?? []).Any(s => s?.Refinement is { } r && (r.SearchSettings is not null || r.Seeds is not null || r.InitialWeightedError is not null || r.Algorithm == SharedModalRefinement.SharedBoundedAlgorithm)) ||
            new[] { document.Polyreference }.Concat(document.AnalysisVersions?.Select(v => v?.Polyreference) ?? []).Any(p => p?.RealModal is { } r && (r.SearchSettings is not null || r.InitialModes is not null || r.InitialRelativeError is not null || r.Algorithm == MatrixRealModalFit.BoundedAlgorithm))))
            throw new FormatException("共同精修自定义搜索范围需要工程格式版本 40。");
        if (document.Version < 39 && (document.Workbench?.CommonMethod is not null || document.AdvancedSharedModal?.CurrentResult is not null || document.Polyreference?.CurrentResult is not null ||
            document.AnalysisVersions?.Any(v => v?.Shared?.CurrentResult is not null || v?.Polyreference?.CurrentResult is not null) == true))
            throw new FormatException("共同模态当前结果选择需要工程格式版本 39。");
        if (document.Version < 32 && document.Workbench?.LiveImpact is not null) throw new FormatException("旧版本不能包含实时敲击采集设置。");
        if (document.Signals is { } signals)
        {
            if (document.Version < 13) throw new FormatException("旧工程版本不能包含信号归档。");
            _ = new ModalTesting.Core.Signals.ProjectSignals(signals.ActiveId, signals.Records);
            if (signals.Records.Any(r => r.Sha256 is null)) throw new FormatException("归档记录缺少文件摘要。");
        }
        if (document.Version < 11 && document.SignalSetup is not null) throw new FormatException("旧版工程不能包含通道与传感器配置。");
        if (document.Version < 12 && document.SignalSetup is { } setup && (setup.Channels.Count != 2 || setup.Channels.Any(c => c.InputChannel is not null)))
            throw new FormatException("旧版工程不能包含可变通道或物理输入绑定。");
        ValidateMeasurements(document);
        if (document.Version < 38 && (document.Measurements ?? []).Concat(document.AnalysisVersions?.SelectMany(v => v?.Measurements ?? []) ?? [])
            .Any(m => m?.AdvancedModal?.Refinement is { } r && (r.Algorithm==SharedModalRefinement.SingleBoundedAlgorithm || r.SearchSettings is not null || r.Seeds is not null || r.InitialWeightedError is not null)))
            throw new FormatException("复数精修自定义搜索范围需要工程格式版本 38。");
        if (document.Version < 37 && (document.Measurements ?? []).Concat(document.AnalysisVersions?.SelectMany(v => v?.Measurements ?? []) ?? [])
            .Any(m => m?.AdvancedModal?.RealModal is { } r && (r.Algorithm == RealModalFit.BoundedAlgorithm || r.SearchSettings is not null || r.InitialRelativeError is not null)))
            throw new FormatException("自定义实模态搜索范围需要工程格式版本 37。");
        if (document.Version < 36 && (document.Measurements ?? []).Concat(document.AnalysisVersions?.SelectMany(v => v?.Measurements ?? []) ?? [])
            .Any(m => m?.AdvancedModal?.CurrentResult is not null)) throw new FormatException("当前单频响结果选择需要工程格式版本 36。");
        if (document.Version < 35 && (document.Polyreference?.RealModal is not null ||
            document.AnalysisVersions?.Any(v => v?.Polyreference?.RealModal is not null) == true))
            throw new FormatException("矩阵实模态动力学结果需要工程格式版本 35。");
        if (document.Version < 34 && (document.Measurements ?? []).Concat(document.AnalysisVersions?.SelectMany(v => v?.Measurements ?? []) ?? [])
            .Any(m => m?.AdvancedModal?.RealModal is not null)) throw new FormatException("实模态动力学结果需要工程格式版本 34。");
        if (document.Version < 33 && (document.Measurements ?? []).Concat(document.AnalysisVersions?.SelectMany(v => v?.Measurements ?? []) ?? [])
            .Any(m => m?.AdvancedModal is { } a && (a.Options?.Method == ModalIdentificationMethod.VectorFitting || a.Refinement?.Algorithm == SharedModalRefinement.SingleExpandedAlgorithm)))
            throw new FormatException("VF 和扩大频率搜索的精修结果需要工程格式版本 33。");
        if (document.Version < 17 && (document.SignalSetup?.Channels.Any(c => c.Input is not null) == true ||
            document.Measurements?.Any(m => m.SignalTransfer?.Source.Header.Configuration?.Setup.Channels.Any(c => c.Input is not null) == true ||
                m.SignalTransfer?.Source.Header.Channels.Any(c => c.ExcitationAmps != 0) == true) == true))
            throw new FormatException("旧工程版本不能携带输入调理或 IEPE 设置。");
        if (document.Version < 9 && document.SharedModal is not null) throw new FormatException("版本 1—8 不支持共同模态结果。");
        ValidateSharedModal(document.SharedModal);
        if (document.Version < 21 && document.AdvancedSharedModal is not null) throw new FormatException("旧版本不能包含共享极点扫描。");
        if(document.Version<22 && document.AdvancedSharedModal?.Consistency is not null) throw new FormatException("旧版本不能包含响应一致性检查。");
        ValidateAdvancedShared(document.AdvancedSharedModal);
        if (document.Version < 27 && (document.AdvancedSharedModal?.Consistency?.Options?.Review is not null ||
            document.AnalysisVersions?.Any(v => v?.Shared?.Consistency?.Options?.Review is not null) == true))
            throw new FormatException("旧版本不能包含分层候选复核设置。");
        if (document.Version < 26 && (document.AdvancedSharedModal?.Refinement is not null || document.AnalysisVersions?.Any(v => v?.Shared?.Refinement is not null) == true))
            throw new FormatException("旧版本不能包含共享极点参数精修。");
        if (document.Version < 25 && document.AnalysisVersions is { Length: > 0 }) throw new FormatException("旧版本不能包含命名分析版本。");
        if (document.Version < 23 && document.Cmif is not null) throw new FormatException("旧版本不能包含 CMIF。");
        if (document.Version < 24 && document.Polyreference is not null) throw new FormatException("旧版本不能包含多参考 pLSCF。");
        if (document.Structure is { } structure)
        {
            if (document.Version < 10 || structure.Format != StructureGeometry.Format || structure.Edges is null) throw new FormatException("结构版本、格式或连线数组无效。");
            _ = new StructureGeometry(structure.Edges);
        }
        if (document.Version < 7 && document.MultiMode?.Assessment is not null) throw new FormatException("版本 1—6 工程不能包含稳定性检查记录。");
        if (document.Version < 6 && document.MultiMode is not null) throw new FormatException("版本 1—5 工程不能包含多模态联合拟合。");
        ValidateMultiMode(document.MultiMode);
        if (document.Version < 5 && document.SpectralFit is not null) throw new FormatException("版本 1—4 工程不能包含敲击频响拟合结果。");
        if (document.SpectralFit is { } spectralFit)
        {
            if (spectralFit.Conversion != SpectralFitInput.Conversion || document.Spectral?.Result is null || spectralFit.Fit is null)
                throw new FormatException("敲击拟合的转换版本、来源或结果无效。");
            ValidateFit(spectralFit.Fit);
        }
        if (document.Version < 4 && document.RawVoltage is not null) throw new FormatException("版本 1—3 工程不能包含硬件原始电压记录。");
        ValidateVoltage(document.RawVoltage);
        if (document.Version == 1 && document.Acquisition is not null) throw new FormatException("版本 1 工程不能包含采集记录。");
        if (document.Version < 3 && document.Spectral is not null) throw new FormatException("版本 1/2 工程不能包含谱处理设置或结果。");
        if (document.Spectral is { } spectral)
        {
            _ = new SpectralOptions(spectral.Window, spectral.RemovePreTriggerMean);
            if (spectral.Result is { } result && (result.Algorithm != SpectralAnalysis.Algorithm || result.RecordIds is null ||
                result.RecordIds.Length is < 1 or > AcquisitionSession.MaximumRecords || result.Bins is null ||
                result.Bins.Length is < 129 or > 16385 || result.Bins.Any(b => b is null)))
                throw new FormatException("谱结果算法、记录来源或点数无效。");
        }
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
        if (document.Fit is { } r) ValidateFit(r);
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
