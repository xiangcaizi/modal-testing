using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed record RefinementReviewRow(RefinementPoleReview Evidence)
{
    public string Status => Evidence.Status switch {RefinementReviewStatus.ConditionalFit=>"条件化局部符合",RefinementReviewStatus.NoiseUnavailable=>"噪声依据不足",RefinementReviewStatus.AssumptionsUnconfirmed=>"条件未确认",_=>"需复核"};
    public string Name=>$"{Evidence.BeforeHz:G6} → {Evidence.AfterHz:G6} Hz · {Status}";
}
public sealed record RefinementReviewChannelRow(RefinementChannelReview Evidence)
{
    public string Name=>Evidence.Name;
    public string BeforeNoise=>Evidence.BeforeResidualToNoise?.ToString("G5") ?? "不可用";
    public string AfterNoise=>Evidence.AfterResidualToNoise?.ToString("G5") ?? "不可用";
    public double BeforePercent=>100*Evidence.BeforeLocalError;
    public double AfterPercent=>100*Evidence.AfterLocalError;
}
public sealed partial class MainWindowViewModel
{
    private RefinementReviewRow? refinementReviewPole;
    private RefinementReviewChannelRow? refinementReviewChannel;
    public IReadOnlyList<RefinementReviewRow> RefinementReviewPoles {get;private set;}=[];
    public bool HasSharedRefinementReview=>AdvancedSharedModal?.Refinement is not null;
    public bool CanReviewCurrentSharedCandidate=>AdvancedSharedModal?.Refinement?.Data.Poles.Any(p=>p.OriginalKey==sharedCandidate?.Pole.Key)==true;
    public IReadOnlyList<RefinementReviewChannelRow> RefinementReviewChannels {get;private set;}=[];
    public RefinementReviewRow? RefinementReviewPole
    {
        get=>refinementReviewPole;
        set {if(!IsBusy && value is not null && RefinementReviewPoles.Contains(value) && Set(ref refinementReviewPole,value)) RefreshRefinementReviewChannels();}
    }
    public RefinementReviewChannelRow? RefinementReviewChannel
    {
        get=>refinementReviewChannel;
        set {if(!IsBusy && value is not null && RefinementReviewChannels.Contains(value) && Set(ref refinementReviewChannel,value)) RebuildRefinementReviewPlot();}
    }
    public string RefinementReviewSummary=>AdvancedSharedModal?.Refinement is not { } r ? "精修完成后可查看同批数据上的质量复核。" :
        $"精修后复核：{r.Review.Poles.Count(p=>p.Status==RefinementReviewStatus.ConditionalFit)} 个候选局部符合条件化门槛，{r.Review.Poles.Count(p=>p.Status!=RefinementReviewStatus.ConditionalFit)} 个需复核或补充依据。\n这属于同批数据的拟合检查，未重新验证跨阶稳定性，也不是独立数据验收。";
    public string RefinementReviewDetail=>refinementReviewPole is not { } row ? "选择已精修候选查看前后变化。" :
        $"{row.Status}：{row.Evidence.Reason}。\n频率变化 {row.Evidence.FrequencyChangePercent:G5}%；阻尼变化 {row.Evidence.DampingChangePoints:G5} 个百分点。前后共同窗口 {row.Evidence.MinimumHz:G7}—{row.Evidence.MaximumHz:G7} Hz，{row.Evidence.Rows} 个频点。\n"+
        "前后均使用已提交候选集合的完整重构。噪声容限 2.5，模态/噪声至少 5；整段误差质量提示上限 10%。局部窗口取前后共振窗口的并集，曲线与数值使用同一窗口。";
    public string RefinementReviewChannelDetail=>refinementReviewChannel is not { } row || AdvancedSharedModal?.Refinement is not { } r ? "" :
        $"{row.Name}：{row.Evidence.Reason}。模态/噪声 {row.Evidence.BeforeModalToNoise?.ToString("G5") ?? "不可用"} → {row.Evidence.AfterModalToNoise?.ToString("G5") ?? "不可用"}。\n"+
        (r.Review.NoiseProfiles[AdvancedSharedModal.Input.Channels.ToList().FindIndex(c=>c.Definition.Id==row.Evidence.MeasurementId)] is { } profile ?
            $"估计有效平均数 {profile.EffectiveAverages?.ToString("G6") ?? "不可用"}；局部复核标准差下限 {profile.Floor?.ToString("G5") ?? "不可用"} m/N，扫描段 {profile.ClampedPoints} 点受限。" : "");
    public PlotModel? RefinementReviewPlot {get;private set;}
    private void RestoreRefinementReview()
    {
        var key=refinementReviewPole?.Evidence.PoleKey;
        RefinementReviewPoles=AdvancedSharedModal?.Refinement?.Review.Poles.Select(p=>new RefinementReviewRow(p)).ToArray() ?? [];
        refinementReviewPole=RefinementReviewPoles.FirstOrDefault(p=>p.Evidence.PoleKey==key) ?? RefinementReviewPoles.FirstOrDefault();
        Changed(nameof(RefinementReviewPoles));Changed(nameof(RefinementReviewPole));Changed(nameof(RefinementReviewSummary));Changed(nameof(HasSharedRefinementReview));Changed(nameof(CanReviewCurrentSharedCandidate));RefreshRefinementReviewChannels();
    }
    private void RefreshRefinementReviewChannels()
    {
        var id=refinementReviewChannel?.Evidence.MeasurementId;
        RefinementReviewChannels=refinementReviewPole?.Evidence.Channels.Select(c=>new RefinementReviewChannelRow(c)).ToArray() ?? [];
        refinementReviewChannel=RefinementReviewChannels.FirstOrDefault(c=>c.Evidence.MeasurementId==id) ?? RefinementReviewChannels.FirstOrDefault();
        Changed(nameof(RefinementReviewChannels));Changed(nameof(RefinementReviewChannel));Changed(nameof(RefinementReviewDetail));RebuildRefinementReviewPlot();
    }
    private void RebuildRefinementReviewPlot()
    {
        RefinementReviewPlot=null;
        if(AdvancedSharedModal is {Refinement:{ } refined} result && refinementReviewPole is {Evidence:{ } p} && refinementReviewChannel is {Evidence:{ } c})
        {
            var index=result.Input.Channels.ToList().FindIndex(ch=>ch.Definition.Id==c.MeasurementId);var baseline=result.Channels[index];
            var plot=new PlotModel{Title=$"{c.Name} · {p.AfterHz:G6} Hz · 精修前后局部残差",TitleFontSize=13,DefaultFont="Microsoft YaHei UI",Background=OxyColors.White};
            plot.Axes.Add(new LinearAxis{Position=AxisPosition.Bottom,Title="频率 (Hz)",Minimum=p.MinimumHz,Maximum=p.MaximumHz});
            plot.Axes.Add(new LogarithmicAxis{Position=AxisPosition.Left,Title="残差幅值 (m/N，对数)",StringFormat="G3"});
            plot.Legends.Add(new Legend{LegendPosition=LegendPosition.TopCenter,LegendPlacement=LegendPlacement.Outside,LegendOrientation=LegendOrientation.Horizontal,LegendFontSize=11});
            void Add(string title,string color,LineStyle style,Func<int,double?> value)
            {
                var series=new LineSeries{Title=title,Color=OxyColor.Parse(color),LineStyle=style};
                for(var k=0;k<baseline.Band.Count;k++)if(baseline.Band[k].FrequencyHz>=p.MinimumHz && baseline.Band[k].FrequencyHz<=p.MaximumHz)
                {var y=value(k);series.Points.Add(y is >0 && double.IsFinite(y.Value) ? new(baseline.Band[k].FrequencyHz,y.Value) : DataPoint.Undefined);}
                plot.Series.Add(series);
            }
            Add("原重构残差","#B76816",LineStyle.Dash,k=>baseline.ResidualSamples[k].Magnitude);
            Add("精修残差","#2458A6",LineStyle.Solid,k=>(baseline.Band[k].Value-refined.Samples[index][k].Value).Magnitude);
            if(refined.Review.NoiseProfiles[index].Values is { } std)Add("估计噪声标准差","#276B48",LineStyle.Dot,k=>std[k]);
            RefinementReviewPlot=plot;
        }
        Changed(nameof(RefinementReviewPlot));Changed(nameof(RefinementReviewChannelDetail));
    }
}
