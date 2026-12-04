using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     An SVG gradient as a paint: laid out in its own space, which <see cref="ToDevice" /> maps onto the image, so a
///     <c>gradientTransform</c>, the object bounding box and the element's transform may stretch, skew or turn it. A linear
///     gradient runs from <see cref="Start" /> to <see cref="End" />; a radial one is SVG 2's: from the focal circle
///     (<see cref="Start" />, <see cref="StartRadius" />) to the end circle (<see cref="End" />, <see cref="EndRadius" />), a
///     pixel taking the colour of the largest circle between them that passes through it, and no colour where none does.
/// </summary>
/// <remarks>
///     The core's gradients are laid out in pixels and their radial one is a circle about a centre: what a file can say
///     about a gradient is more, and only a file says it, so this paint stays with the reader of files.
/// </remarks>
internal sealed record SvgGradientPaint : Paint
{
    private readonly Matrix3x2 _fromDevice;

    private SvgGradientPaint(bool radial, Vector2 start, float startRadius, Vector2 end, float endRadius,
        IReadOnlyList<GradientStop> stops, SpreadMethod spread, Matrix3x2 toDevice)
    {
        Radial = radial;
        Start = start;
        StartRadius = startRadius;
        End = end;
        EndRadius = endRadius;
        Stops = stops;
        Spread = spread;
        ToDevice = toDevice;
        Matrix3x2.Invert(toDevice, out _fromDevice);
    }

    public bool Radial { get; }

    public Vector2 Start { get; }

    public float StartRadius { get; }

    public Vector2 End { get; }

    public float EndRadius { get; }

    public IReadOnlyList<GradientStop> Stops { get; }

    public SpreadMethod Spread { get; }

    /// <summary>From the gradient's space to the image's pixels; invertible.</summary>
    public Matrix3x2 ToDevice { get; }

    public static SvgGradientPaint Linear(Vector2 start, Vector2 end, IReadOnlyList<GradientStop> stops, SpreadMethod spread, Matrix3x2 toDevice) =>
        new(false, start, 0, end, 0, stops, spread, toDevice);

    public static SvgGradientPaint TwoCircles(Vector2 focal, float focalRadius, Vector2 centre, float radius,
        IReadOnlyList<GradientStop> stops, SpreadMethod spread, Matrix3x2 toDevice) =>
        new(true, focal, focalRadius, centre, radius, stops, spread, toDevice);

    internal override void Shade(int y, int left, Span<float> rgba)
    {
        var count = rgba.Length / 4;
        var positions = rgba[..count];
        for (var i = 0; i < count; i++)
        {
            var point = Vector2.Transform(new Vector2(left + i + 0.5f, y + 0.5f), _fromDevice);
            positions[i] = Radial ? Conical(point) : Along(point);
        }

        // A pixel no circle passes through is NaN here: kept aside before the ramp turns positions into colours.
        Span<bool> none = count <= 1024 ? stackalloc bool[count] : new bool[count];
        var any = false;
        for (var i = 0; i < count; i++)
        {
            none[i] = float.IsNaN(positions[i]);
            if (none[i])
            {
                positions[i] = 0;
                any = true;
            }
        }

        var ramp = GradientRamp.Rent(Stops, Spread);
        try
        {
            ramp.Colour(rgba);
        }
        finally
        {
            ramp.Return();
        }

        if (!any)
            return;
        for (var i = 0; i < count; i++)
        {
            if (none[i])
                rgba.Slice(i * 4, 4).Clear();
        }
    }

    internal override void Validate()
    {
        GradientRamp.Validate(Stops, Spread);
        var determinant = ToDevice.GetDeterminant();
        if (!float.IsFinite(determinant) || determinant == 0)
            throw new ArgumentOutOfRangeException(nameof(ToDevice), ToDevice, "A gradient's transform has finite values and can be undone.");
    }

    private float Along(Vector2 point)
    {
        var axis = End - Start;
        return Vector2.Dot(point - Start, axis) / axis.LengthSquared();
    }

    // The largest t whose circle, centre Start + t (End - Start) and radius StartRadius + t (EndRadius - StartRadius) not
    // below zero, passes through the point: the root of |p - c(t)|² = r(t)², a quadratic in t.
    private float Conical(Vector2 point)
    {
        var centres = End - Start;
        var radii = EndRadius - StartRadius;
        var offset = point - Start;
        var a = Vector2.Dot(centres, centres) - radii * radii;
        var b = Vector2.Dot(offset, centres) + StartRadius * radii;
        var c = Vector2.Dot(offset, offset) - StartRadius * StartRadius;
        if (MathF.Abs(a) < 1e-6f * MathF.Max(1, Vector2.Dot(centres, centres)))
        {
            if (b == 0)
                return float.NaN;
            var t = c / (2 * b);
            return StartRadius + t * radii >= 0 ? t : float.NaN;
        }

        var discriminant = b * b - a * c;
        if (discriminant < 0)
            return float.NaN;
        var root = MathF.Sqrt(discriminant);
        var larger = MathF.Max((b + root) / a, (b - root) / a);
        var smaller = MathF.Min((b + root) / a, (b - root) / a);
        if (StartRadius + larger * radii >= 0)
            return larger;
        return StartRadius + smaller * radii >= 0 ? smaller : float.NaN;
    }
}
