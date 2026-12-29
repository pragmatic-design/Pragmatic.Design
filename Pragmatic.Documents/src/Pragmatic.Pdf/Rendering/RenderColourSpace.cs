using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     A colour space (ISO 32000-1 §8.6) as a page renderer uses it: how many components a colour has, the colour a space
///     starts with, and each colour as sRGB. Device and calibrated spaces are taken as their device family, an ICC-based
///     space by its component count, an indexed space through its table.
/// </summary>
internal sealed class RenderColourSpace
{
    private const int MaxDepth = 4;
    private const int MaxIndexedEntries = 256;

    public static readonly RenderColourSpace DeviceGray = new(RenderColourSpaceKind.Gray, 1);
    public static readonly RenderColourSpace DeviceRgb = new(RenderColourSpaceKind.Rgb, 3);
    public static readonly RenderColourSpace DeviceCmyk = new(RenderColourSpaceKind.Cmyk, 4);
    public static readonly RenderColourSpace Pattern = new(RenderColourSpaceKind.Pattern, 0);

    private readonly Rgba[] _palette = [];

    private RenderColourSpace(RenderColourSpaceKind kind, int components)
    {
        Kind = kind;
        Components = components;
    }

    private RenderColourSpace(Rgba[] palette) : this(RenderColourSpaceKind.Indexed, 1) => _palette = palette;

    public RenderColourSpaceKind Kind { get; }

    /// <summary>Components of a colour; 0 for a pattern.</summary>
    public int Components { get; }

    /// <summary>The highest index of an indexed space's table.</summary>
    public int HighestIndex => _palette.Length - 1;

    /// <summary>
    ///     The colour a space starts with when selected (§8.6.8): the first entry of a table, or black, which is also what a
    ///     tint of 1, full colorant, and CMYK's 0 0 0 1 show.
    /// </summary>
    public Rgba Initial => Kind == RenderColourSpaceKind.Indexed && _palette.Length > 0 ? _palette[0] : new Rgba(0, 0, 0);

    /// <summary>
    ///     The colour of <paramref name="components" />, each in its range: 0 to 1, an index for an indexed space, L* from 0
    ///     to 100 for Lab. Missing components count as 0, values out of range are clamped.
    /// </summary>
    public Rgba ToRgba(ReadOnlySpan<float> components)
    {
        switch (Kind)
        {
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
                var darkest = 0f;
                for (var i = 0; i < Components; i++)
                    darkest = Math.Max(darkest, Unit(components, i));
                var tint = Byte(1f - darkest);
                return new Rgba(tint, tint, tint);
            case RenderColourSpaceKind.Lab:
                var lightness = components.Length > 0 && float.IsFinite(components[0]) ? Math.Clamp(components[0] / 100f, 0f, 1f) : 0f;
                var l = Byte(lightness);
                return new Rgba(l, l, l);
            default:
                return new Rgba(0, 0, 0);
        }
    }

    /// <summary>
    ///     The space a colour space operand or image entry names: a family name, a name in the resources' <c>/ColorSpace</c>,
    ///     or an array. Null when it names nothing this renderer knows.
    /// </summary>
    public static RenderColourSpace? Resolve(PdfDocumentReader reader, PdfObject? value, PdfDictionary? resources, int depth = 0)
    {
        if (depth > MaxDepth)
            return null;
        switch (reader.Resolve(value))
        {
            case PdfName name:
                return name.Value switch
                {
                    "DeviceGray" or "G" or "CalGray" => DeviceGray,
                    "DeviceRGB" or "RGB" or "CalRGB" => DeviceRgb,
                    "DeviceCMYK" or "CMYK" => DeviceCmyk,
                    "Pattern" => Pattern,
                    _ => reader.Get<PdfDictionary>(resources, "ColorSpace") is { } named && named[name.Value] is { } entry
                        ? Resolve(reader, entry, null, depth + 1)
                        : null,
                };
            case PdfArray { Count: > 0 } array when reader.Resolve(array[0]) is PdfName family:
                return FromArray(reader, family.Value, array, resources, depth);
            default:
                return null;
        }
    }

    private static RenderColourSpace? FromArray(PdfDocumentReader reader, string family, PdfArray array, PdfDictionary? resources, int depth)
    {
        PdfObject? At(int i) => i < array.Count ? reader.Resolve(array[i]) : null;
        switch (family)
        {
            case "DeviceGray" or "G" or "CalGray":
                return DeviceGray;
            case "DeviceRGB" or "RGB" or "CalRGB":
                return DeviceRgb;
            case "DeviceCMYK" or "CMYK":
                return DeviceCmyk;
            case "ICCBased":
                if (At(1) is not PdfStream profile)
                    return null;
                return profile.IntegerOf("N", 0) switch
                {
                    1 => DeviceGray,
                    3 => DeviceRgb,
                    4 => DeviceCmyk,
                    _ => Resolve(reader, profile["Alternate"], resources, depth + 1),
                };
            case "Indexed" or "I":
                return Indexed(reader, At(1), At(2), At(3), resources, depth);
            case "Separation":
                return new RenderColourSpace(RenderColourSpaceKind.Tint, 1);
            case "DeviceN":
                return At(1) is PdfArray { Count: > 0 } names ? new RenderColourSpace(RenderColourSpaceKind.Tint, names.Count) : null;
            case "Lab":
                return new RenderColourSpace(RenderColourSpaceKind.Lab, 3);
            case "Pattern":
                return Pattern;
            default:
                return null;
        }
    }

    private static RenderColourSpace? Indexed(PdfDocumentReader reader, PdfObject? baseValue, PdfObject? hival, PdfObject? lookup,
        PdfDictionary? resources, int depth)
    {
        if (Resolve(reader, baseValue, resources, depth + 1) is not { Kind: not (RenderColourSpaceKind.Indexed or RenderColourSpaceKind.Pattern) } space
            || hival is not PdfNumber highest)
            return null;
        var table = lookup switch
        {
            PdfString text => text.Bytes.Span,
            PdfStream stream => stream.Decode().Span,
            _ => default,
        };
        var entries = Math.Clamp((int)highest.Value + 1, 1, MaxIndexedEntries);
        var palette = new Rgba[entries];
        Span<float> components = stackalloc float[space.Components];
        for (var i = 0; i < entries; i++)
        {
            for (var c = 0; c < components.Length; c++)
            {
                var at = i * components.Length + c;
                var value = at < table.Length ? table[at] / 255f : 0f;
                components[c] = space.Kind == RenderColourSpaceKind.Lab && c == 0 ? value * 100f : value;
            }

            palette[i] = space.ToRgba(components);
        }

        return new RenderColourSpace(palette);
    }

    // Component i within 0..1; a missing or non-finite one counts as 0.
    private static float Unit(ReadOnlySpan<float> components, int i) =>
        i < components.Length && float.IsFinite(components[i]) ? Math.Clamp(components[i], 0f, 1f) : 0f;

    private static byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
}
