using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Separable real modal FRF fitting; stacked real/imaginary rows, scaled QR, bounded pole updates.</summary>
public static class RealModalFitter
{
    public static RealModalFit Fit(AdvancedModalResult baseline, RealModalBasis basis, int forcePolarity = 1,
        CancellationToken token = default, IProgress<int>? progress = null, bool? useRefinementSeed = null,
        RealModalSearchSettings? searchSettings = null)
    {
        token.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(basis) || forcePolarity is not (1 or -1) || baseline.Selected.Count is < 1 or > 8)
            throw new ArgumentException("实模态拟合需要 1—8 个已选模态及明确的模型约定。");
        if (useRefinementSeed == true && baseline.Refinement is null) throw new ArgumentException("尚无复数精修初值。");
        var seedRefinement = useRefinementSeed == false ? null : baseline.Refinement;
        var seeds = baseline.SelectedPoles.Select((p,i)=>new RealModalSeed(p.Key,
            seedRefinement?.Data.Poles[i].FrequencyHz ?? p.FrequencyHz,
            Math.Clamp(seedRefinement?.Data.Poles[i].DampingRatio ?? p.DampingRatio,.0001,.199))).ToArray();
        if (searchSettings is not null)
        {
            searchSettings.Validate(baseline.Selected.Select(p=>p.PoleKey).ToArray());
            searchSettings=searchSettings with { Bounds=Array.AsReadOnly(searchSettings.Bounds.ToArray()) };
            seeds=RealModalSearchSettings.Seeds(baseline,searchSettings.SeedSource).ToArray();
        }
        else if (seeds.Zip(seeds.Skip(1),(a,b)=>a.FrequencyHz<b.FrequencyHz).Any(ok=>!ok)) throw new ArgumentException("请按频率递增选择不同模态。");
        if(seeds.Any(s=>!double.IsFinite(s.FrequencyHz)||s.FrequencyHz<=0||!double.IsFinite(s.DampingRatio)||s.DampingRatio<=0||s.DampingRatio>=1))
            throw new ArgumentException("初值频率须为正，阻尼比须在 0 与 1 之间。");
        var n=baseline.Band.Count;var count=seeds.Length;var dimension=2*count;var scale=baseline.Band.Max(p=>p.Magnitude);
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentException("实模态需要非零、有限的频响输入。");
        var y=Vector<double>.Build.Dense(2*n,i=>forcePolarity*(i<n?baseline.Band[i].Value.Real:baseline.Band[i-n].Value.Imaginary)/scale);
        var low=new double[dimension];var high=new double[dimension];
        for(var j=0;j<count;j++)
        {
            var bounds=RealModalFit.FrequencyBounds(seeds,j,baseline.Options.MinimumHz,baseline.Options.MaximumHz);
            low[2*j]=Math.Log(bounds.Low);high[2*j]=Math.Log(bounds.High);low[2*j+1]=Math.Log(.0001);high[2*j+1]=Math.Log(.199);
            if(searchSettings is { } settings)
            {
                var b=settings.Bounds[j];
                low[2*j]=Math.Log(b.MinimumFrequencyHz);high[2*j]=Math.Log(b.MaximumFrequencyHz);
                low[2*j+1]=Math.Log(b.MinimumDampingRatio);high[2*j+1]=Math.Log(b.MaximumDampingRatio);
            }
        }
        var x=Vector<double>.Build.Dense(dimension,i=>Math.Log(i%2==0?seeds[i/2].FrequencyHz:seeds[i/2].DampingRatio));
        if(searchSettings is not null) for(var j=0;j<dimension;j++) x[j]=Math.Clamp(x[j],low[j],high[j]);
        var best=Evaluate(x);var lambda=.001;var iterations=0;var stop=SharedRefinementStop.IterationLimit;
        var initialError=best.Residual.L2Norm()/y.L2Norm();
        if(Enumerable.Range(0,dimension).All(j=>low[j]==high[j])) stop=SharedRefinementStop.Converged;
        for(var iteration=0;iteration<RealModalFit.MaximumIterations && stop!=SharedRefinementStop.Converged;iteration++)
        {
            token.ThrowIfCancellationRequested();iterations=iteration+1;progress?.Report(iterations);
            var jacobian=Matrix<double>.Build.Dense(2*n,dimension);
            for(var j=0;j<dimension;j++)
            {
                if(low[j]==high[j]) continue;
                var plus=x.Clone();var minus=x.Clone();plus[j]=Math.Min(high[j],x[j]+1e-5);minus[j]=Math.Max(low[j],x[j]-1e-5);
                jacobian.SetColumn(j,(Evaluate(plus).Residual-Evaluate(minus).Residual)/(plus[j]-minus[j]));
            }
            var gradient=jacobian.TransposeThisAndMultiply(best.Residual);
            // An outward descent direction cannot improve a constrained parameter. Keep other directions free.
            if(searchSettings is not null) for(var j=0;j<dimension;j++)
                if(low[j]==high[j] || x[j]<=low[j]+1e-12 && gradient[j]>0 || x[j]>=high[j]-1e-12 && gradient[j]<0)
                { gradient[j]=0; jacobian.SetColumn(j,Vector<double>.Build.Dense(2*n)); }
            if(gradient.InfinityNorm()<1e-10*Math.Max(1,best.Residual.L2Norm())) { stop=SharedRefinementStop.Converged;break; }
            var norms=Enumerable.Range(0,dimension).Select(j=>Math.Max(jacobian.Column(j).L2Norm(),1e-12)).ToArray();var accepted=false;
            for(var trial=0;trial<12;trial++)
            {
                token.ThrowIfCancellationRequested();var augmented=Matrix<double>.Build.Dense(2*n+dimension,dimension);
                for(var j=0;j<dimension;j++) { for(var k=0;k<2*n;k++) augmented[k,j]=jacobian[k,j]/norms[j]; augmented[2*n+j,j]=Math.Sqrt(lambda); }
                var rhs=Vector<double>.Build.Dense(2*n+dimension,i=>i<2*n?-best.Residual[i]:0);
                var step=augmented.QR(QRMethod.Thin).Solve(rhs);var next=x.Clone();
                for(var j=0;j<dimension;j++) next[j]=Math.Clamp(x[j]+Math.Clamp(step[j]/norms[j],j%2==0?-.03:-.5,j%2==0?.03:.5),low[j],high[j]);
                Evaluation candidate;
                try { candidate=Evaluate(next); } catch(ArgumentException) { lambda*=10;continue; }
                var oldCost=best.Residual.DotProduct(best.Residual);var newCost=candidate.Residual.DotProduct(candidate.Residual);
                if(newCost<oldCost)
                {
                    var improvement=(oldCost-newCost)/Math.Max(oldCost,1e-30);var movement=(next-x).InfinityNorm();
                    x=next;best=candidate;lambda=Math.Max(1e-10,lambda/3);accepted=true;
                    if(improvement<1e-9 || movement<1e-9) stop=searchSettings is null ? SharedRefinementStop.Converged : SharedRefinementStop.NoProgress;
                    break;
                }
                lambda*=10;
            }
            if(!accepted) { stop=SharedRefinementStop.NoProgress;break; }
            if(stop is SharedRefinementStop.Converged or SharedRefinementStop.NoProgress) break;
        }
        if(searchSettings is null && Enumerable.Range(0,dimension).Any(j=>Math.Min(x[j]-low[j],high[j]-x[j])<1e-7)) stop=SharedRefinementStop.Boundary;
        token.ThrowIfCancellationRequested();
        var modes=seeds.Select((s,i)=>new RealModalMode(s.PoleKey,
            searchSettings is { } a ? Math.Clamp(Math.Exp(x[2*i]),a.Bounds[i].MinimumFrequencyHz,a.Bounds[i].MaximumFrequencyHz) : Math.Exp(x[2*i]),
            searchSettings is { } b ? Math.Clamp(Math.Exp(x[2*i+1]),b.Bounds[i].MinimumDampingRatio,b.Bounds[i].MaximumDampingRatio) : Math.Clamp(Math.Exp(x[2*i+1]),.0001,.199),best.Coefficients[i]*scale)).ToArray();
        return new(baseline,new(searchSettings is null ? RealModalFit.Algorithm : RealModalFit.BoundedAlgorithm,baseline.SourceFingerprint,baseline.Options.MinimumHz,baseline.Options.MaximumHz,basis,forcePolarity,
            searchSettings?.SourceId ?? (seedRefinement is null?"original":"refinement"),seeds,modes,best.Coefficients[^2]*scale,best.Coefficients[^1]*scale,iterations,stop,searchSettings,searchSettings is null?null:initialError));

