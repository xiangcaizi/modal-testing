using System.Globalization;
using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

/// <summary>Known common-reference modal expansion, independent of either fitting implementation.</summary>
internal static class MultiPointFixture
{
    public static readonly double[] FirstShape = [.35, .7, 1, .75, .4];
    public static readonly double[] SecondShape = [.8, 1, .2, -1, -.9];
    public static double Sign(int point) => point == 2 ? -1 : 1;
    public static double Compliance(int point, int mode) => Sign(point) * (mode == 0 ? FirstShape[point] : SecondShape[point] * .8)
        / ((mode == 0 ? 1.7 : 2.2) * Math.Pow(2 * Math.PI * (mode == 0 ? 120 : 175), 2));
    public static MeasurementDefinition Definition(int point, Guid id) => new(id, $"P{point + 1} 响应",
        new($"P{point + 1}", point == 2 ? MeasurementDirection.NegativeZ : MeasurementDirection.PositiveZ, (point + 1) / 5d, 0, 0),
        new("F1", MeasurementDirection.PositiveZ, 0, 0, 0));
    public static async Task<string> WriteAsync(string directory, int point)
    {
        var path = Path.Combine(directory, $"point-{point + 1}.frf");
        var lines = Enumerable.Range(0, 481).Select(i =>
        {
            var f = 90 + i * .25; var w = 2 * Math.PI * f; var response = Complex.Zero;
            foreach (var (frequency, damping, mass, product) in new[] { (120d, .02, 1.7, FirstShape[point]), (175d, .025, 2.2, SecondShape[point] * .8) })
            {
                var wn = 2 * Math.PI * frequency;
                response += Sign(point) * product / new Complex(mass * (wn * wn - w * w), 2 * mass * damping * wn * w);
            }
            return string.Create(CultureInfo.InvariantCulture, $"{f:G17} {response.Real:G17} {response.Imaginary:G17}")
                + (i == 0 ? " Freq Hz Real m/N Imag m/N" : "");
        });
        await File.WriteAllLinesAsync(path, lines); return path;
    }
}
