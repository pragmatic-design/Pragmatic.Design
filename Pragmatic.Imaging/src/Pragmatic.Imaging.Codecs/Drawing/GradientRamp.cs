using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A gradient's colour at a position along it: the position spread as the gradient says, then the two stops around it
///     mixed linearly, in straight sRGB as Skia mixes them unless told to mix premultiplied. Before the first stop the first
///     colour holds, after the last the last.
/// </summary>
/// <remarks>
///     A ramp reads its stops once a draw: through the list's interface every pixel would pay a call for each stop it reads,
///     and a list of stops changed between two draws is read again. A draw takes one with <see cref="Rent" /> and gives it
///     back with <see cref="Return" />, which keeps it, and the room it has for stops, for the next draw on the thread.
/// </remarks>
internal sealed class GradientRamp
{
    [ThreadStatic]
    private static GradientRamp? t_spare;

    private SpreadMethod _spread;
    private int _count;
    private float[] _offsets = [];

    // The colour at t is a straight line in t: _bases[k] + t × _slopes[k], k the segment t falls in. Index 0 holds the first
    // colour and no slope, for t at or before the first stop; index k from 1 the line between stop k - 1 and stop k; index
    // _count, one past the stops, the last colour and no slope, so t past the last stop does not run on along the last
    // segment.
    private Vector4[] _bases = [];
    private Vector4[] _slopes = [];

    private GradientRamp()
    {
    }

    private ReadOnlySpan<float> Offsets => _offsets.AsSpan(0, _count);

    public static GradientRamp Rent(IReadOnlyList<GradientStop> stops, SpreadMethod spread)
    {
        var ramp = t_spare ?? new GradientRamp();
        t_spare = null;
        ramp.Read(stops, spread);
        return ramp;
    }

    public void Return() => t_spare = this;

    /// <summary>A row of a gradient's colours, with a ramp taken for the call: for a caller that shades outside a draw.</summary>
    public static void Shade(IGradient gradient, int y, int left, Span<float> rgba)
    {
        var ramp = Rent(gradient.Stops, gradient.Spread);
        try
        {
            gradient.Positions(y, left, rgba[..(rgba.Length / 4)]);
            ramp.Colour(rgba);
        }
        finally
        {
            ramp.Return();
        }
    }

    private void Read(IReadOnlyList<GradientStop> stops, SpreadMethod spread)
    {
        _spread = spread;
        var count = stops.Count;
        _count = count;
        if (_offsets.Length < count)
        {
            _offsets = new float[count];
            _bases = new Vector4[count + 1];
            _slopes = new Vector4[count + 1];
        }

        var previous = Channels(stops[0].Colour);
        _offsets[0] = stops[0].Offset;
        _bases[0] = previous;
        _slopes[0] = Vector4.Zero;
        for (var k = 1; k < count; k++)
        {
            var stop = stops[k];
            var colour = Channels(stop.Colour);
            var span = stop.Offset - _offsets[k - 1];
            // Two stops at the same offset make a step: the segment between them is empty, and t there takes the later.
            _slopes[k] = span > 0 ? (colour - previous) / span : Vector4.Zero;
            _bases[k] = span > 0 ? previous - _offsets[k - 1] * _slopes[k] : colour;
            _offsets[k] = stop.Offset;
            previous = colour;
        }

        _bases[count] = previous;
        _slopes[count] = Vector4.Zero;
    }

    public static void Validate(IReadOnlyList<GradientStop>? stops, SpreadMethod spread)
    {
        if (stops is null || stops.Count == 0)
            throw new ArgumentOutOfRangeException(nameof(stops), "A gradient needs at least one stop.");
        if ((uint)spread > (uint)SpreadMethod.Reflect)
            throw new ArgumentOutOfRangeException(nameof(spread), spread, "Not a spread method.");
        var previous = 0f;
        // By index: a foreach over the interface would box the list's enumerator.
        for (var i = 0; i < stops.Count; i++)
        {
            var offset = stops[i].Offset;
            if (!(offset >= previous) || !(offset <= 1f))
                throw new ArgumentOutOfRangeException(nameof(stops), offset, "Stop offsets run from 0 to 1 and never go back.");
            previous = offset;
        }
    }