        Evaluation Evaluate(Vector<double> parameters)
        {
            token.ThrowIfCancellationRequested();var a=Matrix<double>.Build.Dense(2*n,count+2);
            for(var k=0;k<n;k++)
            {
                var hz=baseline.Band[k].FrequencyHz;var w=2*Math.PI*hz;
                for(var j=0;j<count;j++)
                {
                    var r=hz/Math.Exp(parameters[2*j]);var value=Complex.One/new Complex(1-r*r,2*Math.Exp(parameters[2*j+1])*r);
                    a[k,j]=value.Real;a[k+n,j]=value.Imaginary;
                }
                a[k,count]=1;a[k,count+1]=-1/(w*w);
            }
            var scales=Enumerable.Range(0,count+2).Select(j=>a.Column(j).L2Norm()).ToArray();
            for(var j=0;j<count+2;j++) a.SetColumn(j,a.Column(j)/scales[j]);
            var solution=Solve(a,y,basis==RealModalBasis.DrivingPoint?count:0,token);var residual=a*solution-y;
            if(residual.Any(v=>!double.IsFinite(v))) throw new ArgumentException("实模态拟合数值溢出。");
            return new(solution.Select((v,j)=>v/scales[j]).ToArray(),residual);
        }
    }
    private sealed record Evaluation(double[] Coefficients,Vector<double> Residual);

    // Lawson-Hanson active set, with the two unconstrained residual columns always passive.
    private static Vector<double> Solve(Matrix<double> a,Vector<double> y,int positiveColumns,CancellationToken token)
    {
        var passive=Enumerable.Range(0,a.ColumnCount).Where(j=>j>=positiveColumns).ToHashSet();
        Vector<double> LeastSquares()
        {
            var indices=passive.Order().ToArray();var matrix=Matrix<double>.Build.Dense(a.RowCount,indices.Length,(i,j)=>a[i,indices[j]]);
            var qr=matrix.QR(QRMethod.Thin);
            if(Enumerable.Range(0,indices.Length).Any(j=>Math.Abs(qr.R[j,j])<1e-9)) throw new ArgumentException("模态过近或残余项退化，无法稳定区分参数。");
            var fit=qr.Solve(y);var z=Vector<double>.Build.Dense(a.ColumnCount);
            for(var j=0;j<indices.Length;j++) z[indices[j]]=fit[j];return z;
        }
        var x=LeastSquares();if(positiveColumns==0) return x;
        var tolerance=1e-12*Math.Max(1,y.L2Norm());
        for(var iteration=0;iteration<200;iteration++)
        {
            token.ThrowIfCancellationRequested();var gradient=a.TransposeThisAndMultiply(y-a*x);
            var add=Enumerable.Range(0,positiveColumns).Where(j=>!passive.Contains(j)&&gradient[j]>tolerance).OrderByDescending(j=>gradient[j]).Cast<int?>().FirstOrDefault();
            if(add is null) return x;passive.Add(add.Value);
            for(var inner=0;inner<200;inner++)
            {
                token.ThrowIfCancellationRequested();var z=LeastSquares();var bad=passive.Where(j=>j<positiveColumns&&z[j]<=0).ToArray();
                if(bad.Length==0) { x=z;break; }
                var alpha=bad.Where(j=>x[j]>z[j]).Select(j=>x[j]/(x[j]-z[j])).DefaultIfEmpty(0).Min();x+=alpha*(z-x);
                foreach(var j in passive.Where(j=>j<positiveColumns&&x[j]<=tolerance).ToArray()) { passive.Remove(j);x[j]=0; }
                if(inner==199) throw new ArgumentException("非负模态系数求解未收敛。");
            }
        }
        throw new ArgumentException("非负模态系数求解未收敛。");
    }
}
