using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Converts the inks of a CMYK image to sRGB through a CMYK profile's four-input table, in place. As LittleCMS does for an
///     8-bit CMYK transform, the whole transform, the profile's stages to the connection space and sRGB after them, is sampled
///     once on a grid of 17 points per ink (<c>_cmsReasonableGridpointsByColorspace</c>), on 16-bit words, and each pixel is
///     read from that grid as LittleCMS reads four inputs (<c>Eval4Inputs</c>): tetrahedrally on M, Y and K at the two grid
///     points around C, then linearly between the two. A pixel the same as the one before it takes its result, as LittleCMS's
///     one-pixel cache does.
/// </summary>
/// <remarks>
///     The grid is 17⁴ nodes of three outputs, about a megabyte, built at each conversion: what LittleCMS builds for a transform,
///     and what makes its colours this engine's. On the machine #984 was measured on, building it took about as long as
///     LittleCMS's own (15 against 16.6 ms).
/// </remarks>
internal static class SrgbCmykConversion
{
    private const int GridPoints = 17;
    private const int StrideK = 3;
    private const int StrideY = GridPoints * StrideK;
    private const int StrideM = GridPoints * StrideY;
    private const int StrideC = GridPoints * StrideM;

    /// <summary>Whether <paramref name="profile" /> converts inks with <paramref name="intent" />: a CMYK profile with a four-input table.</summary>
    public static bool Converts(IccProfile profile, IccRenderingIntent intent) =>
        profile.ColorSpace == "CMYK" && profile.Table(intent) is { Inputs: 4 };

