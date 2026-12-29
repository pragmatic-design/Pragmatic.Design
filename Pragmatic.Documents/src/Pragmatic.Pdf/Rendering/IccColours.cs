using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     The colours of an ICC-based space (ISO 32000-1 §8.6.5.5) converted to sRGB by the colour engine, relative colorimetric
///     as a viewer converts them: a grey or RGB profile through <see cref="SrgbConversion" />, a CMYK profile through its
///     four-input table. A colour is converted once and remembered by its components at 8 bits; an image is converted whole.
/// </summary>
internal sealed class IccColours
{
    // Colours converted one at a time are remembered up to this many; a page with more distinct ones converts the rest anew.
    private const int MaxRemembered = 4096;

    private readonly IccProfile _profile;
    private readonly int _components;
    private readonly Func<byte, byte, byte, byte, uint>? _inks;
    private readonly Dictionary<uint, Rgba> _remembered = [];

    // A space is kept with the object it was read from, so pages of one document drawn at once share it.
    private readonly Lock _gate = new();

    private IccColours(IccProfile profile, int components, Func<byte, byte, byte, byte, uint>? inks)
    {
        _profile = profile;
        _components = components;
        _inks = inks;
    }

    /// <summary>
    ///     The colours of <paramref name="profile" /> for a space of <paramref name="components" /> components; null when the
    ///     bytes are not a profile, the profile's colour space has another number of components, or the engine has no way to
    ///     convert it: the space is then drawn as its alternate.
    /// </summary>
    public static IccColours? Create(ReadOnlySpan<byte> profile, int components)
    {
        IccProfile parsed;
        try
        {
            parsed = IccProfile.Parse(profile);
        }
        catch (ImageDecodeException)
        {
            return null;
        }

        return (components, parsed.ColorSpace) switch
        {
            (1, "GRAY") when parsed.GrayTrc is not null => new IccColours(parsed, 1, null),
            (3, "RGB ") when parsed.MatrixShaper is not null || parsed.HasLookupTable => new IccColours(parsed, 3, null),
            (4, "CMYK") when SrgbCmykConversion.Converts(parsed, IccRenderingIntent.RelativeColorimetric) =>
                new IccColours(parsed, 4, SrgbCmykConversion.Converter(parsed, IccRenderingIntent.RelativeColorimetric, false)),
            _ => null,
        };
    }

    /// <summary>The sRGB of <paramref name="unit" />, the components within 0 to 1.</summary>
    public Rgba ToRgba(ReadOnlySpan<float> unit)
    {
        Span<byte> bytes = stackalloc byte[4];
        for (var c = 0; c < _components; c++)
            bytes[c] = (byte)Math.Clamp((int)MathF.Round(unit[c] * 255f), 0, 255);
        var key = (uint)(bytes[0] | bytes[1] << 8 | bytes[2] << 16 | bytes[3] << 24);
        lock (_gate)
        {
            if (_remembered.TryGetValue(key, out var known))
                return known;
        }

        Rgba colour;
        if (_inks is not null)
        {
            var word = _inks(bytes[0], bytes[1], bytes[2], bytes[3]);
            colour = new Rgba((byte)word, (byte)(word >> 8), (byte)(word >> 16));
        }
        else
        {
            using var pixel = new PixelBuffer(1, 1);
            var p = pixel.Pixels;
            (p[0], p[1], p[2], p[3]) = _components == 1 ? (bytes[0], bytes[0], bytes[0], (byte)255) : (bytes[0], bytes[1], bytes[2], (byte)255);
            SrgbConversion.Convert(pixel, _profile);
            colour = new Rgba(p[0], p[1], p[2]);
        }

        lock (_gate)
        {
            if (_remembered.Count < MaxRemembered)
                _remembered[key] = colour;
        }

        return colour;
    }

    /// <summary>
    ///     Converts an image's samples in place: <paramref name="image" /> holds them as the profile's device colours, a grey
    ///     level on each colour channel or the three of RGB, or for CMYK the four inks in the four bytes of each pixel, 0 none
    ///     to 255 full, whose alpha <paramref name="alpha" /> then gives back. Alpha is otherwise left alone.
    /// </summary>
    public void ConvertImage(PixelBuffer image, ReadOnlySpan<byte> alpha)
    {
        if (_inks is null)
        {
            SrgbConversion.Convert(image, _profile);
            return;
        }

        var (lastInks, lastWord) = (uint.MaxValue, 0u);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < image.Width; x++)
            {
                var o = x * 4;
                var inks = (uint)(row[o] | row[o + 1] << 8 | row[o + 2] << 16 | row[o + 3] << 24);
                if (inks != lastInks)
                    (lastInks, lastWord) = (inks, _inks(row[o], row[o + 1], row[o + 2], row[o + 3]));
                (row[o], row[o + 1], row[o + 2]) = ((byte)lastWord, (byte)(lastWord >> 8), (byte)(lastWord >> 16));
                row[o + 3] = alpha.IsEmpty ? (byte)255 : alpha[y * image.Width + x];
            }
        }
    }
}
