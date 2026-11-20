using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static ResultExport PrepareAdvancedShared(ModalProject project, ResultExportRequest request)
    {
        var result=project.AdvancedSharedModal ?? throw new ArgumentException("没有共享极点结果。");
        if(request.Format!=ExportFormat.Csv || request.MinimumHz is not null || request.MaximumHz is not null || request.Unit is not null && request.Unit!=FrfUnit.MetresPerNewton)
            throw new ArgumentException("共享极点导出使用 CSV、SI 单位和已完成的扫描频段。");
        if (request.Content is ExportContent.RefinementParameters or ExportContent.RefinementComparison) return PrepareSharedRefinement(result, request);
        string[] common=["group_fingerprint","response_count","reference_confirmed","equal_channel_relative_error","channel_normalization","excitation_point","excitation_direction","response_point","response_direction"];
        object?[] Metadata(int i)
        {var d=result.Input.Channels[i].Definition;return [result.Input.Fingerprint,result.Channels.Count,true,result.EqualChannelError,"maximum-magnitude-per-channel",d.Excitation.Code,d.Excitation.Direction.ToString(),d.Response.Code,d.Response.Direction.ToString()];}
        if(request.Content==ExportContent.ModePairs)
        {
            if(result.Scan.Selected.Count<2) throw new ArgumentException("至少重构两个极点后才能比较可分辨性。");
            string[] headers=["group_fingerprint","algorithm","identification_algorithm","measurement_ids","measurement_names","first_pole_key","second_pole_key","first_hz","second_hz","gap_hz","gap_over_sum_halfwidths","equal_channel_complex_mac","reason"];
            return new(request,headers,()=>SharedModalConsistency.CompareSelected(result).Select(p=>(object?[])[result.Input.Fingerprint,SharedModalConsistency.Algorithm,AdvancedSharedModalResult.Algorithm,string.Join(";",result.Input.Channels.Select(c=>c.Definition.Id)),string.Join(";",result.Input.Channels.Select(c=>c.Definition.Name)),p.FirstKey,p.SecondKey,p.FirstHz,p.SecondHz,p.GapHz,p.WidthRatio,p.Mac,p.Reason]),null,FrfUnit.MetresPerNewton,"已选模态 · 重叠与可分辨性检查");
        }
        if(request.Content==ExportContent.Shapes)
        {
            if(result.Shapes.Count==0) throw new ArgumentException("请先选择极点并重构。");
            string[] headers=[..common,"algorithm","measurement_id","measurement_name","pole_key","frequency_hz","damping_ratio","anchor_measurement_id","relative_real","relative_imaginary","normalization","warning"];
            IEnumerable<object?[]> Rows()=>result.Shapes.SelectMany((s,j)=>s.Components.Select((v,i)=>(object?[])[..Metadata(i),AdvancedSharedModalResult.Algorithm,result.Input.Channels[i].Definition.Id.ToString(),result.Input.Channels[i].Definition.Name,s.PoleKey,result.Scan.SelectedPoles[j].FrequencyHz,result.Scan.SelectedPoles[j].DampingRatio,s.AnchorMeasurementId.ToString(),v.Real,v.Imaginary,"direction-corrected-max-magnitude-anchor-zero-phase","相对复留数分量，非质量归一化振型；不证明参考条件正确。"]));
            return new(request,headers,Rows,null,FrfUnit.MetresPerNewton,"共享极点 · 相对复分量");
        }
        var parts=result.Channels.Select((c,i)=>PrepareAdvancedRows(c,result.Input.Channels[i].Definition,request,AdvancedSharedModalResult.Algorithm,
            "单参考多响应公共分母；各通道按自身最大幅值归一化。无参与因子稳定判据。" + string.Join("\n",project.Measurements.Single(m=>m.Definition.Id==result.Input.Channels[i].Definition.Id).Data.SignalTransfer?.Spectrum.Warnings ?? []))).ToArray();
        if(request.Content==ExportContent.Stability)
        {
            string[] extra=["consistency_algorithm","minimum_mac","maximum_order_error","equal_channel_complex_mac","joint_consecutive","supported_responses","order_maximum_relative_error","joint_passed","consistency_reason","order_residue_real","order_residue_imaginary","order_upper_residual","order_lower_residual"];
            var keyIndex=parts[0].Headers.ToList().IndexOf("pole_key");var orderIndex=parts[0].Headers.ToList().IndexOf("order");
            IEnumerable<object?[]> Rows()=>parts.SelectMany((part,i)=>part.Rows().Select(row=>
            {
                var consistency=result.Consistency;var key=row[keyIndex] as string;var evidence=consistency?.Evidence.FirstOrDefault(e=>e.PoleKey==key);
                var estimate=consistency?.Estimates.Single(e=>e.Order==(int)row[orderIndex]!);var channel=estimate?.Channels.ElementAtOrDefault(i);var residue=channel?.Residues.FirstOrDefault(r=>r.PoleKey==key);
                return (object?[])[..Metadata(i),..row,consistency is null ? null : SharedModalConsistency.Algorithm,consistency?.Options.MinimumMac,consistency?.Options.MaximumRelativeError,evidence?.Mac,evidence?.Consecutive,evidence?.SupportedResponses,evidence?.MaximumRelativeError,evidence?.Passed,evidence?.Reason ?? estimate?.Failure ?? "尚未计算响应一致性",residue?.Real,residue?.Imaginary,channel?.UpperResidual,channel?.LowerResidual,..CandidateReviewValues(result,key,i)];
            }));
            return new(request,[..common,..parts[0].Headers,..extra,..CandidateReviewHeaders],Rows,null,FrfUnit.MetresPerNewton,"共享极点扫描及逐阶响应一致性");
        }
        if(request.Content==ExportContent.Parameters)
        {
            var keyIndex=parts[0].Headers.ToList().IndexOf("pole_key");
            IEnumerable<object?[]> Rows()=>parts.SelectMany((part,i)=>part.Rows().Select(row=>
            {
                var s=result.Consistency;var e=s?.Evidence.Single(e=>e.PoleKey==(string)row[keyIndex]!);
                return (object?[])[..Metadata(i),..row,s is null ? null : SharedModalConsistency.Algorithm,s?.Options.MinimumMac,s?.Options.MaximumRelativeError,e?.Mac,e?.Consecutive,e is null ? (bool?)null : e.Consecutive>=result.Input.Options.StableTransitions,e?.Reason ?? "尚未计算响应一致性",..CandidateReviewValues(result,(string)row[keyIndex]!,i)];
            }));
            return new(request,[..common,..parts[0].Headers,"consistency_algorithm","minimum_mac","maximum_order_error","equal_channel_complex_mac","joint_consecutive","joint_recommended","consistency_reason",..CandidateReviewHeaders],Rows,null,FrfUnit.MetresPerNewton,"共享极点参数与联合稳定依据");
        }
        return new(request,[..common,..parts[0].Headers],()=>parts.SelectMany((part,i)=>part.Rows().Select(row=>(object?[])[..Metadata(i),..row])),null,FrfUnit.MetresPerNewton,"共享极点 LSCF · "+request.Content);
    }
    private static readonly string[] CandidateReviewHeaders = ["candidate_review_algorithm","candidate_noise_assumptions_confirmed","candidate_status","candidate_recommended","structural_consecutive","recommendation_consecutive","overall_quality_passed","bandwidth_resolved","local_band_covered","local_minimum_hz","local_maximum_hz","local_frequency_rows","channel_amplitude_supported","channel_order_relative_error","channel_local_relative_error","modal_to_noise_rms","residual_to_noise_rms","channel_noise_supported","noise_unavailable_reason","noise_std_floor_m_per_n","noise_floor_points_in_scan_band","estimated_effective_averages","candidate_reason","channel_reason","minimum_modal_to_noise","maximum_residual_to_noise","minimum_local_rows","minimum_bandwidth_bins","local_halfwidth_multiplier"];
    private static object?[] CandidateReviewValues(AdvancedSharedModalResult result, string? key, int channel)
    {
        if(result.Consistency?.Review is not { } review) return new object?[CandidateReviewHeaders.Length];
        var e=review.Evidence.FirstOrDefault(e=>e.PoleKey==key);
        var c=e?.Channels.FirstOrDefault(c=>c.MeasurementId==result.Input.Channels[channel].Definition.Id);
        return [review.Options.Algorithm,review.Options.NoiseAssumptionsConfirmed,e?.Status.ToString(),e is null ? null : e.Status==SharedCandidateStatus.Recommended,
            e?.StructuralConsecutive,e?.RecommendationConsecutive,e?.OverallQualityPassed,e?.Resolved,e?.BandCovered,e?.MinimumHz,e?.MaximumHz,e?.FrequencyRows,
            c?.AmplitudeSupported,c?.OrderRelativeError,c?.LocalRelativeError,c?.ModalToNoiseRatio,c?.ResidualToNoiseRatio,c?.NoiseSupported,c?.NoiseUnavailable,c?.NoiseFloor,c?.ClampedPoints,c?.EffectiveAverages,e?.Reason,c?.Reason,
            SharedCandidateReview.MinimumModalToNoise,SharedCandidateReview.MaximumResidualToNoise,SharedCandidateReview.MinimumFrequencyRows,SharedCandidateReview.MinimumBandwidthBins,SharedCandidateReview.HalfWidthMultiplier];
    }
}
