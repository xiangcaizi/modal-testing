using System.Numerics;

namespace ModalTesting.Numerics.Spectra;

internal static class FourierTransform
{
    // Unnormalised forward DFT with exp(-i*2*pi*k*n/N). Bluestein preserves the
    // original frequency grid for arbitrary N; its padding is only internal.
    public static Complex[] Forward(double[] values, CancellationToken token)
    {
        var n = values.Length;
        if ((n & (n - 1)) == 0)
        {
            var result = values.Select(x => new Complex(x, 0)).ToArray();
            RadixTwo(result, false, token); return result;
        }
        var size = 1; while (size < 2 * n - 1) size <<= 1;
        var a = new Complex[size]; var b = new Complex[size];
        for (var j = 0; j < n; j++)
        {
            var phase = Math.PI * ((long)j * j % (2L * n)) / n;
            var chirp = Complex.FromPolarCoordinates(1, phase);
            a[j] = values[j] * Complex.Conjugate(chirp); b[j] = chirp;
            if (j > 0) b[size - j] = chirp;
        }
        RadixTwo(a, false, token); RadixTwo(b, false, token);
        for (var j = 0; j < size; j++) a[j] *= b[j];
        RadixTwo(a, true, token);
        var output = new Complex[n];
        for (var j = 0; j < n; j++)
            output[j] = a[j] * Complex.FromPolarCoordinates(1, -Math.PI * ((long)j * j % (2L * n)) / n);
        return output;
    }

    private static void RadixTwo(Complex[] data, bool inverse, CancellationToken token)
    {
        var n = data.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (data[i], data[j]) = (data[j], data[i]);
        }
        for (var length = 2; length <= n; length <<= 1)
        {
            token.ThrowIfCancellationRequested();
            var step = Complex.FromPolarCoordinates(1, (inverse ? 2 : -2) * Math.PI / length);
            for (var start = 0; start < n; start += length)
            {
                var rotation = Complex.One;
                for (var j = 0; j < length / 2; j++)
                {
                    var even = data[start + j]; var odd = rotation * data[start + j + length / 2];
                    data[start + j] = even + odd; data[start + j + length / 2] = even - odd;
                    rotation *= step;
                }
            }
        }
        if (inverse) for (var i = 0; i < n; i++) data[i] /= n;
    }
}
