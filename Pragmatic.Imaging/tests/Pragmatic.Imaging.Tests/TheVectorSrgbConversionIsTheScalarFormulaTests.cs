using System.Runtime.Intrinsics;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The 8-bit matrix conversion runs in vector lanes (#1053); what it must give is the scalar formula it replaced, byte for byte,
///     for every one of the 16.7 million colours. The tables here are not a real profile's: a matrix with negative terms and
///     terms above one pushes colours outside the range on both sides, so the clamp is exercised as hard as it can be.
/// </summary>
public class TheVectorSrgbConversionIsTheScalarFormulaTests
{
    private const int Steps = 65536;

    // Both strides a conversion is called with: RGBA rows, and the three-byte pixels of the sRGB test.
    [Theory]
    [InlineData(false, 4)]
    [InlineData(true, 4)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void Every_colour_converts_to_the_bytes_of_the_scalar_formula(bool shifted, int channels)
    {
        var input = Curves(seed: 7);
        float[] m = [1.39f, -0.38f, -0.01f, -0.09f, 1.10f, -0.01f, 0.02f, -0.11f, 1.09f];
        var output = Output();
        var offset = shifted ? new[] { 0.013f, -0.004f, 0.021f } : [0f, 0f, 0f];
        var transform = shifted
            ? SrgbMatrixTransform8.Create(Tables(), input, m, new Shift(offset[0], offset[1], offset[2]), output)
            : SrgbMatrixTransform8.Create(Tables(), input, m, default(NoShift), output);

        var row = new byte[256 * 256 * channels];
        var expected = new byte[3];
        var mismatches = 0;
        for (var r = 0; r < 256; r++)
        {
            for (var g = 0; g < 256; g++)
            {
                for (var b = 0; b < 256; b++)
                {
                    var i = (g * 256 + b) * channels;
                    row[i] = (byte)r;
                    row[i + 1] = (byte)g;
                    row[i + 2] = (byte)b;
                    if (channels == 4)
                        row[i + 3] = 0x5A;
                }
            }

            transform.Apply(row, channels);
            for (var g = 0; g < 256; g++)
            {
                for (var b = 0; b < 256; b++)
                {
                    Scalar(r, g, b, input, m, offset, shifted, output, expected);
                    var i = (g * 256 + b) * channels;
                    if (row[i] != expected[0] || row[i + 1] != expected[1] || row[i + 2] != expected[2] || (channels == 4 && row[i + 3] != 0x5A))
                        mismatches++;
                }
            }
        }

        mismatches.Should().Be(0);
    }

    [Fact]
    public void A_curve_value_that_is_not_a_number_reads_the_first_entry_as_the_scalar_cast_did()
    {
        var input = Curves(seed: 3);
        input[1][200] = float.NaN;
        float[] m = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];
        var output = Output();
        var transform = SrgbMatrixTransform8.Create(Tables(), input, m, default(NoShift), output);

        byte[] pixel = [10, 200, 30];
        transform.Apply(pixel, 3);

        var expected = new byte[3];
        Scalar(10, 200, 30, input, m, [0f, 0f, 0f], shifted: false, output, expected);
        pixel.Should().Equal(expected);
        pixel[1].Should().Be(output[0]);
    }

    // The 8-bit loop as it was before the vector lanes, kept here as the reference.
    private static void Scalar(int r8, int g8, int b8, float[][] input, float[] m, float[] offset, bool shifted, byte[] output, byte[] into)
    {
        var (r, g, b) = (input[0][r8], input[1][g8], input[2][b8]);
        var red = m[0] * r + m[1] * g + m[2] * b;
        var green = m[3] * r + m[4] * g + m[5] * b;
        var blue = m[6] * r + m[7] * g + m[8] * b;
        if (shifted)
        {
            red += offset[0];
            green += offset[1];
            blue += offset[2];
        }

        into[0] = output[Index(red)];
        into[1] = output[Index(green)];
        into[2] = output[Index(blue)];
    }

    private static Vector128<float>[] Tables() => new Vector128<float>[SrgbMatrixTransform8.TableLength];

    private static int Index(float linear) => (int)(Math.Clamp(linear, 0f, 1f) * (Steps - 1) + 0.5f);

    // Three increasing curves of different shapes, with a little noise so no two levels share a product by accident.
    private static float[][] Curves(int seed)
    {
        var random = new Random(seed);
        var tables = new float[3][];
        double[] gammas = [2.2, 1.8, 2.6];
        for (var c = 0; c < 3; c++)
        {
            tables[c] = new float[256];
            for (var v = 0; v < 256; v++)
                tables[c][v] = (float)(Math.Pow(v / 255.0, gammas[c]) * 1.05 + random.NextDouble() * 1e-4);
        }

        return tables;
    }

    private static byte[] Output()
    {
        var table = new byte[Steps];
        for (var i = 0; i < Steps; i++)
            table[i] = (byte)Math.Round(Math.Pow(i / (Steps - 1.0), 1 / 2.4) * 255, MidpointRounding.AwayFromZero);
        return table;
    }
}
