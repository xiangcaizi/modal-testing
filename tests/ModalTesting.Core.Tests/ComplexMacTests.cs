using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.Core.Tests;

public class ComplexMacTests
{
    [Fact]
    public void UsesHermitianCorrelationAndIgnoresCommonScaleAndPhase()
    {
        Complex[] vector=[new(1,2),new(3,-1),new(-2,1)];var factor=Complex.FromPolarCoordinates(1e200,.7);
        Assert.InRange(SharedModalConsistency.ComplexMac(vector,vector.Select(v=>factor*v).ToArray())!.Value,1-1e-14,1);
        Assert.InRange(SharedModalConsistency.ComplexMac([Complex.One,Complex.ImaginaryOne],[Complex.One,-Complex.ImaginaryOne])!.Value,0,1e-14);
        Assert.Null(SharedModalConsistency.ComplexMac([Complex.Zero,Complex.Zero],vector.Take(2).ToArray()));
        Assert.Null(SharedModalConsistency.ComplexMac([new(double.NaN,0),Complex.One],[Complex.One,Complex.One]));
        Assert.Throws<ArgumentException>(()=>SharedModalConsistency.ComplexMac([Complex.One],[Complex.One]));
    }
    [Theory]
    [InlineData(.7,.1)] [InlineData(1.1,.1)] [InlineData(.95,0)] [InlineData(double.NaN,.1)]
    public void InvalidThresholdsAreRejected(double mac,double error)=>Assert.Throws<ArgumentException>(()=>new SharedConsistencyOptions(mac,error).Validate());
}
