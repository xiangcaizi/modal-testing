using System.Numerics;
using MathNet.Numerics.IntegralTransforms;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

/// <summary>Finite test recording of separated, inverse-DFT analytical impacts. Not hardware or a general leakage model.</summary>
public sealed class FiniteModalImpactFixture : ISignalReader
{
    private readonly double[][] values;
    public FiniteModalImpactFixture(int seed, double noise = .00001, int hits = 8)
    {
        Header = SignalTransferFixture.Header();
        const int n = 2048, pre = 128, stride = 3072;
        SampleCount = (hits+1)*stride;
        Options = SignalTransferFixture.Options(Header, SampleCount) with { SegmentLength=n };
        values = Enumerable.Range(0,3).Select(_=>new double[(int)SampleCount]).ToArray();
        var random = new Random(seed);
        double Gaussian()=>Math.Sqrt(-2*Math.Log(1-random.NextDouble()))*Math.Cos(2*Math.PI*random.NextDouble());
        for(var hit=0;hit<hits;hit++)
        {
            var trigger=(hit+1)*stride;var amplitude=30+random.NextDouble()*10;values[2][trigger]=amplitude*.02;
            for(var c=0;c<2;c++)
            {
                var fft=new Complex[n];
                for(var k=1;k<n/2;k++)
                {
                    var f=k*Header.ActualRateHz/n;var omega2=Math.Pow(2*Math.PI*f,2);
                    fft[k]=-omega2*NoisySharedFixture.Truth(c,f)*amplitude*Complex.FromPolarCoordinates(1,-2*Math.PI*k*pre/n)+
                        omega2*1e-6*noise*amplitude*Math.Sqrt(hits/2d)*new Complex(Gaussian(),Gaussian());
                    fft[n-k]=Complex.Conjugate(fft[k]);
                }
                Fourier.Inverse(fft,FourierOptions.Matlab);
                for(var t=0;t<n;t++) values[c][trigger-pre+t]=fft[t].Real*.1/SignalCalibration.StandardGravity;
            }
        }
    }
    public SignalHeader Header {get;}
    public long SampleCount {get;}
    public SignalFooter Footer=>new(SampleCount,Header.StartedUtc.AddSeconds(SampleCount/Header.ActualRateHz),SignalCompletion.Stopped,"");
    public SignalAnalysisOptions Options {get;}
    public Task<double[]> ReadChannelAsync(int channel,long start,int count,CancellationToken token=default)
    {token.ThrowIfCancellationRequested();return Task.FromResult(values[channel].AsSpan((int)start,count).ToArray());}
}
