using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     A colour space (ISO 32000-1 §8.6) as a page renderer uses it: how many components a colour has, the colour a space
///     starts with, the range each component's samples decode to, and each colour as sRGB. Device spaces convert by the
///     device formulas, an ICC-based space through its profile, an indexed space through its table, Separation and DeviceN
///     through their tint transform into their alternate, Lab through its white point. Calibrated grey and RGB are taken as
///     their device family.
/// </summary>
internal sealed partial class RenderColourSpace
{
    public static readonly RenderColourSpace DeviceGray = new(RenderColourSpaceKind.Gray, 1);
    public static readonly RenderColourSpace DeviceRgb = new(RenderColourSpaceKind.Rgb, 3);
    public static readonly RenderColourSpace DeviceCmyk = new(RenderColourSpaceKind.Cmyk, 4);
    public static readonly RenderColourSpace Pattern = new(RenderColourSpaceKind.Pattern, 0);

    private readonly Rgba[] _palette = [];
    private readonly RenderColourSpace? _alternate;
    private readonly PdfFunction? _tint;
    private readonly IccColours? _icc;
    private readonly LabColour? _lab;
    private readonly float[] _labRange = [-100, 100, -100, 100];

    private RenderColourSpace(RenderColourSpaceKind kind, int components)
    {
        Kind = kind;
        Components = components;
    }

    private RenderColourSpace(Rgba[] palette) : this(RenderColourSpaceKind.Indexed, 1) => _palette = palette;

    private RenderColourSpace(int components, RenderColourSpace? alternate, PdfFunction? tint, bool paintsNothing)
        : this(RenderColourSpaceKind.Tint, components) => (_alternate, _tint, PaintsNothing) = (alternate, tint, paintsNothing);

    private RenderColourSpace(RenderColourSpaceKind kind, int components, IccColours icc) : this(kind, components) => _icc = icc;

    private RenderColourSpace(LabColour lab, float[] range) : this(RenderColourSpaceKind.Lab, 3) => (_lab, _labRange) = (lab, range);

    private RenderColourSpace(RenderColourSpace underlying) : this(RenderColourSpaceKind.Pattern, 0) => Underlying = underlying;

    public RenderColourSpaceKind Kind { get; }

    /// <summary>Components of a colour; 0 for a pattern.</summary>
    public int Components { get; }

    /// <summary>The highest index of an indexed space's table.</summary>
    public int HighestIndex => _palette.Length - 1;

    /// <summary>A Separation of the colorant None, or a DeviceN of nothing else (§8.6.6.4): painting in it marks nothing.</summary>
    public bool PaintsNothing { get; }

    /// <summary>The space an uncoloured tiling pattern's colour is given in (<c>[/Pattern base]</c>), null for a plain pattern space.</summary>
    public RenderColourSpace? Underlying { get; }

    /// <summary>The profile's conversion of an ICC-based space, which an image in it converts through whole.</summary>
    public IccColours? Profile => _icc;

    /// <summary>
    ///     The colour a space starts with when selected (§8.6.8): the first entry of a table, black for the device spaces,
    ///     a tint of 1 (full colorant) for Separation and DeviceN, and for Lab the colour of 0 0 0 clipped into its range.
    /// </summary>
    public Rgba Initial
    {
        get
        {
            switch (Kind)
            {
                case RenderColourSpaceKind.Indexed:
                    return _palette.Length > 0 ? _palette[0] : new Rgba(0, 0, 0);
                case RenderColourSpaceKind.Tint:
                    Span<float> full = stackalloc float[Components];
                    full.Fill(1f);
                    return ToRgba(full);
                case RenderColourSpaceKind.Lab:
                    return ToRgba([0f, 0f, 0f]);
                case RenderColourSpaceKind.Cmyk:
                    return ToRgba([0f, 0f, 0f, 1f]);
                case RenderColourSpaceKind.Gray or RenderColourSpaceKind.Rgb when _icc is not null:
                    return ToRgba(stackalloc float[Components]);
                default:
                    return new Rgba(0, 0, 0);
            }
        }
    }

