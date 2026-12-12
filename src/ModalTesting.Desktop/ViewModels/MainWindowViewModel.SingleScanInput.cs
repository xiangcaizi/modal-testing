using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public string SingleScanInputError { get; private set; } = "";
    private FrequencyResponse? validatedScanInput;
    private ModalScanOptions? validatedScanOptions;
    private string validatedScanError = "";

    private ModalScanOptions ParseSingleScanOptions() => new(
        ModalScanInput.Number(AnalysisMinimum, "起始频率"), ModalScanInput.Number(AnalysisMaximum, "截止频率"),
        ModalScanInput.Integer(AdvancedLowOrder, "起始模型阶次"), ModalScanInput.Integer(AdvancedHighOrder, "最高模型阶次"),
        ModalScanInput.Number(AdvancedFrequencyTolerance, "频率容差") / 100,
        ModalScanInput.Number(AdvancedDampingTolerance, "阻尼容差") / 100) { Method = AdvancedIdentification.Method, DampingRange = ReadCandidateRange(AdvancedCandidateMinimum, AdvancedCandidateMaximum) };

    private void RefreshSingleScanInput()
    {
        var error = "";
        if (Data is null) { validatedScanInput = null; validatedScanOptions = null; validatedScanError = ""; }
        if (IsAdvancedAnalysis && AnalysisSource.Kind == MultiModeSource.ImportedFrf && Data is { } input)
        {
            try
            {
                var options = ParseSingleScanOptions();
                // Repeated plot/candidate notifications must not revalidate the same immutable input.
                if (!ReferenceEquals(input, validatedScanInput) || options != validatedScanOptions)
                {
                    validatedScanInput = input; validatedScanOptions = options;
                    try { _ = AdvancedModalResult.SelectBand(input, options); validatedScanError = ""; }
                    catch (ArgumentException e) { validatedScanError = e.Message; }
                }
                error = validatedScanError;
            }
            catch (ArgumentException e) { error = e.Message; }
        }
        if (SingleScanInputError != error) { SingleScanInputError = error; Changed(nameof(SingleScanInputError)); }
        RefreshAnalysisInputFeedback();
        Changed(nameof(CanRunAnalysis)); RunAnalysisCommand?.Refresh();
    }
}
