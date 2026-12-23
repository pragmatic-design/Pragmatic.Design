using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     Turns a decoded 8-bit AV1 picture into RGBA as libavif's built-in conversion does, the one avifdec uses without
///     libyuv (libavif v1.4.2, <c>src/reformat.c</c>): each sample through a table to a float, the matrix in float, a
///     subsampled chroma plane upsampled bilinearly (9/16, 3/16, 3/16, 1/16 from the four nearest samples), and each
///     channel clamped to [0, 1] and rounded with <c>0.5 + v * 255</c>. The order of the float operations is libavif's, so
///     the bytes are. Alpha is left opaque: <see cref="AvifDecoder" /> fills it from the alpha item.
/// </summary>
internal static class AvifYuvToRgb
{
    private const int Identity = 0, YCgCo = 8;

    /// <summary>
    ///     RGBA of <paramref name="picture" />, with the matrix and range an <c>nclx</c> property gives, else the ones the
    ///     sequence header gives, as libavif takes them.
    /// </summary>
    public static PixelBuffer Convert(Av1Frame picture, Av1SequenceHeader sequence, AvifColour colour)
    {
        var matrix = colour.HasCodePoints ? colour.Matrix : sequence.MatrixCoefficients;
        var fullRange = colour.HasCodePoints ? colour.FullRange : sequence.ColorRange;
        var monochrome = picture.Planes == 1;
        var ssx = monochrome ? 0 : sequence.SubsamplingX;
        var ssy = monochrome ? 0 : sequence.SubsamplingY;
        Refuse(matrix, fullRange, monochrome || (ssx == 0 && ssy == 0));

        var (kr, kg, kb) = Coefficients(matrix);
        var tableY = new float[256];
        var tableUv = new float[256];
        // libavif's avifGetYUVColorSpaceInfo and avifCreateYUVToRGBLookUpTables, at 8 bits.
        var biasY = fullRange ? 0f : 16f;
        var rangeY = fullRange ? 255f : 219f;
        var rangeUv = fullRange ? 255f : 224f;
        for (var cp = 0; cp < 256; cp++)
        {
            tableY[cp] = (cp - biasY) / rangeY;
            tableUv[cp] = matrix == Identity ? tableY[cp] : (cp - 128f) / rangeUv;
        }

        var width = picture.Width[0];
        var height = picture.Height[0];
        var output = new PixelBuffer(width, height);
        var converter = new Converter(picture, tableY, tableUv, matrix, kr, kg, kb, ssx, ssy, width, height);
        for (var j = 0; j < height; j++)
            converter.Row(j, output.Row(j));
        return output;
    }

    // avifGetYUVColorSpaceInfo's refusals, and the matrices this port leaves out: chromaticity-derived (12), which
    // libavif computes from the primaries, and YCgCo-Re and -Ro (16, 17), which need a depth the 8-bit decoder never has.
    private static void Refuse(int matrix, bool fullRange, bool fullChroma)
    {
        if (matrix is 3 or 10 or 11 or 13 or 14 or >= 18)
            throw new ImageDecodeException($"AVIF: matrix coefficients {matrix} cannot be converted to RGB.");
        if (matrix is 12 or 15 or 16 or 17)
            throw new ImageDecodeException($"AVIF: matrix coefficients {matrix} are not supported yet.");
        if (matrix == YCgCo && !fullRange)
            throw new ImageDecodeException("AVIF: YCgCo in limited range cannot be converted to RGB.");
        if (matrix == Identity && !fullChroma)
            throw new ImageDecodeException("AVIF: the identity matrix needs chroma that is not subsampled.");
    }

    // libavif's avifCalcYUVCoefficients: BT.601 unless the table names the matrix. Identity and YCgCo do not use them.
    private static (float Kr, float Kg, float Kb) Coefficients(int matrix)
    {
        var (kr, kb) = matrix switch
        {
            Identity or YCgCo => (0f, 0f),
            1 => (0.2126f, 0.0722f),
            4 => (0.30f, 0.11f),
            7 => (0.212f, 0.087f),
            9 => (0.2627f, 0.0593f),
            // BT.470BG (5), BT.601 (6), unspecified (2) and every other code point.
            _ => (0.299f, 0.114f),
        };
        return matrix is Identity or YCgCo ? (0f, 0f, 0f) : (kr, 1.0f - kr - kb, kb);
    }

    private readonly struct Converter(
        Av1Frame picture, float[] tableY, float[] tableUv, int matrix, float kr, float kg, float kb, int ssx, int ssy,
        int width, int height)
    {
        public void Row(int j, Span<byte> rgba)
        {
            var luma = picture.Samples[0].AsSpan(j * picture.Stride[0], width);
            if (picture.Planes == 1)
            {
                for (var i = 0; i < width; i++)
                {
                    var y = Clamp(tableY[luma[i]]);
                    Store(rgba, i, y, y, y);
                }

                return;
            }

            var uvJ = j >> ssy;
            var stride = picture.Stride[1];
            var u = picture.Samples[1];
            var v = picture.Samples[2];
            var row = uvJ * stride;
            // The row of the second-nearest chroma samples: none at the top, at an odd last row, or when only the columns are
            // subsampled.
            var adjacentRow = ssy == 0 || j == 0 || (j == height - 1 && (j & 1) != 0) ? 0 : (j & 1) != 0 ? stride : -stride;
            for (var i = 0; i < width; i++)
            {
                var uvI = row + (i >> ssx);
                float cb, cr;
                if (ssx == 0 && ssy == 0)
                {
                    cb = tableUv[u[uvI]];
                    cr = tableUv[v[uvI]];
                }
                else
                {
                    var adjacentCol = i == 0 || (i == width - 1 && (i & 1) != 0) ? 0 : (i & 1) != 0 ? 1 : -1;
                    cb = Bilinear(u, uvI, adjacentCol, adjacentRow);
                    cr = Bilinear(v, uvI, adjacentCol, adjacentRow);
                }

                var y = tableY[luma[i]];
                float r, g, b;
                if (matrix == Identity)
                {
                    g = y;
                    b = cb;
                    r = cr;
                }
                else if (matrix == YCgCo)
                {
                    var t = y - cb;
                    g = y + cb;
                    b = t - cr;
                    r = t + cr;
                }
                else
                {
                    r = y + 2 * (1 - kr) * cr;
                    b = y + 2 * (1 - kb) * cb;
                    g = y - 2 * (kr * (1 - kr) * cr + kb * (1 - kb) * cb) / kg;
                }

                Store(rgba, i, Clamp(r), Clamp(g), Clamp(b));
            }
        }

        private float Bilinear(byte[] plane, int at, int adjacentCol, int adjacentRow) =>
            tableUv[plane[at]] * (9.0f / 16.0f) + tableUv[plane[at + adjacentCol]] * (3.0f / 16.0f)
            + tableUv[plane[at + adjacentRow]] * (3.0f / 16.0f) + tableUv[plane[at + adjacentCol + adjacentRow]] * (1.0f / 16.0f);

        private static float Clamp(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        private static void Store(Span<byte> rgba, int i, float r, float g, float b)
        {
            rgba[i * 4] = (byte)(0.5f + r * 255f);
            rgba[i * 4 + 1] = (byte)(0.5f + g * 255f);
            rgba[i * 4 + 2] = (byte)(0.5f + b * 255f);
            rgba[i * 4 + 3] = 255;
        }
    }
}