    public static float Spread(float t, SpreadMethod spread)
    {
        switch (spread)
        {
            case SpreadMethod.Repeat:
                return t - MathF.Floor(t);
            case SpreadMethod.Reflect:
                var folded = t - 2 * MathF.Floor(t / 2);
                return folded > 1 ? 2 - folded : folded;
            default:
                return Math.Clamp(t, 0f, 1f);
        }
    }

    /// <summary>
    ///     A row's colours from its positions: <paramref name="rgba" /> holds, in its first quarter, where along the gradient
    ///     each pixel's centre falls, and leaves holding each pixel's colour, four channels 0 to 1.
    /// </summary>
    /// <remarks>
    ///     The pixels are coloured last to first: pixel x writes floats 4x to 4x + 3, which hold only positions of pixels
    ///     after it, already coloured, and its own position is read before its colour is written.
    /// </remarks>
    public void Colour(Span<float> rgba)
    {
        var pixels = MemoryMarshal.Cast<float, Vector4>(rgba);
        var x = pixels.Length;
        if (Vector128.IsHardwareAccelerated)
        {
            // Four pixels at a time, from the last four: their positions are read into a vector before any of their colours
            // is written, and the colours land at or after the first of those positions.
            for (; x >= 4; x -= 4)
            {
                var t = Spread(Vector128.Create(rgba.Slice(x - 4, 4)));
                var segment = Segment(t);
                for (var lane = 0; lane < 4; lane++)
                {
                    var k = segment.GetElement(lane);
                    pixels[x - 4 + lane] = _bases[k] + t.GetElement(lane) * _slopes[k];
                }
            }
        }

        while (--x >= 0)
        {
            // Pad needs no clamp here: the stops lie within 0..1, so t below 0 is at or before the first, above 1 at or after
            // the last, which is all the clamp would decide.
            var t = _spread == SpreadMethod.Pad ? rgba[x] : Spread(rgba[x], _spread);
            var k = Segment(t);
            pixels[x] = _bases[k] + t * _slopes[k];
        }
    }

    // The index of the line t takes its colour from: 0 at or before the first stop, one past the stops at or after the last,
    // and between them the first segment whose end is not before t.
    private int Segment(float t)
    {
        var offsets = Offsets;
        if (t <= offsets[0])
            return 0;
        if (t >= offsets[^1])
            return offsets.Length;
        var next = 1;
        while (offsets[next] < t)
            next++;
        return next;
    }

    // Segment, four positions at once, without a branch: the count of the inner stops before t picks the segment.
    private Vector128<int> Segment(Vector128<float> t)
    {
        var offsets = Offsets;
        var inner = Vector128<int>.One;
        for (var k = 1; k < offsets.Length - 1; k++)
            inner -= Vector128.LessThan(Vector128.Create(offsets[k]), t).AsInt32();
        var past = Vector128.ConditionalSelect(Vector128.GreaterThanOrEqual(t, Vector128.Create(offsets[^1])).AsInt32(),
            Vector128.Create(offsets.Length), inner);
        return Vector128.ConditionalSelect(Vector128.LessThanOrEqual(t, Vector128.Create(offsets[0])).AsInt32(), Vector128<int>.Zero, past);
    }

    // Spread, four positions at once, in the same arithmetic. Pad is left alone, as the scalar loop leaves it.
    private Vector128<float> Spread(Vector128<float> t)
    {
        switch (_spread)
        {
            case SpreadMethod.Repeat:
                return t - Vector128.Floor(t);
            case SpreadMethod.Reflect:
                var two = Vector128.Create(2f);
                var folded = t - two * Vector128.Floor(t / two);
                return Vector128.ConditionalSelect(Vector128.GreaterThan(folded, Vector128<float>.One), two - folded, folded);
            default:
                return t;
        }
    }

    // A stop's colour, its channels 0 to 1.
    private static Vector4 Channels(Rgba colour) => new Vector4(colour.R, colour.G, colour.B, colour.A) / 255f;
}
