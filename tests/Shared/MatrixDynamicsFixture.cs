using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.TestSupport;

public static class MatrixDynamicsFixture
{
    public static readonly double[] Frequencies = [27.25,29.75,45,62,82,106,132,162];
    public static readonly double[] Masses = [2,3.5,1.3,4,2.5,1.8,3,2.2];
    public static readonly double[][] Shapes = [[1,.35],[-.4,1],[1,-.7],[.6,1],[1,.15],[-.8,1],[1,-.3],[.5,1]];
    public static double Damping(int r) => .012+.002*r;
    // Independent dimensional oscillators, not the production basis/evaluator.
    public static double Shape(int mode,int dof) => dof < 2 ? Shapes[mode][dof] : (mode%2==0 ? .25 : -.6);
    public static PolyreferenceAnalysis Create(int modes=2,double noise=0,bool signed=false,double seedShift=.004,bool nonreciprocal=false,int dofs=2)
    {
        var count=modes==2?901:1201; var low=modes==2?15d:10d; var high=modes==2?60d:185d;
        var random=new Random(91347); var measurements=new List<Measurement>();
        for(var i=0;i<dofs;i++) for(var j=0;j<dofs;j++)
        {
            var response=i==0?MeasurementDirection.PositiveX:i==2?MeasurementDirection.PositiveZ:signed?MeasurementDirection.NegativeY:MeasurementDirection.PositiveY;
            var force=j==0?MeasurementDirection.PositiveX:j==2?MeasurementDirection.PositiveZ:signed?MeasurementDirection.NegativeY:MeasurementDirection.PositiveY;
            var sign=(i==1&&signed?-1:1)*(j==1&&signed?-1:1);
            var samples=Enumerable.Range(0,count).Select(k=>
            {
                var f=low+(high-low)*k/(count-1); var s=new Complex(0,2*Math.PI*f);
                var h=new Complex(i==j?1e-8:-2e-9,0)+(i==j?2e-5:-3e-6)/(s*s);
                for(var r=0;r<modes;r++)
                {
                    var wn=2*Math.PI*Frequencies[r];var m=Masses[r];var stiffness=m*wn*wn;var damping=2*Damping(r)*wn*m;
                    h+=Shape(r,i)*Shape(r,j)/(m*s*s+damping*s+stiffness);
                }
                h+=noise*1e-6*new Complex(random.NextDouble()-.5,random.NextDouble()-.5);
                if(nonreciprocal&&i==0&&j==1) h*=1.8;
                return new FrfSample(f,sign*h);
            });
            measurements.Add(new(new(Guid.NewGuid(),$"H{i+1}{j+1}",new("P1",response),new("P1",force)),
                new(new FrequencyResponse(samples,FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Independent matrix m-c-k fixture"),view:new(low,high,CurveKind.Magnitude))));
        }
        var input=new FrfMatrixInput(measurements,low,high,true);var degree=2*modes;
        var poles=Enumerable.Range(0,modes).Select(r=>
        {
            var shape=Enumerable.Range(0,dofs).Select(i=>Shape(r,i)).ToArray();
            var norm=Math.Sqrt(shape.Sum(v=>v*v));var p=shape.Select(v=>new Complex(v/norm,0)).ToArray();
            return new PolyreferencePole(degree,r,Frequencies[r]*(1+seedShift),Damping(r)*1.2,p,0,false);
        }).ToArray();
        var scan=new PolyreferenceModalResult(input,new(degree,degree+4),
            [new(degree,degree*dofs,degree*dofs,0,null,poles),new(degree+2,(degree+2)*dofs,(degree+2)*dofs,0,null,[]),new(degree+4,(degree+4)*dofs,(degree+4)*dofs,0,null,[])],.4);
        var components=Enumerable.Range(0,dofs).Select(i=>Enumerable.Range(0,modes).Select(r=>
            new Complex(0,-Shape(r,i)*Math.Sqrt(Enumerable.Range(0,dofs).Sum(j=>Shape(r,j)*Shape(r,j)))/(2*Masses[r]*poles[r].Pole.Imaginary))));
        return new(scan,new(scan,poles,components,Enumerable.Range(0,dofs*dofs).Select(c=>c/dofs==c%dofs?1e-8:-2e-9),
            Enumerable.Range(0,dofs*dofs).Select(c=>c/dofs==c%dofs?2e-5:-3e-6)));
    }
    public static ModalProject Project(PolyreferenceAnalysis analysis) => new(analysis.Scan.Input.Measurements,
        analysis.Scan.Input.Measurements[0].Definition.Id,polyreference:analysis);
}
