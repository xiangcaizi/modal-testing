using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Local variable-projection least squares. Real conjugate residues are solved at every pole trial.</summary>
public static class SharedModalRefiner
{
    public static AdvancedSharedModalResult Refine(AdvancedSharedModalResult baseline, SharedRefinementWeighting weighting,
        bool assumptionsConfirmed = false, CancellationToken token = default, IProgress<int>? progress = null, ComplexModalSearchSettings? searchSettings = null)
    {
        var seeds = searchSettings?.SeedSource == ComplexModalSeedSource.PreviousComplex
            ? baseline.Refinement?.Data.Poles.Select(p => new RealModalSeed(p.OriginalKey,p.FrequencyHz,p.DampingRatio)).ToArray() ?? throw new ArgumentException("尚无可继续的共同复数精修。") : null;
        var data = RefineData(new ModalRefinementInput(baseline.Input), baseline.Scan, weighting, assumptionsConfirmed, token, progress, searchSettings: searchSettings, sharedSeeds: seeds);
        return new(baseline.Input, baseline.Channels, baseline.Consistency, data, realRefinement: baseline.RealRefinement?.Data);
    }
    public static AdvancedSharedModalResult RefineReal(AdvancedSharedModalResult baseline, SharedRefinementWeighting weighting,
        ComplexModalSearchSettings searchSettings, bool assumptionsConfirmed = false, CancellationToken token = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(searchSettings);
        // The common editor uses PreviousComplex to mean the previous result of its own model family.
        var seeds = searchSettings.SeedSource == ComplexModalSeedSource.PreviousComplex
            ? baseline.RealRefinement?.Data.Poles.Select(p => new RealModalSeed(p.OriginalKey, p.FrequencyHz, p.DampingRatio)).ToArray()
                ?? throw new ArgumentException("尚无可继续的共同实模态精修。") : null;
        var data = RefineData(new ModalRefinementInput(baseline.Input), baseline.Scan, weighting, assumptionsConfirmed,
            token, progress, searchSettings: searchSettings, sharedSeeds: seeds, realModel: true);
        return new(baseline.Input, baseline.Channels, baseline.Consistency, baseline.Refinement?.Data, CommonModalResultKind.RealModal, data);
    }
    public static AdvancedModalResult RefineSingle(AdvancedModalResult baseline, ModalTesting.Core.Signals.SignalTransferInput? transfer,
        SharedRefinementWeighting weighting, bool assumptionsConfirmed = false, CancellationToken token = default, IProgress<int>? progress = null, ComplexModalSearchSettings? searchSettings = null)
    {
        var data = RefineData(new ModalRefinementInput(baseline, transfer), baseline, weighting, assumptionsConfirmed, token, progress, searchSettings:searchSettings);
        // A frequency boundary is a search limitation, not convergence. Retry once with a wider,
        // still ordered interval; keep the original attempt unless the same objective improves.
        if (searchSettings is null && data.Stop == SharedRefinementStop.Boundary && data.Poles.Where((p, i) =>
                Math.Abs(Math.Abs(p.FrequencyHz / baseline.SelectedPoles[i].FrequencyHz - 1) - .05) < 1e-7).Any())
        {
            var input = new ModalRefinementInput(baseline, transfer);
            try
            {
                var expanded = RefineData(input, baseline, weighting, assumptionsConfirmed, token, progress, .20);
                var first = new SharedModalRefinement(input, [baseline], data);
                var second = new SharedModalRefinement(input, [baseline], expanded);
                if (second.AfterWeightedError < first.AfterWeightedError) data = expanded;
            }
            catch (ArgumentException) { /* Keep the valid first attempt if the expanded model degenerates. */ }
        }
        return new(baseline.Input, baseline.Options, baseline.Orders, baseline.Selected, baseline.UpperResidual, baseline.LowerResidual, data, transfer, baseline.CandidateReview?.Data, realModal: baseline.RealModal?.Data);
    }
    private static SharedRefinementData RefineData(ModalRefinementInput input, AdvancedModalResult baseline, SharedRefinementWeighting weighting,
        bool assumptionsConfirmed, CancellationToken token, IProgress<int>? progress, double frequencyFraction = .05, ComplexModalSearchSettings? searchSettings = null, IReadOnlyList<RealModalSeed>? sharedSeeds = null, bool realModel = false)
    {
        token.ThrowIfCancellationRequested();
        if(searchSettings is not null)
        {
            searchSettings.Validate(baseline.Selected.Select(p=>p.PoleKey).ToArray());
            searchSettings=searchSettings with {Bounds=Array.AsReadOnly(searchSettings.Bounds.ToArray())};
        }
        var initial = sharedSeeds ?? ComplexModalSearchSettings.Seeds(baseline,searchSettings?.SeedSource??ComplexModalSeedSource.Original);
        if(initial.Any(s=>!double.IsFinite(s.FrequencyHz)||s.FrequencyHz<=0||!double.IsFinite(s.DampingRatio)||s.DampingRatio<=0||s.DampingRatio>=1))throw new ArgumentException("初值频率须为正，阻尼比须在 0 与 1 之间。");
        if (initial.Count is < 1 or > 8 || (long)input.Channels.Count * input.Channels[0].Samples.Count > 40_000)
            throw new ArgumentException("先提交 1—8 个极点的重构；精修首版最多处理 4 万个复数频点。");
        if (weighting == SharedRefinementWeighting.H1OutputNoise && !assumptionsConfirmed)
            throw new ArgumentException("请先核对并确认 H1 输出噪声估计的适用条件。");
        var weights = new SharedRefinementWeights(input, weighting);
        var dimension = 2 * initial.Count;
        var x = Vector<double>.Build.Dense(dimension, j => Math.Log(j % 2 == 0 ? initial[j / 2].FrequencyHz : initial[j / 2].DampingRatio));
        var low = new double[dimension]; var high = new double[dimension];
        for (var j = 0; j < initial.Count; j++)
        {
            var f = initial[j].FrequencyHz;
            low[2 * j] = Math.Log(Math.Max(Math.Max(f * (1 - frequencyFraction), input.Options.MinimumHz * (1 + 1e-9)), j == 0 ? 0 : (initial[j - 1].FrequencyHz + f) / 2));
            high[2 * j] = Math.Log(Math.Min(Math.Min(f * (1 + frequencyFraction), input.Options.MaximumHz * (1 - 1e-9)), j == initial.Count - 1 ? double.MaxValue : (initial[j + 1].FrequencyHz + f) / 2));
            low[2 * j + 1] = Math.Log(.0001); high[2 * j + 1] = Math.Log(.199);
            if(searchSettings is { } settings)
            {
                var b=settings.Bounds[j];low[2*j]=Math.Log(b.MinimumFrequencyHz);high[2*j]=Math.Log(b.MaximumFrequencyHz);
                low[2*j+1]=Math.Log(b.MinimumDampingRatio);high[2*j+1]=Math.Log(b.MaximumDampingRatio);
                x[2*j]=Math.Clamp(x[2*j],low[2*j],high[2*j]);x[2*j+1]=Math.Clamp(x[2*j+1],low[2*j+1],high[2*j+1]);
            }
            if (x[2 * j + 1] < low[2 * j + 1] || x[2 * j + 1] > high[2 * j + 1]) throw new ArgumentException("初始阻尼超出精修范围 0.01%—19.9%。");
        }
        var scale = input.Channels.Max(c => c.Samples.Max(s => s.Magnitude));
        var best = Evaluate(x); var lambda = .001; var iterations = 0; var stop = SharedRefinementStop.IterationLimit;
        var initialWeightedError=best.Residual.L2Norm()/Math.Sqrt(input.Channels.Select((c,i)=>c.Samples.Select((h,k)=>Math.Pow(h.Magnitude/scale*weights.Multipliers[i][k],2)).Sum()).Sum());
        if(Enumerable.Range(0,dimension).All(j=>low[j]==high[j]))stop=SharedRefinementStop.Converged;
        var expanded = frequencyFraction > .05;
        for (var iteration = 0; iteration < (searchSettings is not null ? SharedModalRefinement.MaximumBoundedIterations : expanded ? SharedModalRefinement.MaximumExpandedIterations : SharedModalRefinement.MaximumIterations) && stop!=SharedRefinementStop.Converged; iteration++)
        {
            token.ThrowIfCancellationRequested(); iterations = iteration + 1; progress?.Report(iterations);
            var jacobian = Matrix<double>.Build.Dense(best.Residual.Count, dimension);
            for (var j = 0; j < dimension; j++)
            {
                if(low[j]==high[j])continue;
                var plus = x.Clone(); var minus = x.Clone();
                plus[j] = Math.Min(high[j], x[j] + 1e-5); minus[j] = Math.Max(low[j], x[j] - 1e-5);
                jacobian.SetColumn(j, (Evaluate(plus).Residual - Evaluate(minus).Residual) / (plus[j] - minus[j]));
            }
            var gradient = jacobian.TransposeThisAndMultiply(best.Residual);
            if(searchSettings is not null)for(var j=0;j<dimension;j++)
                if(low[j]==high[j]||x[j]<=low[j]+1e-12&&gradient[j]>0||x[j]>=high[j]-1e-12&&gradient[j]<0)
                {gradient[j]=0;jacobian.SetColumn(j,Vector<double>.Build.Dense(best.Residual.Count));}
            if (gradient.InfinityNorm() < 1e-10 * Math.Max(1, best.Residual.L2Norm())) { stop = SharedRefinementStop.Converged; break; }
            var norms = Enumerable.Range(0, dimension).Select(j => Math.Max(jacobian.Column(j).L2Norm(), 1e-12)).ToArray();
            var accepted = false;
            for (var trial = 0; trial < 10; trial++)
            {
                token.ThrowIfCancellationRequested();
                var augmented = Matrix<double>.Build.Dense(jacobian.RowCount + dimension, dimension);
                for (var j = 0; j < dimension; j++)
                {
                    for (var i = 0; i < jacobian.RowCount; i++) augmented[i, j] = jacobian[i, j] / norms[j];
                    augmented[jacobian.RowCount + j, j] = Math.Sqrt(lambda);
                }
                var rhs = Vector<double>.Build.Dense(augmented.RowCount);
                for (var i = 0; i < best.Residual.Count; i++) rhs[i] = -best.Residual[i];
                var step = augmented.QR(QRMethod.Thin).Solve(rhs);
                var next = x.Clone();
                for (var j = 0; j < dimension; j++) next[j] = Math.Clamp(x[j] + Math.Clamp(step[j] / norms[j], j % 2 == 0 ? -.02 : -.5, j % 2 == 0 ? .02 : .5), low[j], high[j]);
                Evaluation candidate;
                try { candidate = Evaluate(next); }
                catch (ArgumentException) { lambda *= 10; continue; }
                var oldCost = best.Residual.DotProduct(best.Residual); var newCost = candidate.Residual.DotProduct(candidate.Residual);
                if (newCost < oldCost)
                {
                    var relativeImprovement = (oldCost - newCost) / Math.Max(oldCost, 1e-30);
                    var movement = (next - x).InfinityNorm(); x = next; best = candidate; lambda = Math.Max(1e-9, lambda / 3); accepted = true;
                    if (relativeImprovement < 1e-8 || movement < 1e-8) stop = SharedRefinementStop.Converged;
                    break;
                }
                lambda *= 10;
            }
            if (!accepted) { stop = SharedRefinementStop.NoProgress; break; }
            if (stop is SharedRefinementStop.Converged or SharedRefinementStop.NoProgress) break;
        }
        if (searchSettings is null && Enumerable.Range(0, dimension).Any(j => Math.Min(x[j] - low[j], high[j] - x[j]) < 1e-7)) stop = SharedRefinementStop.Boundary;
        token.ThrowIfCancellationRequested();
        return new SharedRefinementData(realModel ? SharedModalRefinement.SharedRealAlgorithm : searchSettings is not null ? (input.IsSingleResponse ? SharedModalRefinement.SingleBoundedAlgorithm : SharedModalRefinement.SharedBoundedAlgorithm) : input.IsSingleResponse ? expanded ? SharedModalRefinement.SingleExpandedAlgorithm : SharedModalRefinement.SingleAlgorithm : SharedModalRefinement.Algorithm, weighting, assumptionsConfirmed, iterations, stop, best.Poles, best.Channels, input.IsSingleResponse ? input.Transfers[0]?.Spectrum.Fingerprint : null,searchSettings,searchSettings is null?null:initial.ToArray(),searchSettings is null?null:initialWeightedError);

        Evaluation Evaluate(Vector<double> parameters)
        {
            token.ThrowIfCancellationRequested();
            var poles = initial.Select((p, j) => new RefinedModalPole(p.PoleKey, searchSettings is { } fs?Math.Clamp(Math.Exp(parameters[2*j]),fs.Bounds[j].MinimumFrequencyHz,fs.Bounds[j].MaximumFrequencyHz):Math.Exp(parameters[2*j]),searchSettings is { } zs?Math.Clamp(Math.Exp(parameters[2*j+1]),zs.Bounds[j].MinimumDampingRatio,zs.Bounds[j].MaximumDampingRatio):Math.Exp(parameters[2*j+1]))).ToArray();
            var n = input.Channels[0].Samples.Count; var columns = (realModel ? initial.Count : dimension) + 2;
            var basis = Matrix<double>.Build.Dense(2 * n, columns);
            for (var k = 0; k < n; k++)
            {
                var s = new Complex(0, 2 * Math.PI * input.Channels[0].Samples[k].FrequencyHz);
                for (var j = 0; j < poles.Length; j++)
                {
                    if (realModel)
                    {
                        var w = 2 * Math.PI * poles[j].FrequencyHz;
                        var response = 1 / (s * s + 2 * poles[j].DampingRatio * w * s + w * w);
                        basis[k, j] = response.Real; basis[k + n, j] = response.Imaginary;
                        continue;
                    }
                    var a = 1 / (s - poles[j].Pole); var b = 1 / (s - Complex.Conjugate(poles[j].Pole));
                    var real = a + b; var imaginary = Complex.ImaginaryOne * (a - b);
                    basis[k, 2 * j] = real.Real; basis[k + n, 2 * j] = real.Imaginary;
                    basis[k, 2 * j + 1] = imaginary.Real; basis[k + n, 2 * j + 1] = imaginary.Imaginary;
                }
                basis[k, columns - 2] = 1; basis[k, columns - 1] = -1 / (s.Imaginary * s.Imaginary);
            }
            var residual = Vector<double>.Build.Dense(2 * n * input.Channels.Count); var channels = new List<RefinedModalChannel>();
            for (var c = 0; c < input.Channels.Count; c++)
            {
                token.ThrowIfCancellationRequested(); var matrix = basis.Clone(); var y = Vector<double>.Build.Dense(2 * n);
                for (var k = 0; k < n; k++)
                {
                    var w = weights.Multipliers[c][k]; var h = input.Channels[c].Samples[k].Value / scale;
                    for (var j = 0; j < columns; j++) { matrix[k, j] *= w; matrix[k + n, j] *= w; }
                    y[k] = h.Real * w; y[k + n] = h.Imaginary * w;
                }
                var columnScales = Enumerable.Range(0, columns).Select(j => matrix.Column(j).L2Norm()).ToArray();
                for (var j = 0; j < columns; j++) matrix.SetColumn(j, matrix.Column(j) / columnScales[j]);
                var qr = matrix.QR(QRMethod.Thin);
                if (Enumerable.Range(0, columns).Any(j => !double.IsFinite(qr.R[j, j]) || Math.Abs(qr.R[j, j]) < 1e-9)) throw new ArgumentException("精修中出现不可分辨极点或退化残差项。");
                var solution = qr.Solve(y); var errors = matrix * solution - y;
                for (var k = 0; k < errors.Count; k++) residual[2 * n * c + k] = errors[k];
                for (var j = 0; j < columns; j++) solution[j] *= scale / columnScales[j];
                channels.Add(new(input.Channels[c].Id, poles.Select((p, j) => realModel
                    ? new ModalResidue(p.OriginalKey, 0, -solution[j] / (2 * p.Pole.Imaginary))
                    : new ModalResidue(p.OriginalKey, solution[2 * j], solution[2 * j + 1])).ToArray(), solution[^2], solution[^1]));
            }
            if (residual.Any(v => !double.IsFinite(v))) throw new ArgumentException("精修数值溢出。");
            return new(poles, channels.ToArray(), residual);
        }
    }
    private sealed record Evaluation(RefinedModalPole[] Poles, RefinedModalChannel[] Channels, Vector<double> Residual);
}
