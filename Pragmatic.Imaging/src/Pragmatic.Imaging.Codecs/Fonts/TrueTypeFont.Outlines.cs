using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

// A TrueType glyph's outline as a path: the glyf record's contours of on- and off-curve points, quadratic Béziers with a
// point implied midway between two off-curve ones, as the OpenType specification's glyf table describes; a composite
// glyph as its components, each through its own offset and transform.
internal sealed partial class TrueTypeFont
{
    // Deeper than any font nests its composites; a cycle of composites stops here instead of recursing for ever.
    private const int MostComponentDepth = 8;

    private const byte OnCurve = 0x01;
    private const byte XShort = 0x02;
    private const byte YShort = 0x04;
    private const byte Repeat = 0x08;
    private const byte XSameOrPositive = 0x10;
    private const byte YSameOrPositive = 0x20;

    private const ushort ArgumentsAreWords = 0x0001;
    private const ushort ArgumentsAreOffsets = 0x0002;
    private const ushort HasScale = 0x0008;
    private const ushort MoreComponents = 0x0020;
    private const ushort HasXAndYScale = 0x0040;
    private const ushort HasTwoByTwo = 0x0080;
    private const ushort ScaledComponentOffset = 0x0800;

    /// <summary>
    ///     Add the outline of <paramref name="glyph" /> to <paramref name="path" />, each point in font units (y up) mapped
    ///     through <paramref name="transform" />, from the <c>glyf</c> table or the <c>CFF </c> program, whichever the font has.
    /// </summary>
    /// <exception cref="FontFormatException">Thrown when the glyph's outline cannot be read.</exception>
    public void AppendOutline(ushort glyph, VectorPath path, Matrix3x2 transform)
    {
        if (IsCff)
            Cff.AppendOutline(glyph, path, transform);
        else
            AppendTrueTypeOutline(glyph, path, transform);
    }

    /// <summary>
    ///     Add the outline of <paramref name="glyph" /> to <paramref name="path" />, each point in font units (y up) mapped
    ///     through <paramref name="transform" />. A glyph without contours, a space, adds nothing.
    /// </summary>
    /// <remarks>
    ///     The glyph is placed by the left side bearing of <c>hmtx</c>, not by the <c>xMin</c> of its own record: where a font's
    ///     two disagree (Times New Roman's glyph 327 by 190 units), the outline moves by the difference, as FreeType places it
    ///     through its phantom points and Skia draws it.
    /// </remarks>
    /// <exception cref="FontFormatException">Thrown when the glyph's record contradicts itself or runs past its end.</exception>
    public void AppendTrueTypeOutline(ushort glyph, VectorPath path, Matrix3x2 transform)
    {
        var data = GlyphData(glyph);
        var shift = data.Length >= 10 ? LeftSideBearing(glyph) - I16(data, 2) : 0;
        AppendGlyf(glyph, path, shift == 0 ? transform : Matrix3x2.CreateTranslation(shift, 0) * transform, 0);
    }

    private void AppendGlyf(ushort glyph, VectorPath path, Matrix3x2 transform, int depth)
    {
        if (depth > MostComponentDepth)
            throw new FontFormatException($"Glyph {glyph} nests its components deeper than {MostComponentDepth}.");
        var data = GlyphData(glyph);
        if (data.Length < 10)
            return;
        try
        {
            var contours = I16(data, 0);
            if (contours >= 0)
                AppendSimple(data, contours, path, transform);
            else
                AppendComposite(data, path, transform, depth);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new FontFormatException($"Glyph {glyph}'s outline runs past the end of its record.");
        }
    }

    private static void AppendSimple(ReadOnlySpan<byte> data, int contours, VectorPath path, Matrix3x2 transform)
    {
        if (contours == 0)
            return;
        var ends = new int[contours];
        for (var c = 0; c < contours; c++)
            ends[c] = U16(data, 10 + c * 2);
        var count = ends[^1] + 1;
        var at = 10 + contours * 2;
        at += 2 + U16(data, at);

        var flags = new byte[count];
        for (var i = 0; i < count;)
        {
            var flag = data[at++];
            flags[i++] = flag;
            if ((flag & Repeat) == 0)
                continue;
            for (var r = data[at++]; r > 0 && i < count; r--)
                flags[i++] = flag;
        }

        var points = new Vector2[count];
        var value = 0;
        for (var i = 0; i < count; i++)
        {
            value += Delta(data, ref at, flags[i], XShort, XSameOrPositive);
            points[i].X = value;
        }

        value = 0;
        for (var i = 0; i < count; i++)
        {
            value += Delta(data, ref at, flags[i], YShort, YSameOrPositive);
            points[i].Y = value;
        }

        var start = 0;
        foreach (var end in ends)
        {
            if (end < start || end >= count)
                throw new FontFormatException("A glyph's contour ends before it starts.");
            AppendContour(points.AsSpan(start, end - start + 1), flags.AsSpan(start, end - start + 1), path, transform);
            start = end + 1;
        }
    }

