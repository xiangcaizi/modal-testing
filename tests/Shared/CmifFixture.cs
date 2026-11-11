using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.TestSupport;
public static class CmifFixture
{
    public static Measurement[] Create(bool rankOne = false, double secondHz = 100, int count = 401, double gain = 1)
    {
        // H = U diag(h1,h2) U^H, U=[1,i;i,1]/sqrt(2). Analytic singular values are |h1|,|h2|.
        return Enumerable.Range(0,4).Select(cell =>
        {
            var response = new FrequencyResponse(Enumerable.Range(0,count).Select(k =>
            {
                var f = 80+40d*k/(count-1); var a = new FittedMode(100,.01,1e-7).ResponseAt(f); var b = new FittedMode(secondHz,.01,.6e-7).ResponseAt(f);
                var value = rankOne ? a * new[]{1,2,2,4}[cell] : cell switch { 0 or 3 => (a+b)/2, 1 => Complex.ImaginaryOne*(b-a)/2, _ => Complex.ImaginaryOne*(a-b)/2 };
                return new FrfSample(f,value*gain);
            }),FrfUnit.MetresPerNewton,UnitOrigin.Derived,"Analytic FRF matrix");
            return new Measurement(new(Guid.Parse($"30000000-0000-0000-0000-{cell+1:D12}"),$"H{cell/2+1}{cell%2+1}",new($"R{cell/2+1}",MeasurementDirection.PositiveZ),new($"F{cell%2+1}",MeasurementDirection.PositiveZ)),new(response,view:new(80,120,CurveKind.Magnitude)));
        }).ToArray();
    }
    public static FrfMatrixInput Input(Measurement[]? items = null) => new(items ?? Create(),80,120,true);
}
