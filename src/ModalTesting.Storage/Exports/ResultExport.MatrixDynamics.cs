using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    public MatrixRealModalFit? MatrixDynamics { get; private init; }
    private static ResultExport PrepareMatrixDynamics(ModalProject project,ResultExportRequest request)
    {
        var model=project.Polyreference?.RealModal??throw new ArgumentException("尚无耦合动力学结果，请先完成矩阵实模态拟合。");
        if(request.Content is not (ExportContent.DynamicsParameters or ExportContent.DynamicsComparison or ExportContent.DynamicsPackage) ||
            request.Format!=(request.Content==ExportContent.DynamicsPackage?ExportFormat.Zip:ExportFormat.Csv) ||
            request.MinimumHz is not null || request.MaximumHz is not null || request.Unit is not null || request.ResultSelection!=DynamicsResultSelection.Original)
            throw new ArgumentException("耦合动力学导出使用本次完整拟合频段、SI 单位及独立矩阵模型。");
        var curves=request.Content==ExportContent.DynamicsComparison;
        var chinese=request.TableLanguage==DynamicsTableLanguage.Chinese;
        return new(request,curves?MatrixCurveHeaders(chinese):MatrixParameterHeaders(model,chinese),
            ()=>curves?MatrixCurveRows(model):MatrixParameterRows(model,chinese),null,FrfUnit.MetresPerNewton,
            $"{model.Parameters.Count} 个共同实模态 · {model.Input.Layout.Rows.Count} 个自由度 · "+(model.NeedsReview?"需复核，可导出":"当前拟合条件满足")) { MatrixDynamics=model };
    }
    internal static string[] MatrixParameterHeaders(MatrixRealModalFit model,bool chinese) => chinese
        ? ["格式","算法","输入指纹","频段下限 Hz","频段上限 Hz","归一化方式","复核状态","复核原因","模态编号","频率 Hz","阻尼比（无量纲）","参考自由度索引（从零）","参考自由度","测点等效质量 kg","阻尼系数 N·s/m","刚度 N/m",..model.Input.Layout.Rows.Select(d=>"参与分量 "+d.Label)]
        : ["schema","algorithm","input_fingerprint","minimum_hz","maximum_hz","normalization","review_status","review_reason","mode_number","frequency_hz","damping_ratio","reference_index","reference_dof","mass_kg","damping_n_s_per_m","stiffness_n_per_m",..Enumerable.Range(1,model.Input.Layout.Rows.Count).Select(i=>"phi_"+i)];
    internal static IEnumerable<object?[]> MatrixParameterRows(MatrixRealModalFit model,bool chinese) => model.Parameters.Select(p=>(object?[])
        ["modal-matrix-dynamics-v1",MatrixRealModalFit.Algorithm,model.Input.Fingerprint,model.Input.MinimumHz,model.Input.MaximumHz,
        chinese?"每阶最强测量自由度为 +1":"strongest-measured-dof-positive-v1",chinese?(model.NeedsReview?"需复核，可导出":"当前拟合条件满足"):(model.NeedsReview?"needs-review":"fit-criteria-met"),
        string.Join("；",model.ReviewReasons),p.Number,p.FrequencyHz,p.DampingRatio,p.ReferenceIndex,p.Reference,p.MassKg,p.DampingNsPerM,p.StiffnessNPerM,..p.Shape.Cast<object?>()]);
    internal static string[] MatrixCurveHeaders(bool chinese) => chinese
        ? ["响应索引（从零）","激励索引（从零）","响应自由度","激励自由度","频率 Hz","实测实部 m/N","实测虚部 m/N","拟合实部 m/N","拟合虚部 m/N","实测幅值 m/N","实测相位 °","拟合幅值 m/N","拟合相位 °","残差幅值 m/N","高频残余项 m/N","低频残余项 m/(N·s²)"]
        : ["response_index","excitation_index","response_dof","excitation_dof","frequency_hz","measured_real","measured_imaginary","fitted_real","fitted_imaginary","measured_magnitude","measured_phase_deg","fitted_magnitude","fitted_phase_deg","residual_magnitude","upper_residual_m_per_n","lower_residual_m_per_n_s2"];
    internal static IEnumerable<object?[]> MatrixCurveRows(MatrixRealModalFit model)
    {
        var dofs=model.Input.Layout.Rows.Count;
        for(var c=0;c<dofs*dofs;c++) for(var k=0;k<model.Input.Frequencies.Count;k++)
        {
            var h=model.Input.Values[c][k];var fit=model.Samples[c][k];
            yield return [c/dofs,c%dofs,model.Input.Layout.Rows[c/dofs].Label,model.Input.Layout.Columns[c%dofs].Label,
                model.Input.Frequencies[k],h.Real,h.Imaginary,fit.Real,fit.Imaginary,h.Magnitude,h.Magnitude==0?null:h.Phase*180/Math.PI,
                fit.Magnitude,fit.Magnitude==0?null:fit.Phase*180/Math.PI,(h-fit).Magnitude,model.Data.UpperResiduals[c],model.Data.LowerResiduals[c]];
        }
    }
    internal static object MatrixMetadata(MatrixRealModalFit fit) => new
    {
        schema="modal-matrix-dynamics-v1",algorithm=MatrixRealModalFit.Algorithm,input_fingerprint=fit.Input.Fingerprint,
        response_unit="m/N",frequency_unit="Hz",minimum_hz=fit.Input.MinimumHz,maximum_hz=fit.Input.MaximumHz,
        normalization="strongest-measured-dof-positive-v1",review_status=fit.NeedsReview?"needs-review":"fit-criteria-met",review_reasons=fit.ReviewReasons,
        iterations=fit.Data.Iterations,stop=fit.Data.Stop.ToString(),relative_error=fit.RelativeError,cell_relative_errors=fit.RelativeErrors,reciprocity_error=fit.ReciprocityError,
        coordinates=fit.Input.Layout.Rows.Select((d,i)=>new { index=i,point=d.Code,axis=d.Axis,label=d.Label }),
        sources=fit.Input.Measurements.Select((m,c)=>new { cell_index=c,id=m.Definition.Id,name=m.Definition.Name,source=m.Data.Frf!.Source,
            response=m.Definition.Response,excitation=m.Definition.Excitation }),
        modes=fit.Parameters.Select((p,i)=>new { number=p.Number,pole_key=fit.Data.Modes[i].PoleKey,frequency_hz=p.FrequencyHz,damping_ratio=p.DampingRatio,
            reference_index=p.ReferenceIndex,reference_dof=p.Reference,mass_kg=p.MassKg,damping_n_s_per_m=p.DampingNsPerM,stiffness_n_per_m=p.StiffnessNPerM,
            shape=p.Shape,static_vector_sqrt_m_per_n=fit.Data.Modes[i].StaticVector }),
        phi=Enumerable.Range(0,fit.Input.Layout.Rows.Count).Select(i=>fit.Parameters.Select(p=>p.Shape[i]).ToArray()),
        residuals=new { order="row-major",upper_m_per_n=fit.Data.UpperResiduals,lower_m_per_n_s2=fit.Data.LowerResiduals },
        equations="Mq*qdd+Cq*qd+Kq*q=Phi^T*F; x=Phi*q. Residual matrices are added once in frequency domain within the fitted band.",
        interpretation="Reference-point modal equivalents, not structure weight. Canonical positive coordinate axes. Keep Phi and the declared DOF order."
    };
}