    private static int Delta(ReadOnlySpan<byte> data, ref int at, byte flag, byte shortBit, byte sameOrPositive)
    {
        if ((flag & shortBit) != 0)
        {
            var magnitude = data[at++];
            return (flag & sameOrPositive) != 0 ? magnitude : -magnitude;
        }

        if ((flag & sameOrPositive) != 0)
            return 0;
        var delta = I16(data, at);
        at += 2;
        return delta;
    }

    // One closed contour of quadratic segments. It starts at its first on-curve point and goes once round, back to it;
    // a contour with no on-curve point starts at the midpoint of its last point and its first, which the rule implies.
    private static void AppendContour(ReadOnlySpan<Vector2> points, ReadOnlySpan<byte> flags, VectorPath path, Matrix3x2 transform)
    {
        var count = points.Length;
        var first = -1;
        for (var i = 0; i < count && first < 0; i++)
        {
            if ((flags[i] & OnCurve) != 0)
                first = i;
        }

        Vector2 start;
        int from, steps;
        if (first >= 0)
        {
            start = points[first];
            (from, steps) = (first + 1, count);
        }
        else
        {
            start = (points[count - 1] + points[0]) / 2;
            (from, steps) = (0, count);
        }

        MoveTo(path, start, transform);
        Vector2? control = null;
        for (var k = 0; k < steps; k++)
        {
            var index = (from + k) % count;
            var point = points[index];
            if ((flags[index] & OnCurve) != 0)
            {
                if (control is { } c)
                    QuadraticTo(path, c, point, transform);
                else
                    LineTo(path, point, transform);
                control = null;
            }
            else
            {
                if (control is { } c)
                    QuadraticTo(path, c, (c + point) / 2, transform);
                control = point;
            }
        }

        // An off-curve point last: the curve ends where the contour began.
        if (control is { } trailing)
            QuadraticTo(path, trailing, start, transform);
        path.Close();
    }

    private void AppendComposite(ReadOnlySpan<byte> data, VectorPath path, Matrix3x2 transform, int depth)
    {
        var at = 10;
        ushort flags;
        do
        {
            flags = U16(data, at);
            var component = U16(data, at + 2);
            at += 4;
            float dx, dy;
            if ((flags & ArgumentsAreWords) != 0)
            {
                dx = I16(data, at);
                dy = I16(data, at + 2);
                at += 4;
            }
            else
            {
                dx = (sbyte)data[at];
                dy = (sbyte)data[at + 1];
                at += 2;
            }

            // Arguments that are point numbers, to match a point of the component with one placed so far, are rare and
            // left at the component's own origin.
            if ((flags & ArgumentsAreOffsets) == 0)
                dx = dy = 0;

            var (a, b, c, d) = (1f, 0f, 0f, 1f);
            if ((flags & HasScale) != 0)
            {
                a = d = F2Dot14(data, at);
                at += 2;
            }
            else if ((flags & HasXAndYScale) != 0)
            {
                a = F2Dot14(data, at);
                d = F2Dot14(data, at + 2);
                at += 4;
            }
            else if ((flags & HasTwoByTwo) != 0)
            {
                a = F2Dot14(data, at);
                b = F2Dot14(data, at + 2);
                c = F2Dot14(data, at + 4);
                d = F2Dot14(data, at + 6);
                at += 8;
            }

            // The offset is in the composite's units unless the font asks for it to be scaled with the component.
            var offset = (flags & ScaledComponentOffset) != 0 ? new Vector2(a * dx + c * dy, b * dx + d * dy) : new Vector2(dx, dy);
            var local = new Matrix3x2(a, b, c, d, offset.X, offset.Y);
            AppendGlyf(component, path, local * transform, depth + 1);
        }
        while ((flags & MoreComponents) != 0);
    }

    private static float F2Dot14(ReadOnlySpan<byte> data, int at) => I16(data, at) / 16384f;

    private static void MoveTo(VectorPath path, Vector2 point, Matrix3x2 transform)
    {
        var p = Vector2.Transform(point, transform);
        path.MoveTo(p.X, p.Y);
    }

    private static void LineTo(VectorPath path, Vector2 point, Matrix3x2 transform)
    {
        var p = Vector2.Transform(point, transform);
        path.LineTo(p.X, p.Y);
    }

    private static void QuadraticTo(VectorPath path, Vector2 control, Vector2 point, Matrix3x2 transform)
    {
        var c = Vector2.Transform(control, transform);
        var p = Vector2.Transform(point, transform);
        path.QuadraticTo(c.X, c.Y, p.X, p.Y);
    }
}