    /// <param name="image">
    ///     8-bit pixels whose four bytes are the inks C, M, Y and K, 0 (none) to 255 (<c>JpegDecoder.DecodeInks</c>), converted in
    ///     place to sRGB, alpha opaque.
    /// </param>
    /// <param name="profile">A CMYK profile <see cref="Converts" /> accepts.</param>
    /// <param name="intent">The intent whose table converts, and its adjustment of the connection space.</param>
    /// <param name="blackPointCompensation">As for <see cref="SrgbConversion.Convert" />.</param>
    public static void Convert(PixelBuffer image, IccProfile profile, IccRenderingIntent intent, bool blackPointCompensation)
    {
        if (image.Format != PixelFormat.Rgba8)
            throw new ArgumentException("Inks are four bytes a pixel.", nameof(image));
        var lut = profile.Table(intent);
        if (lut is not { Inputs: 4 })
            throw new ArgumentException("The profile has no four-input table for the intent.", nameof(profile));

        var link = DeviceLink(lut, IccIntentAdjustment.For(profile, intent, blackPointCompensation));

        // Each 8-bit level's cell on the grid and where in it the level falls: an ink's byte is LittleCMS's word v × 257, which is
        // v × 16 / 255 of the 16 cells.
        Span<int> cell = stackalloc int[256];
        Span<float> fraction = stackalloc float[256];
        for (var v = 0; v < 256; v++)
        {
            var position = v * (GridPoints - 1) / 255f;
            cell[v] = Math.Min((int)position, GridPoints - 2);
            fraction[v] = position - cell[v];
        }

        var (cachedInks, cachedRgb) = (uint.MaxValue, 0u);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var i = 0; i + 3 < row.Length; i += 4)
            {
                var inks = BinaryPrimitives.ReadUInt32LittleEndian(row[i..]);
                if (inks != cachedInks)
                {
                    cachedInks = inks;
                    cachedRgb = Pixel(link, cell, fraction, row[i], row[i + 1], row[i + 2], row[i + 3]);
                }

                BinaryPrimitives.WriteUInt32LittleEndian(row[i..], cachedRgb);
            }
        }
    }

    /// <summary>
    ///     The conversion <see cref="Convert" /> makes, prepared once for colours converted one at a time: the four inks, 0 to
    ///     255 each, to the bytes of an opaque sRGB pixel, little-endian, the same ones a pixel of an image converts to.
    /// </summary>
    public static Func<byte, byte, byte, byte, uint> Converter(IccProfile profile, IccRenderingIntent intent, bool blackPointCompensation)
    {
        var lut = profile.Table(intent);
        if (lut is not { Inputs: 4 })
            throw new ArgumentException("The profile has no four-input table for the intent.", nameof(profile));
        var link = DeviceLink(lut, IccIntentAdjustment.For(profile, intent, blackPointCompensation));
        var cell = new int[256];
        var fraction = new float[256];
        for (var v = 0; v < 256; v++)
        {
            var position = v * (GridPoints - 1) / 255f;
            cell[v] = Math.Min((int)position, GridPoints - 2);
            fraction[v] = position - cell[v];
        }

        return (c, m, y, k) => Pixel(link, cell, fraction, c, m, y, k);
    }

    // The sRGB of one pixel's inks, as the four bytes of an opaque RGBA pixel, little-endian.
    private static uint Pixel(float[] link, ReadOnlySpan<int> cell, ReadOnlySpan<float> fraction, byte c, byte m, byte y, byte k)
    {
        var lower = cell[c] * StrideC + cell[m] * StrideM + cell[y] * StrideY + cell[k] * StrideK;
        var upper = lower + StrideC;
        var fc = fraction[c];

        // The tetrahedron of the (M, Y, K) cube the point falls in, the same at both C slices: its three edges in the order the
        // fractions fall, each as the stride it steps.
        var (fm, fy, fk) = (fraction[m], fraction[y], fraction[k]);
        int s1, s2, s3;
        float f1, f2, f3;
        if (fm >= fy)
        {
            if (fy >= fk)
                (s1, f1, s2, f2, s3, f3) = (StrideM, fm, StrideY, fy, StrideK, fk);
            else if (fm >= fk)
                (s1, f1, s2, f2, s3, f3) = (StrideM, fm, StrideK, fk, StrideY, fy);
            else
                (s1, f1, s2, f2, s3, f3) = (StrideK, fk, StrideM, fm, StrideY, fy);
        }
        else
        {
            if (fk >= fy)
                (s1, f1, s2, f2, s3, f3) = (StrideK, fk, StrideY, fy, StrideM, fm);
            else if (fk >= fm)
                (s1, f1, s2, f2, s3, f3) = (StrideY, fy, StrideK, fk, StrideM, fm);
            else
                (s1, f1, s2, f2, s3, f3) = (StrideY, fy, StrideM, fm, StrideK, fk);
        }

        var (a, b, d) = (s1, s1 + s2, s1 + s2 + s3);
        var rgb = 0xFF000000u;
        for (var o = 0; o < 3; o++)
        {
            var (l0, u0) = (link[lower + o], link[upper + o]);
            var low = l0 + f1 * (link[lower + a + o] - l0) + f2 * (link[lower + b + o] - link[lower + a + o]) + f3 * (link[lower + d + o] - link[lower + b + o]);
            var high = u0 + f1 * (link[upper + a + o] - u0) + f2 * (link[upper + b + o] - link[upper + a + o]) + f3 * (link[upper + d + o] - link[upper + b + o]);
            // The word, then LittleCMS's FROM_16_TO_8: round(word / 257).
            var value = (SrgbLutConversion.Word(low + fc * (high - low)) * 65281u + 8388608u) >> 24;
            rgb |= value << (8 * o);
        }

        return rgb;
    }

    // The encoded sRGB at every node of the grid, on 16-bit words as LittleCMS samples it: each node's inks a word, the
    // profile's stages rounded where LittleCMS rounds them, the result a word. C slowest, K fastest.
    private static float[] DeviceLink(IccLut lut, PcsAdjustment adjustment)
    {
        var values = new float[GridPoints * StrideC];
        var nodes = new float[GridPoints];
        for (var i = 0; i < GridPoints; i++)
            nodes[i] = MathF.Floor(i * 65535f / (GridPoints - 1) + 0.5f) / 65535f;
        Span<double> xyz = stackalloc double[3];
        Span<float> rgb = stackalloc float[3];
        var at = 0;
        for (var c = 0; c < GridPoints; c++)
        {
            for (var m = 0; m < GridPoints; m++)
            {
                for (var y = 0; y < GridPoints; y++)
                {
                    for (var k = 0; k < GridPoints; k++)
                    {
                        lut.Evaluate(nodes[c], nodes[m], nodes[y], nodes[k], xyz, onWords: true);
                        adjustment.Apply(xyz);
                        SrgbLutConversion.ToSrgb(xyz, rgb);
                        for (var o = 0; o < 3; o++)
                            values[at + o] = SrgbLutConversion.Word(rgb[o]) / 65535f;
                        at += 3;
                    }
                }
            }
        }

        return values;
    }
}
