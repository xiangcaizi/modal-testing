using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Formats;

/// <summary>Validated file contents, awaiting an explicit unit when the header has none.</summary>
public sealed class FrfImport
{
    internal FrfImport(IEnumerable<FrfSample> samples, FrfUnit? headerUnit, string source)
    {
        Samples = Array.AsReadOnly(samples.ToArray());
        HeaderUnit = headerUnit;
        Source = source;
    }

    public IReadOnlyList<FrfSample> Samples { get; }
    public FrfUnit? HeaderUnit { get; }
    public string Source { get; }

    public FrequencyResponse ResolveUnit(FrfUnit? userUnit = null)
    {
        if (HeaderUnit is not null && userUnit is not null && HeaderUnit != userUnit)
            throw new InvalidOperationException("文件已声明单位，不能通过导入选项覆盖它。");
        var unit = HeaderUnit ?? userUnit
            ?? throw new InvalidOperationException("文件未声明单位，请明确选择原始数据的单位。");
        return new FrequencyResponse(Samples, unit,
            HeaderUnit is null ? UnitOrigin.UserSelection : UnitOrigin.FileHeader, Source);
    }
}
