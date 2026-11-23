using System.Numerics;
using MathNet.Numerics.IntegralTransforms;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

/// <summary>Controlled diagnostic fixture: fixed per-block noise, configurable segment length. Baseline reproduces the frozen 2048/64 record.</summary>
public sealed class ControlledTimeTransferFixture : ISignalReader
{
    private readonly int BlockSize;
    private readonly double[][] values;
    public ControlledTimeTransferFixture(double noise,int seed,bool onlyNoise=false,bool coherentInterference=false,bool sharedNoise=false,int averages=64,Func<int,double,Complex>? response=null,Func<double,double>? noiseShape=null,int blockSize=2048)
    {
        if (blockSize is not (2048 or 4096) || averages is < 1 or > 256) throw new ArgumentException("Invalid controlled record size.");
        BlockSize=blockSize;
        Header=SignalTransferFixture.Header();SampleCount=(long)BlockSize*averages;
        Footer=new(SampleCount,Header.StartedUtc.AddSeconds(SampleCount/Header.ActualRateHz),SignalCompletion.Stopped,"");
        Options=SignalTransferFixture.Options(Header,SampleCount) with {SegmentLength=BlockSize};
        values=Enumerable.Range(0,3).Select(_=>new double[(int)SampleCount]).ToArray();
        var random=new Random(seed);
        double Gaussian()=>Math.Sqrt(-2*Math.Log(1-random.NextDouble()))*Math.Cos(2*Math.PI*random.NextDouble());
        Complex RandomComplex()=>new Complex(Gaussian(),Gaussian())/Math.Sqrt(2);
        var forceAmplitude=Math.Sqrt(BlockSize)*.15;
        for(var block=0;block<averages;block++)
        {
            var fft=Enumerable.Range(0,3).Select(_=>new Complex[BlockSize]).ToArray();
            for(var k=1;k<BlockSize/2;k++)
            {
                var f=k*Header.ActualRateHz/BlockSize;var omega2=Math.Pow(2*Math.PI*f,2);
                var force=RandomComplex()*forceAmplitude;fft[2][k]=force;
                var commonNoise=RandomComplex();
                for(var c=0;c<2;c++)
                {
                    var receptance=onlyNoise ? Complex.Zero : response is null ? NoisySharedFixture.Truth(c,f) : response(c,f);
                    if(coherentInterference)receptance+=1e-7*(c==0 ? 1 : .6)/new Complex(1-Math.Pow(f/180,2),2*.01*f/180);
                    // Fixed per-block output/input noise ratio referenced to 64 averages. More blocks must NOT raise source noise.
                    var std=1e-6*noise*Math.Sqrt(64)*(noiseShape?.Invoke(f) ?? (c==0 && f is >=130 and <=165 ? 20 : 1));
                    fft[c][k]=-omega2*receptance*force+omega2*std*forceAmplitude*(sharedNoise ? commonNoise : RandomComplex());
                }
                for(var c=0;c<3;c++)fft[c][BlockSize-k]=Complex.Conjugate(fft[c][k]);
            }
            for(var c=0;c<3;c++)
            {
                Fourier.Inverse(fft[c],FourierOptions.Matlab);
                var voltsPerSi=c==2 ? .02 : .1/SignalCalibration.StandardGravity;
                for(var t=0;t<BlockSize;t++)values[c][block*BlockSize+t]=fft[c][t].Real*voltsPerSi;
            }
        }
    }
    public SignalHeader Header {get;}
    public long SampleCount {get;}
    public SignalFooter Footer {get;}
    public SignalAnalysisOptions Options {get;}
    public Task<double[]> ReadChannelAsync(int channel,long start,int count,CancellationToken token=default)
    {token.ThrowIfCancellationRequested();return Task.FromResult(values[channel].AsSpan((int)start,count).ToArray());}
}
