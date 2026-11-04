using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Formats;

public sealed class CmpImport
{
    internal CmpImport(IEnumerable<ModalMode> modes, IEnumerable<double> locations, CmpUnitSystem? declaredUnit, string source)
    {
        Modes = Array.AsReadOnly(modes.ToArray());
        Locations = Array.AsReadOnly(locations.ToArray());
        DeclaredUnit = declaredUnit;
        Source = source;
    }

    public IReadOnlyList<ModalMode> Modes { get; }
    public IReadOnlyList<double> Locations { get; }
    public CmpUnitSystem? DeclaredUnit { get; }
    public string Source { get; }

    public ModalParameters ResolveUnit(CmpUnitSystem? userUnit = null)
    {
        if (DeclaredUnit is not null && userUnit is not null && DeclaredUnit != userUnit)
            throw new InvalidOperationException("文件已声明单位制，不能通过导入选项覆盖它。");
        var unit = DeclaredUnit ?? userUnit
            ?? throw new InvalidOperationException("文件未声明单位制，请明确选择公制或英制。");
        return new ModalParameters(Modes, Locations, unit,
            DeclaredUnit is null ? UnitOrigin.UserSelection : UnitOrigin.FileHeader, Source);
    }
}
