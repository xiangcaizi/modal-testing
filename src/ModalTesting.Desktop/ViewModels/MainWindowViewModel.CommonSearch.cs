using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private CommonSearchEditor? sharedSearch,matrixSearch,sharedRealSearch;
    public CommonSearchEditor SharedSearch => sharedSearch??=new(()=>RefreshSharedRefinementCommands(),()=>!IsBusy);
    public CommonSearchEditor SharedRealSearch => sharedRealSearch??=new(()=>RefreshSharedRealCommands(),()=>!IsBusy);
    public CommonSearchEditor MatrixSearch => matrixSearch??=new(()=>FitMatrixDynamicsCommand?.Refresh(),()=>!IsBusy);
    private void RestoreCommonSearch()
    {
        var s=AdvancedSharedModal;var p=Polyreference;
        SharedSearch.Bind(s is null?null:s.Input.Fingerprint+":"+string.Join(",",s.Scan.Selected.Select(m=>m.PoleKey)),s?.Input.Options.MinimumHz??0,s?.Input.Options.MaximumHz??0,
            previous=>previous&&s?.Refinement is { } fit?fit.Data.Poles.Select(m=>new RealModalSeed(m.OriginalKey,m.FrequencyHz,m.DampingRatio)).ToArray():s?.Scan.SelectedPoles.Select(m=>new RealModalSeed(m.Key,m.FrequencyHz,m.DampingRatio)).ToArray()??[],
            s?.Refinement is not null,s?.Refinement?.Data.SearchSettings,s?.Refinement?.Bounds,restoringProject);
        SharedRealSearch.Bind(s is null?null:s.Input.Fingerprint+":"+string.Join(",",s.Scan.Selected.Select(m=>m.PoleKey)),s?.Input.Options.MinimumHz??0,s?.Input.Options.MaximumHz??0,
            previous=>previous&&s?.RealRefinement is { } real?real.Data.Poles.Select(m=>new RealModalSeed(m.OriginalKey,m.FrequencyHz,m.DampingRatio)).ToArray():s?.Scan.SelectedPoles.Select(m=>new RealModalSeed(m.Key,m.FrequencyHz,m.DampingRatio)).ToArray()??[],
            s?.RealRefinement is not null,s?.RealRefinement?.Data.SearchSettings,s?.RealRefinement?.Bounds,restoringProject);
        var settings=p?.RealModal?.Data.SearchSettings;
        MatrixSearch.Bind(p?.Reconstruction is null?null:p.Scan.Input.Fingerprint+":"+string.Join(",",p.Reconstruction.Selected.Select(m=>m.Key)),p?.Scan.Input.MinimumHz??0,p?.Scan.Input.MaximumHz??0,
            previous=>previous&&p?.RealModal is { } real?real.Data.Modes.Select(m=>new RealModalSeed(m.PoleKey,m.FrequencyHz,m.DampingRatio)).ToArray():p?.Reconstruction?.Selected.OrderBy(m=>m.FrequencyHz).Select(m=>new RealModalSeed(m.Key,m.FrequencyHz,Math.Clamp(m.DampingRatio,.0001,.199))).ToArray()??[],
            p?.RealModal is not null,settings is null?null:new(settings.SeedSource==RealModalSeedSource.PreviousRealModal?ComplexModalSeedSource.PreviousComplex:ComplexModalSeedSource.Original,settings.FrequencyPercent,settings.MinimumDampingRatio,settings.MaximumDampingRatio,settings.Bounds),p?.RealModal?.Bounds,restoringProject);
        (UsePolyreference?MatrixSearch:SharedSearch).SetDisplayOrder(CommonModes.Select(m=>m.Key));
        if (!UsePolyreference) SharedRealSearch.SetDisplayOrder(CommonModes.Select(m=>m.Key));
        Changed(nameof(CommonBoundaryNotice));Changed(nameof(CommonAppliedSearch));
    }
    private IReadOnlyList<RealModalBoundary> CommonBoundaries => CommonCurrent?.Kind switch
    {CommonModalResultKind.ComplexRefinement=>AdvancedSharedModal!.Refinement!.Boundaries,CommonModalResultKind.RealModal=>UsePolyreference?Polyreference!.RealModal!.Boundaries:AdvancedSharedModal!.RealRefinement!.Boundaries,_=>[]};
    public string CommonBoundaryNotice => string.Join("；",CommonBoundaries.Where(b=>b.TouchesBoundary).Select(b=>$"第 {CommonModes.First(m=>m.Key==b.PoleKey).Number} 阶：{b.Summary}"));
    public string CommonAppliedSearch => (CommonCurrent?.Search is { } s ? $"本次初值：{(s.SeedSource=="previous"?"上次精修":"原重构")} · 目标误差 {s.InitialError:P4} → {s.FinalError:P4}\n" : "")+
        string.Join("\n",CommonBoundaries.OrderBy(b=>CommonModes.First(m=>m.Key==b.PoleKey).Number).Select(b=>$"第 {CommonModes.First(m=>m.Key==b.PoleKey).Number} 阶 · 频率 {b.FrequencyRange} · 阻尼 {b.DampingRange} · {b.Summary}"));
}
