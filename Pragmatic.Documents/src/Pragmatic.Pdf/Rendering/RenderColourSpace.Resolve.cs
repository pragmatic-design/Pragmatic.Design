using System.Runtime.CompilerServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class RenderColourSpace
{
    private const int MaxDepth = 4;
    private const int MaxIndexedEntries = 256;

    // A space read from an array or a profile stream is kept with that object: content selects the same space again and
    // again, and reading a profile or a tint transform each time would cost more than drawing with it.
    private static readonly ConditionalWeakTable<PdfObject, RenderColourSpace> Read = [];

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
                if (Read.TryGetValue(array, out var known))
                    return known;
                var space = FromArray(reader, family.Value, array, resources, depth);
                if (space is not null)
                    Read.AddOrUpdate(array, space);
                return space;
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
                return At(1) is PdfStream profile ? Icc(reader, profile, resources, depth) : null;
            case "Indexed" or "I":
                return Indexed(reader, At(1), At(2), At(3), resources, depth);
            case "Separation":
                return Separation(reader, At(1) is PdfName colorant ? [colorant.Value] : [], At(2), array.Count > 3 ? array[3] : null, resources, depth);
            case "DeviceN":
                if (At(1) is not PdfArray { Count: > 0 and <= PdfFunction.MaxArity } names)
                    return null;
                var colorants = new List<string>(names.Count);
                for (var i = 0; i < names.Count; i++)
                    colorants.Add(reader.Resolve(names[i]) is PdfName n ? n.Value : "");
                return Separation(reader, colorants, At(2), array.Count > 3 ? array[3] : null, resources, depth);
            case "Lab":
                return Lab(reader, At(1) as PdfDictionary);
            case "Pattern":
                return array.Count > 1 && Resolve(reader, array[1], resources, depth + 1) is { Kind: not RenderColourSpaceKind.Pattern } underlying
                    ? new RenderColourSpace(underlying)
                    : Pattern;
            default:
                return null;
        }
    }

    // An ICC-based space through its profile; one the engine cannot convert as its alternate, or by its component count.
    private static RenderColourSpace? Icc(PdfDocumentReader reader, PdfStream profile, PdfDictionary? resources, int depth)
    {
        if (Read.TryGetValue(profile, out var known))
            return known;
        var components = profile.IntegerOf("N", 0);
        var kind = components switch
        {
            1 => RenderColourSpaceKind.Gray,
            3 => RenderColourSpaceKind.Rgb,
            4 => RenderColourSpaceKind.Cmyk,
            _ => (RenderColourSpaceKind?)null,
        };
        IccColours? colours = null;
        try
        {
            if (kind is not null)
                colours = IccColours.Create(profile.Decode().Span, components);
        }
        catch (PdfReadException)
        {
            colours = null; // the profile's data does not decode: drawn as its alternate
        }

        var space = colours is not null
            ? new RenderColourSpace(kind!.Value, components, colours)
            : Resolve(reader, profile["Alternate"], resources, depth + 1) is { Components: var n } alternate && n == components
                ? alternate
                : components switch
                {
                    1 => DeviceGray,
                    3 => DeviceRgb,
                    4 => DeviceCmyk,
                    _ => null,
                };
        if (space is not null)
            Read.AddOrUpdate(profile, space);
        return space;
    }

    // Separation and DeviceN (§8.6.6.4, §8.6.6.5): the tints through the transform into the alternate. Every colorant None
    // marks nothing; a missing alternate or transform leaves the grey of the darkest tint.
    private static RenderColourSpace? Separation(PdfDocumentReader reader, List<string> colorants, PdfObject? alternateValue, PdfObject? transform,
        PdfDictionary? resources, int depth)
    {
        if (colorants.Count == 0)
            return null;
        var alternate = Resolve(reader, alternateValue, resources, depth + 1);
        if (alternate is { Kind: RenderColourSpaceKind.Pattern or RenderColourSpaceKind.Indexed })
            alternate = null;
        var tint = PdfFunctions.Load(reader, transform, arrays: true);
        if (tint is not null && (tint.Inputs != colorants.Count || alternate is null || tint.Outputs < alternate.Components))
            tint = null;
        return new RenderColourSpace(colorants.Count, alternate, tint, colorants.TrueForAll(c => c == "None"));
    }

    private static RenderColourSpace Lab(PdfDocumentReader reader, PdfDictionary? parameters)
    {
        var white = PdfFunctions.Numbers(reader, parameters?["WhitePoint"]) is { Length: 3 } w && w[0] > 0 && w[1] > 0 && w[2] > 0
            ? new double[] { w[0], w[1], w[2] }
            : [0.9505, 1.0, 1.089];
        var range = PdfFunctions.Numbers(reader, parameters?["Range"]) is { Length: 4 } r ? r : [-100f, 100f, -100f, 100f];
        return new RenderColourSpace(new LabColour(white), range);
    }

    private static RenderColourSpace? Indexed(PdfDocumentReader reader, PdfObject? baseValue, PdfObject? hival, PdfObject? lookup,
        PdfDictionary? resources, int depth)
    {
        if (Resolve(reader, baseValue, resources, depth + 1) is not { Kind: not (RenderColourSpaceKind.Indexed or RenderColourSpaceKind.Pattern) } space
            || hival is not PdfNumber highest)
            return null;
        ReadOnlySpan<byte> table;
        try
        {
            table = lookup switch
            {
                PdfString text => text.Bytes.Span,
                PdfStream stream => stream.Decode().Span,
                _ => default,
            };
        }
        catch (PdfReadException)
        {
            table = default; // a table that does not decode leaves every entry black
        }

        var entries = Math.Clamp((int)highest.Value + 1, 1, MaxIndexedEntries);
        var palette = new Rgba[entries];
        Span<float> components = stackalloc float[space.Components];
        for (var i = 0; i < entries; i++)
        {
            // Each byte of the table maps onto its component's range (§8.6.6.3): 0 to 1, or Lab's ranges.
            for (var c = 0; c < components.Length; c++)
            {
                var at = i * components.Length + c;
                var (low, high) = space.DefaultDecode(c, 255);
                components[c] = low + (at < table.Length ? table[at] : 0) * (high - low) / 255f;
            }

            palette[i] = space.ToRgba(components);
        }

        return new RenderColourSpace(palette);
    }
}
