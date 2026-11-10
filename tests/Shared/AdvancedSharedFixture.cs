using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.TestSupport;

internal static class AdvancedSharedFixture
{
    public static readonly double[] Frequencies = [70,145,152,240,335,420];
    private static readonly double[][] Components = [[1,0,.3,.2,.3,0],[0,.5,-.2,1,0,.5],[.3,.01,.8,0,.01,1]];
    public static Measurement[] Create(double[]? gains=null, double noise=0, bool mixedNoise=false)
    {
        gains ??= [1,1,1];
        return Enumerable.Range(0,3).Select(channel=>
        {
            var random=new Random(100+channel);
            var response=new FrequencyResponse(Enumerable.Range(0,1001).Select(i=>
            {
                var f=10+.49*i;var h=new Complex(1e-9,0);
                for(var j=0;j<Frequencies.Length;j++)h+=new FittedMode(Frequencies[j],.008+.001*j,1e-7*Components[channel][j]).ResponseAt(f);
                h+=1e-7*noise*(mixedNoise && channel==2 ? 10 : 1)*new Complex(random.NextDouble()-.5,random.NextDouble()-.5);
                return new FrfSample(f,gains[channel]*h);
            }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"independent-six-mode-response-"+channel);
            return new Measurement(new(Guid.Parse($"10000000-0000-0000-0000-{channel+1:D12}"),$"P{channel+1} 响应",new($"P{channel+1}",channel==1 ? MeasurementDirection.NegativeZ : MeasurementDirection.PositiveZ),new("F1",MeasurementDirection.PositiveZ)),new(response,view:new(10,500,CurveKind.Magnitude)));
        }).ToArray();
    }
    public static AdvancedSharedModalInput Input(Measurement[]? measurements=null)=>new(measurements ?? Create(),new(10,500,4,24),true);
}
