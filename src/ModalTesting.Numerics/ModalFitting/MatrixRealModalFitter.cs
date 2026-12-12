using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Joint reciprocal rank-one real modal fit. Only symmetric real residual terms are projected out.</summary>
public static class MatrixRealModalFitter
{
    public static MatrixRealModalFit Fit(PolyreferenceReconstruction baseline, CancellationToken token = default, IProgress<int>? progress = null, RealModalSearchSettings? searchSettings = null, MatrixRealModalFit? previous = null)
    {
        token.ThrowIfCancellationRequested(); MatrixRealModalFit.ValidateInput(baseline);
        var input = baseline.Scan.Input; var dofs = input.Layout.Rows.Count; var cells = dofs*dofs;
        var frequencies = input.Frequencies; var n = frequencies.Count; var rows = 2*n*cells;
        var seeds = baseline.Selected.OrderBy(p=>p.FrequencyHz).Select(p=>new RealModalSeed(p.Key,p.FrequencyHz,searchSettings is null ? Math.Clamp(p.DampingRatio,.0001,.199) : p.DampingRatio)).ToArray();
        if (searchSettings is not null)
        {
            searchSettings.Validate(seeds.Select(s=>s.PoleKey).ToArray());
            if(searchSettings.SeedSource==RealModalSeedSource.ComplexRefinement)throw new ArgumentException("耦合精修初值只支持原重构或上次实模态。");
            searchSettings=searchSettings with {Bounds=Array.AsReadOnly(searchSettings.Bounds.ToArray())};
            if(searchSettings.SeedSource==RealModalSeedSource.PreviousRealModal)
            {
                if(previous is null || previous.Input.Fingerprint!=input.Fingerprint || !previous.Data.Modes.Select(m=>m.PoleKey).SequenceEqual(seeds.Select(m=>m.PoleKey)))throw new ArgumentException("尚无匹配输入和模态的上次耦合精修。");
                seeds=previous.Data.Modes.Select(m=>new RealModalSeed(m.PoleKey,m.FrequencyHz,m.DampingRatio)).ToArray();
            }
            else previous=null;
        }
        else previous=null;
        var count = seeds.Length; var stride = dofs+2; var dimension = count*stride;
        var scale = input.Values.Max(c=>c.Max(z=>z.Magnitude));
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentException("耦合拟合需要非零有限的频响矩阵。");
        var wRef = 2*Math.PI*Math.Sqrt(input.MinimumHz*input.MaximumHz);
        var lowerBasis = frequencies.Select(f=>-Math.Pow(wRef/(2*Math.PI*f),2)).ToArray();
        var lowerMean = lowerBasis.Average(); var centered = lowerBasis.Select(v=>v-lowerMean).ToArray();
        var lowerPower = centered.Sum(v=>v*v);
        var y = Vector<double>.Build.Dense(rows,i=>
        {
            var c = i/(2*n); var k = i%(2*n); var z = input.Values[c][k%n]/scale;
            return k<n ? z.Real : z.Imaginary;
        });
        var parameters = Vector<double>.Build.Dense(dimension);
        var low = Enumerable.Repeat(double.NegativeInfinity,dimension).ToArray();
        var high = Enumerable.Repeat(double.PositiveInfinity,dimension).ToArray();
        for (var r=0;r<count;r++)
        {
            var b = RealModalFit.FrequencyBounds(seeds,r,input.MinimumHz,input.MaximumHz);
            low[r*stride]=Math.Log(b.Low); high[r*stride]=Math.Log(b.High);
            low[r*stride+1]=Math.Log(.0001); high[r*stride+1]=Math.Log(.199);
            if(searchSettings is { } settings)
            {
                var bounds=settings.Bounds[r];low[r*stride]=Math.Log(bounds.MinimumFrequencyHz);high[r*stride]=Math.Log(bounds.MaximumFrequencyHz);
                low[r*stride+1]=Math.Log(bounds.MinimumDampingRatio);high[r*stride+1]=Math.Log(bounds.MaximumDampingRatio);
            }
            parameters[r*stride]=Math.Clamp(Math.Log(seeds[r].FrequencyHz),low[r*stride],high[r*stride]); parameters[r*stride+1]=Math.Clamp(Math.Log(seeds[r].DampingRatio),low[r*stride+1],high[r*stride+1]);
        }
        // Unconstrained common-pole linear LS is only an initializer. The final optimizer enforces v*v^T.
        if(previous is null)
        {
        var design = Matrix<double>.Build.Dense(2*n,count+2);
        for(var k=0;k<n;k++)
        {
            for(var r=0;r<count;r++)
            {
                var ratio=frequencies[k]/Math.Exp(parameters[r*stride]); var a=Complex.One/new Complex(1-ratio*ratio,2*Math.Exp(parameters[r*stride+1])*ratio);
                design[k,r]=a.Real; design[k+n,r]=a.Imaginary;
            }
            design[k,count]=1; design[k,count+1]=lowerBasis[k];
        }
        var columnScales=Enumerable.Range(0,count+2).Select(j=>design.Column(j).L2Norm()).ToArray();
        for(var j=0;j<count+2;j++) design.SetColumn(j,design.Column(j)/columnScales[j]);
        var qr=design.QR(QRMethod.Thin);
        if(Enumerable.Range(0,count+2).Any(j=>Math.Abs(qr.R[j,j])<1e-9)) throw new ArgumentException("所选模态或残余项无法区分，请检查选点和频段。");
        var coefficients = Enumerable.Range(0,cells).Select(c=>
        { token.ThrowIfCancellationRequested(); return qr.Solve(y.SubVector(c*2*n,2*n)).Select((v,j)=>v/columnScales[j]).ToArray(); }).ToArray();
        for(var r=0;r<count;r++)
        {
            var compliance=Matrix<double>.Build.Dense(dofs,dofs,(i,j)=>(coefficients[i*dofs+j][r]+coefficients[j*dofs+i][r])/2);
            var eigen=compliance.Evd(Symmetricity.Symmetric);
            var index=Enumerable.Range(0,dofs).MaxBy(i=>eigen.EigenValues[i].Real); var value=eigen.EigenValues[index].Real;
            if(!double.IsFinite(value) || value<=1e-14) throw new ArgumentException($"模态 {r+1} 没有可用的正向自频响贡献，请检查极点、方向或标定。");
            for(var j=0;j<dofs;j++) parameters[r*stride+2+j]=Math.Sqrt(value)*eigen.EigenVectors[j,index];
        }
        }
        else for(var r=0;r<count;r++)for(var j=0;j<dofs;j++)parameters[r*stride+2+j]=previous.Data.Modes[r].StaticVector[j]/Math.Sqrt(scale);
        var initialModes=seeds.Select((seed,r)=>new MatrixRealMode(seed.PoleKey,searchSettings is { } fs?Math.Clamp(seed.FrequencyHz,fs.Bounds[r].MinimumFrequencyHz,fs.Bounds[r].MaximumFrequencyHz):seed.FrequencyHz,
            searchSettings is { } zs?Math.Clamp(seed.DampingRatio,zs.Bounds[r].MinimumDampingRatio,zs.Bounds[r].MaximumDampingRatio):seed.DampingRatio,
            parameters.SubVector(r*stride+2,dofs).Select(v=>v*Math.Sqrt(scale)).ToArray())).ToArray();
        var best=Evaluate(parameters,false); var initialError=best.Residual.L2Norm()/y.L2Norm(); var lambda=.001; var stop=SharedRefinementStop.IterationLimit; var iterations=0;
        for(var iteration=0;iteration<MatrixRealModalFit.MaximumIterations;iteration++)
        {
            token.ThrowIfCancellationRequested(); iterations=iteration+1; progress?.Report(iterations);
            var evaluated=Evaluate(parameters,true); best=evaluated; var jacobian=evaluated.Jacobian!;
            var gradient=jacobian.TransposeThisAndMultiply(best.Residual);
            if(searchSettings is not null) for(var j=0;j<dimension;j++)
                if(low[j]==high[j] || parameters[j]<=low[j]+1e-12&&gradient[j]>0 || parameters[j]>=high[j]-1e-12&&gradient[j]<0)
                {gradient[j]=0;jacobian.SetColumn(j,Vector<double>.Build.Dense(rows));}
            if(best.Residual.L2Norm()<1e-10*y.L2Norm() || gradient.InfinityNorm()<1e-11*Math.Max(1,best.Residual.L2Norm()))
            { stop=SharedRefinementStop.Converged;break; }
            var norms=Enumerable.Range(0,dimension).Select(j=>Math.Max(jacobian.Column(j).L2Norm(),1e-12)).ToArray(); var accepted=false;
            for(var trial=0;trial<12;trial++)
            {
                token.ThrowIfCancellationRequested();
                var a=Matrix<double>.Build.Dense(rows+dimension,dimension);
                for(var j=0;j<dimension;j++) { for(var k=0;k<rows;k++) a[k,j]=jacobian[k,j]/norms[j]; a[rows+j,j]=Math.Sqrt(lambda); }
                var rhs=Vector<double>.Build.Dense(rows+dimension,i=>i<rows?-best.Residual[i]:0);
                var step=a.QR(QRMethod.Thin).Solve(rhs); var next=parameters.Clone();
                for(var j=0;j<dimension;j++)
                {
                    var member=j%stride; var cap=member==0?.03:member==1?.5:Math.Max(.01,parameters.SubVector(j/stride*stride+2,dofs).L2Norm()*.5);
                    next[j]=Math.Clamp(parameters[j]+Math.Clamp(step[j]/norms[j],-cap,cap),low[j],high[j]);
                }
                var candidate=Evaluate(next,false); var oldCost=best.Residual.DotProduct(best.Residual); var newCost=candidate.Residual.DotProduct(candidate.Residual);
                if(double.IsFinite(newCost) && newCost<oldCost)
                {
                    var improvement=(oldCost-newCost)/Math.Max(oldCost,1e-30); var movement=(next-parameters).InfinityNorm();
                    parameters=next; best=candidate; lambda=Math.Max(1e-10,lambda/3); accepted=true;
                    if(improvement<1e-10 || movement<1e-10) stop=SharedRefinementStop.Converged;
                    break;
                }
                lambda*=10;
            }
            if(!accepted) { stop=SharedRefinementStop.NoProgress;break; }
            if(stop==SharedRefinementStop.Converged) break;
        }
        if(searchSettings is null && Enumerable.Range(0,dimension).Any(j=>Math.Min(parameters[j]-low[j],high[j]-parameters[j])<1e-7)) stop=SharedRefinementStop.Boundary;
        token.ThrowIfCancellationRequested();
        var modes=seeds.Select((s,r)=>
        {
            var vector=parameters.SubVector(r*stride+2,dofs).Select(v=>v*Math.Sqrt(scale)).ToArray();
            if(vector[MatrixRealModalFit.Anchor(vector)]<0) vector=vector.Select(v=>-v).ToArray();
            return new MatrixRealMode(s.PoleKey,searchSettings is { } fs?Math.Clamp(Math.Exp(parameters[r*stride]),fs.Bounds[r].MinimumFrequencyHz,fs.Bounds[r].MaximumFrequencyHz):Math.Exp(parameters[r*stride]),Math.Clamp(Math.Exp(parameters[r*stride+1]),searchSettings?.Bounds[r].MinimumDampingRatio??.0001,searchSettings?.Bounds[r].MaximumDampingRatio??.199),vector);
        }).ToArray();
        return new(baseline,new(searchSettings is null?MatrixRealModalFit.Algorithm:MatrixRealModalFit.BoundedAlgorithm,input.Fingerprint,input.MinimumHz,input.MaximumHz,seeds,modes,
            best.Upper.Select(v=>v*scale).ToArray(),best.Lower.Select(v=>v*scale*wRef*wRef).ToArray(),iterations,stop,searchSettings,searchSettings is null?null:initialModes,searchSettings is null?null:initialError));

        Evaluation Evaluate(Vector<double> x,bool withJacobian)
        {
            token.ThrowIfCancellationRequested(); var residual=-y;
            var jac=withJacobian?Matrix<double>.Build.Dense(rows,dimension):null;
            for(var r=0;r<count;r++)
            {
                token.ThrowIfCancellationRequested(); var offset=r*stride; var fn=Math.Exp(x[offset]); var damping=Math.Exp(x[offset+1]);
                for(var k=0;k<n;k++)
                {
                    var ratio=frequencies[k]/fn; var basis=Complex.One/new Complex(1-ratio*ratio,2*damping*ratio);
                    var df=-basis*basis*new Complex(2*ratio*ratio,-2*damping*ratio);
                    var dz=-basis*basis*new Complex(0,2*damping*ratio);
                    for(var i=0;i<dofs;i++) for(var j=0;j<dofs;j++)
                    {
                        var row=(i*dofs+j)*2*n+k; var product=x[offset+2+i]*x[offset+2+j];
                        var h=product*basis; residual[row]+=h.Real; residual[row+n]+=h.Imaginary;
                        if(jac is null) continue;
                        Put(offset,product*df); Put(offset+1,product*dz);
                        for(var l=0;l<dofs;l++) Put(offset+2+l,((i==l?x[offset+2+j]:0)+(j==l?x[offset+2+i]:0))*basis);
                        void Put(int column,Complex v) { jac[row,column]=v.Real;jac[row+n,column]=v.Imaginary; }
                    }
                }
            }
            var upper=new double[cells]; var lower=new double[cells];
            Project(residual,upper,lower);
            if(jac is not null) for(var j=0;j<dimension;j++) { var column=jac.Column(j);Project(column,null,null);jac.SetColumn(j,column); }
            if(residual.Any(v=>!double.IsFinite(v))) throw new ArgumentException("耦合动力学求解溢出。");
            return new(residual,jac,upper,lower);
        }
        // Orthogonal projection onto symmetric, real [1, -wRef^2/w^2] residuals.
        void Project(Vector<double> values,double[]? upper,double[]? lower)
        {
            for(var i=0;i<dofs;i++) for(var j=i;j<dofs;j++)
            {
                int[] entries=i==j?[i*dofs+j]:[i*dofs+j,j*dofs+i]; double mean=0,slope=0;
                foreach(var c in entries) for(var k=0;k<n;k++) { var v=values[c*2*n+k];mean+=v;slope+=centered[k]*v; }
                mean/=entries.Length*n;slope/=entries.Length*lowerPower;
                foreach(var c in entries)
                {
                    for(var k=0;k<n;k++) values[c*2*n+k]-=mean+slope*centered[k];
                    if(upper is not null) { upper[c]=-mean+slope*lowerMean;lower![c]=-slope; }
                }
            }
        }
    }
    private sealed record Evaluation(Vector<double> Residual,Matrix<double>? Jacobian,double[] Upper,double[] Lower);
}
