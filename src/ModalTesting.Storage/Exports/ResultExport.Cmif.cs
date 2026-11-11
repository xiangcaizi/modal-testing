using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static ResultExport PrepareCmif(ModalProject project, ResultExportRequest request)
    {
        var result = project.Cmif ?? throw new ArgumentException("尚无 CMIF 结果。");
        if (request.Format != ExportFormat.Csv || request.Content != ExportContent.Curve || request.MinimumHz is not null || request.MaximumHz is not null || request.Unit is not null && request.Unit != FrfUnit.MetresPerNewton)
            throw new ArgumentException("CMIF 仅按已计算频段导出 SI 奇异值与平方 CSV。");
        string[] headers = ["algorithm","input_fingerprint","response_dofs","reference_dofs","measurement_ids_row_major","measurement_names_row_major","minimum_hz","maximum_hz","frequency_hz","singular_index","sigma_m_per_n","sigma_squared_m2_per_n2","sigma_over_first","normalization","warning"];
        var input = result.Input;
        IEnumerable<object?[]> Rows() => result.SingularValues.SelectMany((v,k) => v.Select((s,j) => (object?[])[CmifResult.Algorithm,input.Fingerprint,
            string.Join(";",input.Layout.Rows.Select(d => d.Label)),string.Join(";",input.Layout.Columns.Select(d => d.Label)),string.Join(";",input.Measurements.Select(m => m.Definition.Id)),string.Join(";",input.Measurements.Select(m => m.Definition.Name)),input.MinimumHz,input.MaximumHz,input.Frequencies[k],j+1,s,s*s,v[0] > 0 ? s/v[0] : (double?)null,
            "positive-axis-SI-no-channel-normalization","奇异值序号不是模态编号；不自动判定模态数量、阻尼或可分辨性。"]));
        return new(request,headers,Rows,null,FrfUnit.MetresPerNewton,"CMIF 奇异值及平方");
    }
}
