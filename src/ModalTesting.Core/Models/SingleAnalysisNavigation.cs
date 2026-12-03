namespace ModalTesting.Core.Models;

// Display navigation only; this does not alter any fitted result or unfinished calculation settings.
public sealed record SingleAnalysisNavigation(Guid MeasurementId, MultiModeSource Source, int Method)
{
    public void Validate()
    {
        if (MeasurementId == Guid.Empty || !Enum.IsDefined(Source) || Method is < 0 or > 2)
            throw new ArgumentException("单条模态分析的查看来源或方法无效。");
    }
}
