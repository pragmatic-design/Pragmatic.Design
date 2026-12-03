using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Paints a <see cref="Paint" /> through a row of coverage with a blend mode: the paint's alpha, times the coverage,
///     times the opacity, is how much of the blend shows. The arithmetic is <see cref="ImageComposition" />'s, the W3C
///     Compositing and Blending specification's on straight colour scaled to 0..1, so every format takes it: a grey image the
///     result's BT.601 luma, one without alpha stays opaque. Through a <see cref="ClipMask" />, the coverage is multiplied
///     by the mask's.
/// </summary>
internal readonly struct PaintSink(PixelBuffer image, Paint paint, BlendMode mode, float opacity, ClipMask? clip, float[] below, float[] above)
    : ICoverageSink
{
    // Coverage this close to 1 is full: what shows of the pixel underneath moves a channel by at most 255/4096, a sixteenth
    // of a step, so an opaque colour rounds to its own bytes. Inside a shape the running sum of a row lands a rounding
    // below 1 as often as on it, and without this those pixels would each take the blend.
    private const float Full = 1f - 1f / 4096;

    // Worked out once for the sink rather than for each row: text paints a few short rows for every glyph.
    private readonly bool _normalRgba8 = image.Format == PixelFormat.Rgba8 && mode == BlendMode.Normal;
    private readonly IGradient? _gradient = paint as IGradient;
    private readonly GradientRamp? _ramp = paint is IGradient gradient ? GradientRamp.Rent(gradient.Stops, gradient.Spread) : null;
    private readonly SolidPaint? _solid = paint as SolidPaint;
    private readonly Vector4 _solidColour = paint is SolidPaint { Colour: var c } ? new Vector4(c.R, c.G, c.B, c.A) / 255f : default;
    private readonly uint _solidWord = paint is SolidPaint { Colour: var w } ? MemoryMarshal.Read<uint>([w.R, w.G, w.B, w.A]) : 0;

    /// <summary>Gives back what the sink took for the draw; called once, by whoever made it, when the draw is over.</summary>
    public void Release() => _ramp?.Return();

    public void Row(int y, int left, ReadOnlySpan<float> coverage)
    {
        if (_normalRgba8)
        {
            NormalRgba8(y, left, coverage);
            return;
        }

        var mask = clip is null ? default : clip.Row(y).Slice(left, coverage.Length);
        var format = image.Format;
        var bytes = image.BytesPerPixel;
        var pixels = image.Row(y).Slice(left * bytes, coverage.Length * bytes);
        var floats = below.AsSpan(0, coverage.Length * 4);
        var colours = above.AsSpan(0, coverage.Length * 4);
        PixelRows.Widen(format, pixels, floats);
        Shade(y, left, colours);

        var scale = PixelRows.Scale(format);
        var unit = 1f / scale;
        var gray = format.IsGray();
        for (var x = 0; x < coverage.Length; x++)
        {
            var i = x * 4;
            var sa = coverage[x] * colours[i + 3] * opacity;
            if (clip is not null)
                sa *= mask[x] / 255f;
            if (!(sa > 0f))
                continue;

            var ba = floats[i + 3] * unit;
            var outAlpha = sa + ba - sa * ba;
            var toScale = scale / outAlpha;
            for (var c = 0; c < 3; c++)
            {
                var cs = colours[i + c];
                var cb = floats[i + c] * unit;
                var mixed = mode == BlendMode.Normal ? cs : (1f - ba) * cs + ba * ImageComposition.Blend(mode, cb, cs);
                floats[i + c] = (sa * mixed + (1f - sa) * ba * cb) * toScale;
            }

            floats[i + 3] = outAlpha * scale;
            if (gray)
                floats[i] = 0.299f * floats[i] + 0.587f * floats[i + 1] + 0.114f * floats[i + 2];
        }

        PixelRows.Narrow(format, floats, pixels);
    }

    /// <summary>
    ///     A glyph's coverage, 0 to 255 a pixel, <paramref name="width" /> by <paramref name="height" /> pixels from
    ///     (<paramref name="left" />, <paramref name="top" />), its rows <paramref name="stride" /> bytes apart in
    ///     <paramref name="coverage" />, painted as <see cref="Row" /> paints the same coverage over 255, when the paint is a
    ///     solid colour put on 8-bit RGBA by source-over; false, painting nothing, otherwise.
    /// </summary>
    /// <remarks>
    ///     Text paints a few short rows for every glyph, mostly edge pixels: the whole glyph in one call, read from the bytes,
    ///     without the run search that pays off on the long rows of a shape. Over an opaque pixel the blend is
    ///     <see cref="Over" />'s, written out in the loop.
    /// </remarks>
    public bool MaskBlock(int left, int top, int width, int height, ReadOnlySpan<byte> coverage, int stride)
    {
        if (!_normalRgba8 || _solid is null)
            return false;

        var clipped = clip is not null;
        var opaque = _solid.Colour.A == 255 && opacity >= 1f;
        var full = _solidColour.W * opacity;
        var colour = _solidColour * 255f;
        var target = Vector128.Create(colour.X, colour.Y, colour.Z, 255f);
        var half = Vector128.Create(0.5f);
        var all = image.Pixels;
        var imageStride = image.Stride;
        for (var y = 0; y < height; y++)
        {
            var row = coverage.Slice(y * stride, width);
            var pixels = all.Slice((top + y) * imageStride + left * 4, width * 4);
            var mask = clipped ? clip!.Row(top + y).Slice(left, width) : default;
            for (var x = 0; x < row.Length; x++)
            {
                var covered = row[x];
                if (covered == 0)
                    continue;
                var i = x * 4;
                if (covered == 255 && opaque && (!clipped || mask[x] == 255))
                {
                    MemoryMarshal.Write(pixels[i..], _solidWord);
                    continue;
                }

                var sa = covered / 255f * full;
                if (clipped)
                    sa *= mask[x] / 255f;
                if (!(sa > 0f))
                    continue;
                if (pixels[i + 3] == 255)
                {
                    // The four channels in one vector: alpha mixes 255 with 255 and stays 255, and every channel stays
                    // within 0..255, so truncating it plus a half rounds as To8 does.
                    var under = Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(
                        Vector128.CreateScalar(MemoryMarshal.Read<uint>(pixels[i..])).AsByte())).AsInt32());
                    var mixed = Vector128.ConvertToInt32(under + (target - under) * sa + half).AsUInt32();
                    var narrowed = Vector128.Narrow(mixed, mixed);
                    MemoryMarshal.Write(pixels[i..], Vector128.Narrow(narrowed, narrowed).AsUInt32().ToScalar());
                }
                else
                {
                    Over(pixels.Slice(i, 4), _solidColour, sa);
                }
            }
        }

        return true;
    }

    // Source-over on 8-bit RGBA, the common case, on the bytes themselves: the general path's arithmetic, in the same
    // order, a pixel at a time in a Vector4, without widening the row to floats and narrowing it back. A pixel an opaque
    // solid colour covers fully takes the colour's bytes, which is what the general path rounds to there. A solid paint and
    // a shaded one go through methods of their own, so a run of draws with one does not leave the other's loop compiled
    // as code that never runs.
    private void NormalRgba8(int y, int left, ReadOnlySpan<float> coverage)
    {
        if (_solid is not null)
            SolidRgba8(y, left, coverage);
        else
            ShadedRgba8(y, left, coverage);
    }

    private void SolidRgba8(int y, int left, ReadOnlySpan<float> coverage)
    {
        var mask = clip is null ? default : clip.Row(y).Slice(left, coverage.Length);
        var pixels = image.Row(y).Slice(left * 4, coverage.Length * 4);
        var words = MemoryMarshal.Cast<byte, uint>(pixels);
        var solidColour = _solidColour;
        var word = _solidWord;
        // A run the path covers fully, and the clip lets through fully, shows the colour by the same amount at every pixel:
        // an opaque colour with nothing to scale it is the colour's bytes, written at once; any other is blended a vector of
        // pixels at a time.
        var opaque = _solid!.Colour.A == 255 && opacity >= 1f;
        var full = solidColour.W * opacity;
        var clipped = clip is not null;
        var x = 0;
        while (x < coverage.Length)
        {
            var sa = coverage[x];
            if (sa >= Full && (!clipped || mask[x] == 255))
            {
                var end = clipped ? x + 1 : FullFrom(coverage, x + 1);
                while (end < coverage.Length && coverage[end] >= Full && (!clipped || mask[end] == 255))
                    end++;
                if (opaque)
                    words[x..end].Fill(word);
                else
                    OverRun(pixels[(x * 4)..(end * 4)], solidColour, full);
                x = end;
                continue;
            }

            sa *= full;
            if (clipped)
                sa *= mask[x] / 255f;
            if (sa > 0f)
                Over(pixels.Slice(x * 4, 4), solidColour, sa);
            x++;
        }
    }

    private void ShadedRgba8(int y, int left, ReadOnlySpan<float> coverage)
    {
        var mask = clip is null ? default : clip.Row(y).Slice(left, coverage.Length);
        var pixels = image.Row(y).Slice(left * 4, coverage.Length * 4);
        var colours = above.AsSpan(0, coverage.Length * 4);
        Shade(y, left, colours);
        var shaded = MemoryMarshal.Cast<float, Vector4>(colours);
        var replaces = clip is null && opacity >= 1f;
        for (var x = 0; x < coverage.Length; x++)
        {
            var i = x * 4;
            var cs = shaded[x];
            if (replaces && cs.W >= 1f && coverage[x] >= Full)
            {
                // Opaque colours covering their pixels fully: the colours themselves, as Over rounds them there, a run at a
                // time.
                var end = x + 1;
                while (end < coverage.Length && coverage[end] >= Full && shaded[end].W >= 1f)
                    end++;
                Replace(colours[i..(end * 4)], pixels[i..(end * 4)]);
                x = end - 1;
                continue;
            }

            var sa = coverage[x] * cs.W * opacity;
            if (clip is not null)
                sa *= mask[x] / 255f;
            if (sa > 0f)
                Over(pixels.Slice(i, 4), cs, sa);
        }
    }

    // The paint's colours for a row: a gradient's from the ramp the sink read its stops into, once for the draw.
    private void Shade(int y, int left, Span<float> colours)
    {
        if (_ramp is null)
        {
            paint.Shade(y, left, colours);
            return;
        }

        _gradient!.Positions(y, left, colours[..(colours.Length / 4)]);
        _ramp.Colour(colours);
    }

    // Where a run of full coverage that reaches from stops, or a vector of pixels short of it: the scalar loop after the
    // call finds the pixel within that vector.
    private static int FullFrom(ReadOnlySpan<float> coverage, int from)
    {
        var x = from;
        if (Vector.IsHardwareAccelerated)
        {
            var full = new Vector<float>(Full);
            while (x + Vector<float>.Count <= coverage.Length && Vector.GreaterThanOrEqualAll(new Vector<float>(coverage[x..]), full))
                x += Vector<float>.Count;
        }

        return x;
    }

    // A run of pixels, each the colour over what is there by the same sa. Over opaque pixels, Over's mix toward the colour,
    // a vector of channels at a time: the colour repeats every four lanes, with an alpha of 255 that leaves the alpha at
    // 255. The mix stays within 0..255, so truncating it plus a half rounds as To8 does.
    private static void OverRun(Span<byte> run, Vector4 cs, float sa)
    {
        var i = 0;
        var lanes = Vector<float>.Count;
        if (OpaqueRunAvx2.IsSupported && run.Length >= 32 && PixelRows.IsOpaqueRow(PixelFormat.Rgba8, run))
        {
            i = OpaqueRunAvx2.Mix(run, cs * 255f, sa);
        }
        else if (Vector.IsHardwareAccelerated && lanes % 4 == 0 && run.Length >= Vector<byte>.Count && PixelRows.IsOpaqueRow(PixelFormat.Rgba8, run))
        {
            Span<float> pattern = stackalloc float[lanes];
            for (var k = 0; k < lanes; k += 4)
                (pattern[k], pattern[k + 1], pattern[k + 2], pattern[k + 3]) = (cs.X * 255f, cs.Y * 255f, cs.Z * 255f, 255f);
            var colour = new Vector<float>(pattern);
            var amount = new Vector<float>(sa);
            var half = new Vector<float>(0.5f);
            var bytes = Vector<byte>.Count;
            for (; i + bytes <= run.Length; i += bytes)
            {
                var source = new Vector<byte>(run[i..]);
                Vector.Widen(source, out var low16, out var high16);
                Vector.Widen(low16, out var a, out var b);
                Vector.Widen(high16, out var c, out var d);
                var ma = Mix(Vector.ConvertToSingle(Vector.AsVectorInt32(a)), colour, amount, half);
                var mb = Mix(Vector.ConvertToSingle(Vector.AsVectorInt32(b)), colour, amount, half);
                var mc = Mix(Vector.ConvertToSingle(Vector.AsVectorInt32(c)), colour, amount, half);
                var md = Mix(Vector.ConvertToSingle(Vector.AsVectorInt32(d)), colour, amount, half);
                Vector.AsVectorByte(Vector.Narrow(Vector.Narrow(ma, mb), Vector.Narrow(mc, md))).CopyTo(run[i..]);
            }
        }

        for (; i < run.Length; i += 4)
            Over(run.Slice(i, 4), cs, sa);
    }

    // Colours 0 to 1 written as the bytes To8 rounds them to, a vector of channels at a time: the colours are within 0..1,
    // so truncating a channel times 255 plus a half rounds as To8 does.
    private static void Replace(ReadOnlySpan<float> colours, Span<byte> pixels)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated && pixels.Length >= Vector<byte>.Count)
        {
            var lanes = Vector<float>.Count;
            var scale = new Vector<float>(255f);
            var half = new Vector<float>(0.5f);
            for (; i + Vector<byte>.Count <= pixels.Length; i += Vector<byte>.Count)
            {
                var a = Vector.ConvertToInt32(new Vector<float>(colours[i..]) * scale + half);
                var b = Vector.ConvertToInt32(new Vector<float>(colours[(i + lanes)..]) * scale + half);
                var c = Vector.ConvertToInt32(new Vector<float>(colours[(i + 2 * lanes)..]) * scale + half);
                var d = Vector.ConvertToInt32(new Vector<float>(colours[(i + 3 * lanes)..]) * scale + half);
                Vector.AsVectorByte(Vector.Narrow(Vector.Narrow(a, b), Vector.Narrow(c, d))).CopyTo(pixels[i..]);
            }
        }

        for (; i < pixels.Length; i++)
            pixels[i] = PixelRows.To8(colours[i] * 255f);
    }

    private static Vector<int> Mix(Vector<float> under, Vector<float> colour, Vector<float> amount, Vector<float> half) =>
        Vector.ConvertToInt32(under + (colour - under) * amount + half);

    // One pixel: the colour over what is there, showing by sa.
    private static void Over(Span<byte> pixel, Vector4 cs, float sa)
    {
        const float unit = 1f / 255f;
        if (pixel[3] == 255)
        {
            // Over an opaque pixel the result is opaque, and each colour moves toward the paint by sa: the general
            // formula with its alpha of 1, without the division by it.
            var under = new Vector4(pixel[0], pixel[1], pixel[2], 255f);
            var mixed = under + (cs * 255f - under) * sa;
            pixel[0] = PixelRows.To8(mixed.X);
            pixel[1] = PixelRows.To8(mixed.Y);
            pixel[2] = PixelRows.To8(mixed.Z);
            return;
        }

        var cb = new Vector4(pixel[0], pixel[1], pixel[2], pixel[3]) * unit;
        var ba = cb.W;
        var outAlpha = sa + ba - sa * ba;
        var result = (sa * cs + (1f - sa) * ba * cb) * (255f / outAlpha);
        pixel[0] = PixelRows.To8(result.X);
        pixel[1] = PixelRows.To8(result.Y);
        pixel[2] = PixelRows.To8(result.Z);
        pixel[3] = PixelRows.To8(outAlpha * 255f);
    }
}
