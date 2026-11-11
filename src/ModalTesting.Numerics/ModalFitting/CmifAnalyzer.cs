using System.Numerics;
using MathNet.Numerics.LinearAlgebra;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

public static class CmifAnalyzer
{
    public static CmifResult Calculate(FrfMatrixInput input, CancellationToken token = default, IProgress<int>? progress = null)
    {
        var values = new List<double[]>(); var rows = input.Layout.Rows.Count; var columns = input.Layout.Columns.Count;
        for (var k = 0; k < input.Frequencies.Count; k++)
        {
            token.ThrowIfCancellationRequested();
            var scale = input.Values.Max(v => v[k].Magnitude);
            if (!double.IsFinite(scale)) throw new ArgumentException("矩阵幅值超出可计算范围。");
            var singular = scale == 0 ? new double[Math.Min(rows,columns)] :
                Matrix<Complex>.Build.Dense(rows,columns,(r,c) => input.Values[r*columns+c][k]/scale).Svd(false).S.Select(s => s.Magnitude*scale).OrderDescending().ToArray();
            values.Add(singular);
            if (k % 32 == 0 || k == input.Frequencies.Count-1) progress?.Report(k+1);
        }
        token.ThrowIfCancellationRequested(); return new(input,values);
    }
}
