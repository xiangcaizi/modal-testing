using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    // These fields share one editor, but each analysis method owns its unfinished input selection.
    // Drafts are session-only and are discarded when an engineering project is opened or created.
    private sealed record CommonInputDraft(string? InputScope, MultiModeSource Source, string Minimum, string Maximum,
        IReadOnlySet<Guid> SelectedIds, bool ReferenceConfirmed, bool MatrixConfirmed);
    private readonly Dictionary<int, CommonInputDraft> commonInputDrafts = [];

    private string? CommonInputScope(int method) => method switch
    {
        0 => SharedModal?.Input.Fingerprint,
        1 => AdvancedSharedModal?.Input.Fingerprint,
        _ => Polyreference?.Scan.Input.Fingerprint
    };
    private CommonInputDraft CaptureCommonInputDraft(int method) => new(CommonInputScope(method), SharedSource.Kind,
        SharedMinimum, SharedMaximum, SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet(),
        SharedReferenceConfirmed, MatrixConditionsConfirmed);

    // A changed input removes its result, not the user's editable settings or another method's declaration.
    // Run before removing the result so an unvisited method can retain its last applied inputs as a draft.
    private void InvalidateCommonInputConfirmation(int method)
    {
        var active = CommonMethod.Id == method;
        var draft = active ? CaptureCommonInputDraft(method)
            : commonInputDrafts.TryGetValue(method, out var saved) && saved.InputScope == CommonInputScope(method)
                ? saved : AppliedCommonInputDraft(method);
        if (draft is not null) commonInputDrafts[method] = draft with
            { InputScope = null, ReferenceConfirmed = false, MatrixConfirmed = false };
        if (!active) return;
        sharedReferenceConfirmed = false; matrixConditionsConfirmed = false;
        Changed(nameof(SharedReferenceConfirmed)); Changed(nameof(MatrixConditionsConfirmed));
    }

    private CommonInputDraft? AppliedCommonInputDraft(int method) => method switch
    {
        0 when SharedModal is { } r => new(r.Input.Fingerprint, r.Input.Source,
            ScanSettingText(r.Input.MinimumHz), ScanSettingText(r.Input.MaximumHz), r.Input.Channels.Select(c => c.Definition.Id).ToHashSet(), true, false),
        1 when AdvancedSharedModal is { } r => new(r.Input.Fingerprint, MultiModeSource.ImportedFrf,
            ScanSettingText(r.Input.Options.MinimumHz), ScanSettingText(r.Input.Options.MaximumHz), r.Input.Channels.Select(c => c.Definition.Id).ToHashSet(), true, false),
        2 when Polyreference is { } r => new(r.Scan.Input.Fingerprint, MultiModeSource.ImportedFrf,
            ScanSettingText(r.Scan.Input.MinimumHz), ScanSettingText(r.Scan.Input.MaximumHz), r.Scan.Input.Measurements.Select(m => m.Definition.Id).ToHashSet(), false, true),
        _ => null
    };

    private void ChangeCommonMethod(CommonMethodOption method)
    {
        if (IsBusy || !CommonMethods.Contains(method) || method.Id == CommonMethod.Id) return;
        var leaving = CaptureCommonInputDraft(CommonMethod.Id);
        commonInputDrafts[CommonMethod.Id] = leaving;
        usePolyreference = method.Id == 2; useSharedAdvanced = method.Id == 1;
        var draft = commonInputDrafts.TryGetValue(method.Id, out var saved) && saved.InputScope == CommonInputScope(method.Id)
            ? saved : AppliedCommonInputDraft(method.Id);
        // A method without an existing result starts from the current inputs, allowing a first scan
        // of the same measurements. Returning later restores its own draft instead.
        var inheritedSource = method.Id == 0 ? leaving.Source : MultiModeSource.ImportedFrf;
        draft ??= leaving with { InputScope = CommonInputScope(method.Id), Source = inheritedSource,
            ReferenceConfirmed = leaving.ReferenceConfirmed && leaving.Source == inheritedSource,
            MatrixConfirmed = leaving.MatrixConfirmed && leaving.Source == inheritedSource };
        sharedSource = MultiSources.Single(s => s.Kind == draft.Source);
        sharedMinimum = draft.Minimum; sharedMaximum = draft.Maximum;
        RefreshSharedSelections();
        foreach (var row in SharedSelections) row.IsSelected = draft.SelectedIds.Contains(row.Id);
        sharedReferenceConfirmed = draft.ReferenceConfirmed;
        matrixConditionsConfirmed = draft.MatrixConfirmed;
        foreach (var name in new[] { nameof(SharedSource), nameof(SharedMinimum), nameof(SharedMaximum),
            nameof(SharedReferenceConfirmed), nameof(MatrixConditionsConfirmed) }) Changed(name);
        NotifyCommonMethod(); RefreshSharedCommands();
        if (HasMultipleCommonMethods) MarkWorkbenchChanged();
    }
}
