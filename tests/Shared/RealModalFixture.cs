using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
namespace ModalTesting.TestSupport;
public static class RealModalFixture
{
    public static readonly double[] Frequencies=[27.25,29.75];
    public static readonly double[] Masses=[2,3.5];
    public static readonly double[] Damping=[.012,.018];
    public static AdvancedModalResult Create(bool transfer=false,int polarity=1,bool noisy=false,double seedShift=.004)
    {
        var gains=transfer?new[]{.7,-1.2}:new[]{1d,1d};
        var f=new FrequencyResponse(Enumerable.Range(0,901).Select(i=>
        {
            var hz=15+i*.05;var s=new Complex(0,2*Math.PI*hz);var h=new Complex(1e-8,0)+2e-5/(s*s);
            for(var j=0;j<2;j++)
            {
                var wn=2*Math.PI*Frequencies[j];var k=Masses[j]*wn*wn;var c=2*Damping[j]*Masses[j]*wn;
                h+=gains[j]/(Masses[j]*s*s+c*s+k);
            }
            if(noisy) h+=new Complex(Math.Sin(i*.77),Math.Cos(i*.31))*3e-8;
            return new FrfSample(hz,polarity*h);
        }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"independent m-c-k fixture");
        var poles=Frequencies.Select((hz,i)=>new ModalPole(4,i,hz*(1+seedShift),Damping[i]*1.3,PoleStability.New,0,null,null,null)).ToArray();
        var residues=poles.Select((p,i)=>new ModalResidue(p.Key,1e-7,-polarity*gains[i]/(2*Masses[i]*p.Pole.Imaginary))).ToArray();
        return new(f,new(15,60,4,8),[new(4,4,0,null,poles),new(6,6,0,null,[]),new(8,8,0,null,[])],residues,polarity*1e-8,polarity*2e-5);
    }
    public static ModalProject Project(AdvancedModalResult scan, bool drivingPoint = false)
    {
        var definition=new MeasurementDefinition(Guid.NewGuid(),"实模态测试",new(drivingPoint ? "敲击点" : "响应点",MeasurementDirection.PositiveZ),new("敲击点",MeasurementDirection.PositiveZ));
        return new([new(definition,new(scan.Input,view:new(15,60,CurveKind.Magnitude),advancedModal:scan))],definition.Id);
    }
}
