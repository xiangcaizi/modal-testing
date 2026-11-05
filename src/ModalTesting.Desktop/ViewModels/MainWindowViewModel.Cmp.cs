using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Formats;

namespace ModalTesting.Desktop.ViewModels;

public sealed record ModalParameterRow(int Number, ModalMode Si, ModalMode Original);
public sealed record ModalShapeRow(int PointNumber, double LocationMetres, double OriginalLocation, double Coefficient);

public sealed partial class MainWindowViewModel
{
    private readonly CmpReader cmpReader = new();
    private ModalParameterRow? selectedMode;
    public ModalParameters? ModalData { get; private set; }
    public bool HasModalData => ModalData is not null;
    public IReadOnlyList<ModalParameterRow> ModalRows { get; private set; } = Array.Empty<ModalParameterRow>();
    public IReadOnlyList<ModalShapeRow> ShapeRows { get; private set; } = Array.Empty<ModalShapeRow>();
    public string ModalFileName => ModalData is null ? "尚未导入模态参数" : Path.GetFileName(ModalData.Source);
    public string ModalSourcePath => ModalData?.Source ?? "";
    public string ModalSummary => ModalData is null ? "导入 CMP 后可查看已有模态结果。"
        : $"{ModalData.Modes.Count} 阶实模态  ·  {ModalData.LocationsMetres.Count} 个测点  ·  来源：导入的参考结果";
    public string ModalUnitSummary => ModalData is null ? ""
        : $"原始单位制：{ModalData.SourceUnit.Label}（{(ModalData.UnitOrigin == UnitOrigin.FileHeader ? "文件声明" : "用户指定")}）";
    public ModalParameterRow? SelectedMode
    {
        get => selectedMode;
        set
        {
            if (value is not null && !ModalRows.Contains(value)) return;
            if (!Set(ref selectedMode, value)) return;
            ShapeRows = value is null || ModalData is null ? Array.Empty<ModalShapeRow>()
                : Array.AsReadOnly(ModalData.LocationsMetres.Select((location, i) =>
                    new ModalShapeRow(i + 1, location, ModalData.OriginalLocations[i], value.Si.Shape[i])).ToArray());
            Changed(nameof(ShapeRows));
            MarkProjectChanged();
        }
    }

    public async Task ImportCmpAsync(string path, Func<CmpImport, CmpUnitSystem?> chooseUnit, CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        IsBusy = true;
        ErrorMessage = "";
        StatusText = "正在读取 CMP…";
        try
        {
            var import = await cmpReader.ReadFileAsync(path, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var unit = import.DeclaredUnit ?? chooseUnit(import);
            if (unit is null)
            {
                StatusText = "已取消导入，当前参数保持不变。";
                return;
            }
            cancellationToken.ThrowIfCancellationRequested();
            var parameters = import.ResolveUnit(unit);
            var rows = Array.AsReadOnly(parameters.Modes.Select((mode, i) =>
                new ModalParameterRow(i + 1, mode, parameters.OriginalModes[i])).ToArray());
            ModalData = parameters;
            ModalRows = rows;
            foreach (var property in new[] { nameof(ModalData), nameof(HasModalData), nameof(ModalRows), nameof(ModalFileName),
                nameof(ModalSourcePath), nameof(ModalSummary), nameof(ModalUnitSummary), nameof(MeasurementStatus) })
                Changed(property);
            // Let bound selectors replace their item collections before choosing the first new mode.
            SelectedMode = rows[0];
            SelectedTab = 3;
            MarkProjectChanged();
            StatusText = $"已导入 {ModalFileName} 的参考参数。";
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消导入，当前参数保持不变。";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            ErrorMessage = $"无法导入“{Path.GetFileName(path)}”：{error.Message}";
            StatusText = HasModalData ? $"导入失败，仍显示 {ModalFileName}。" : "导入失败，尚无模态参数。";
        }
        finally { IsBusy = false; }
    }
}
