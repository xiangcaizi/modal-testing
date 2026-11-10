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
        string[] common=["group_fingerprint","response_count","reference_confirmed","equal_channel_relative_error","channel_normalization","excitation_point","excitation_direction","response_point","response_direction"];
        object?[] Metadata(int i)
        {var d=result.Input.Channels[i].Definition;return [result.Input.Fingerprint,result.Channels.Count,true,result.EqualChannelError,"maximum-magnitude-per-channel",d.Excitation.Code,d.Excitation.Direction.ToString(),d.Response.Code,d.Response.Direction.ToString()];}
        if(request.Content==ExportContent.Shapes)
        {
            if(result.Shapes.Count==0) throw new ArgumentException("请先选择极点并重构。");
            string[] headers=[..common,"algorithm","measurement_id","measurement_name","pole_key","frequency_hz","damping_ratio","anchor_measurement_id","relative_real","relative_imaginary","normalization","warning"];
            IEnumerable<object?[]> Rows()=>result.Shapes.SelectMany((s,j)=>s.Components.Select((v,i)=>(object?[])[..Metadata(i),AdvancedSharedModalResult.Algorithm,result.Input.Channels[i].Definition.Id.ToString(),result.Input.Channels[i].Definition.Name,s.PoleKey,result.Scan.SelectedPoles[j].FrequencyHz,result.Scan.SelectedPoles[j].DampingRatio,s.AnchorMeasurementId.ToString(),v.Real,v.Imaginary,"direction-corrected-max-magnitude-anchor-zero-phase","相对复留数分量，非质量归一化振型；不证明参考条件正确。"]));
            return new(request,headers,Rows,null,FrfUnit.MetresPerNewton,"共享极点 · 相对复分量");
        }
        var parts=result.Channels.Select((c,i)=>PrepareAdvancedRows(c,result.Input.Channels[i].Definition,request,AdvancedSharedModalResult.Algorithm,
            "单参考多响应公共分母；各通道按自身最大幅值归一化。无参与因子稳定判据。" + string.Join("\n",project.Measurements.Single(m=>m.Definition.Id==result.Input.Channels[i].Definition.Id).Data.SignalTransfer?.Spectrum.Warnings ?? []))).ToArray();
        return new(request,[..common,..parts[0].Headers],()=>parts.SelectMany((part,i)=>part.Rows().Select(row=>(object?[])[..Metadata(i),..row])),null,FrfUnit.MetresPerNewton,"共享极点 LSCF · "+request.Content);
    }
}
