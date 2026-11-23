using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.TestSupport;

/// <summary>Controlled trajectories for interaction tests; not a production scan or a measured signal.</summary>
public static class DuplicateReviewFixture
{
    public static readonly string[] DraftKeys=["12:0","24:0","24:1"];
    public static AdvancedModalResult Create(bool twoPhysical=false,bool committedBoth=true,bool refined=false,bool failedGap=false,bool coexist=false)
    {
        var second=twoPhysical?100.5:100.05;
        var modes=twoPhysical?new[]{new FittedMode(100,.02,1e-7),new FittedMode(second,.02,-7e-8),new FittedMode(220,.025,5e-8)}:
            [new FittedMode(second,.02,1e-7),new FittedMode(220,.025,5e-8)];
        var input=new FrequencyResponse(Enumerable.Range(0,761).Select(i=>
        {
            var f=20+.5*i;return new FrfSample(f,modes.Aggregate(new Complex(1e-9,0),(v,m)=>v+m.ResponseAt(f)));
        }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"受控断链复核样例（非实测）");
        var orders=new List<ModalOrderResult>();var previous=new Dictionary<string,ModalPole>();
        for(var order=4;order<=24;order+=2)
        {
            var current=new Dictionary<string,ModalPole>();
            void Add(string id,double f)
            {
                var prior=previous.GetValueOrDefault(id);
                current[id]=new(order,current.Count,f,id=="strong"?.025:.02,prior is null?PoleStability.New:PoleStability.FrequencyAndDamping,
                    prior is null?0:prior.Consecutive+1,prior?.Index,prior is null?null:0,prior is null?null:0);
            }
            if(!(failedGap&&order==14))
            {
                if(order is >=8 and <=12)Add("a",100);
                if(order>=16)Add("b",second);
                if(coexist&&order==6){Add("early-a",100);Add("early-b",second);}
                Add("strong",220);
            }
            orders.Add(new(order,order,0,failedGap&&order==14?"controlled failed order":null,current.Values.ToArray()));previous=current;
        }
        var scan=new AdvancedModalResult(input,new(20,400),orders);
        var result=AdvancedModalIdentifier.Reconstruct(scan,committedBoth?DraftKeys:["24:0","24:1"]);
        if(refined)
        {
            result=SharedModalRefiner.RefineSingle(result,null,SharedRefinementWeighting.EqualChannel);
            if(result.CanAdoptRefinement)result=result.WithRefinementAdoption(true,null);
        }
        return result;
    }
    public static Measurement Measurement(AdvancedModalResult scan,string name="断链复核样例") => new(MeasurementDefinition.Unspecified(name),new(scan.Input,view:new(20,400,CurveKind.Magnitude),advancedModal:scan));
}