    /// <summary>
    ///     The low and high end component <paramref name="c" /> of a sample decodes to by default (§8.9.5.2, Table 90):
    ///     0 to the table's top for an indexed space, 0 to 100 for L* and the range for a* and b*, 0 to 1 otherwise.
    /// </summary>
    public (float Low, float High) DefaultDecode(int c, int maximum) => Kind switch
    {
        RenderColourSpaceKind.Indexed => (0f, maximum),
        RenderColourSpaceKind.Lab when c == 0 => (0f, 100f),
        RenderColourSpaceKind.Lab => (_labRange[2 * (c - 1)], _labRange[2 * (c - 1) + 1]),
        _ => (0f, 1f),
    };

    /// <summary>
    ///     The colour of <paramref name="components" />, each in its range: 0 to 1, an index for an indexed space, L* from 0
    ///     to 100 and a* and b* within the range for Lab. Missing components count as 0, values out of range are clamped.
    /// </summary>
    public Rgba ToRgba(ReadOnlySpan<float> components)
    {
        switch (Kind)
        {
            case RenderColourSpaceKind.Gray or RenderColourSpaceKind.Rgb or RenderColourSpaceKind.Cmyk when _icc is not null:
                Span<float> unit = stackalloc float[Components];
                for (var i = 0; i < unit.Length; i++)
                    unit[i] = Unit(components, i);
                return _icc.ToRgba(unit);
            case RenderColourSpaceKind.Gray:
                var g = Byte(Unit(components, 0));
                return new Rgba(g, g, g);
            case RenderColourSpaceKind.Rgb:
                return new Rgba(Byte(Unit(components, 0)), Byte(Unit(components, 1)), Byte(Unit(components, 2)));
            case RenderColourSpaceKind.Cmyk:
                // Without a profile, the inks subtracted from white (§10.4.2): what the device conversion gives.
                var k = 1f - Unit(components, 3);
                return new Rgba(Byte((1f - Unit(components, 0)) * k), Byte((1f - Unit(components, 1)) * k), Byte((1f - Unit(components, 2)) * k));
            case RenderColourSpaceKind.Indexed:
                if (_palette.Length == 0)
                    return new Rgba(0, 0, 0);
                var index = components.Length > 0 && float.IsFinite(components[0]) ? (int)Math.Round(components[0]) : 0;
                return _palette[Math.Clamp(index, 0, _palette.Length - 1)];
            case RenderColourSpaceKind.Tint:
                return Tint(components);
            case RenderColourSpaceKind.Lab:
                return Lab(components);
            default:
                return new Rgba(0, 0, 0);
        }
    }

    // The tints through the transform into the alternate; without a transform that reads, the grey of the darkest tint.
    private Rgba Tint(ReadOnlySpan<float> components)
    {
        Span<float> tints = stackalloc float[Components];
        for (var i = 0; i < tints.Length; i++)
            tints[i] = Unit(components, i);
        if (_tint is not null && _alternate is not null)
        {
            Span<float> alternate = stackalloc float[PdfFunction.MaxArity];
            _tint.Evaluate(tints, alternate);
            return _alternate.ToRgba(alternate[.._alternate.Components]);
        }

        var darkest = 0f;
        foreach (var tint in tints)
            darkest = Math.Max(darkest, tint);
        var grey = Byte(1f - darkest);
        return new Rgba(grey, grey, grey);
    }

    private Rgba Lab(ReadOnlySpan<float> components)
    {
        var l = Math.Clamp(Finite(components, 0), 0f, 100f);
        var a = Math.Clamp(Finite(components, 1), _labRange[0], Math.Max(_labRange[0], _labRange[1]));
        var b = Math.Clamp(Finite(components, 2), _labRange[2], Math.Max(_labRange[2], _labRange[3]));
        return _lab?.ToRgba(l, a, b) ?? new Rgba(Byte(l / 100f), Byte(l / 100f), Byte(l / 100f));
    }

    private static float Finite(ReadOnlySpan<float> components, int i) => i < components.Length && float.IsFinite(components[i]) ? components[i] : 0f;

    // Component i within 0..1; a missing or non-finite one counts as 0.
    private static float Unit(ReadOnlySpan<float> components, int i) =>
        i < components.Length && float.IsFinite(components[i]) ? Math.Clamp(components[i], 0f, 1f) : 0f;

    private static byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
}
