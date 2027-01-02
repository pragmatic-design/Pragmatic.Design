using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Graphics;

internal sealed partial class ContentStreamBuilder
{
    /// <summary>
    ///     The resource name of the colour space RGB colours are written in, an ICC-based sRGB for a file whose output intent
    ///     is not RGB; null, the default, for DeviceRGB.
    /// </summary>
    public string? RgbSpace { get; set; }

    /// <summary>
    ///     The colour spaces the stream names, by resource name, with their definitions: the caller puts them in the resources
    ///     the stream is painted with.
    /// </summary>
    public Dictionary<string, PdfObject> ColourSpaces { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether the stream set a DeviceCMYK colour, which a file whose output intent is RGB cannot hold.</summary>
    public bool UsesCmyk { get; private set; }

    public void SetFillColor(double r, double g, double b)
    {
        if (RgbSpace is { } space)
        {
            // A neutral grey goes to the press as black ink alone, not as the four inks its sRGB would convert to.
            if (r == g && g == b)
            {
                SetFillGray(r);
                return;
            }

            SetFillColor(space, [r, g, b]);
            return;
        }

        Number(r);
        Number(g);
        Number(b);
        Op("rg"u8);
    }

    public void SetStrokeColor(double r, double g, double b)
    {
        if (RgbSpace is { } space)
        {
            if (r == g && g == b)
            {
                Number(r);
                Op("G"u8);
                return;
            }

            SetStrokeColor(space, [r, g, b]);
            return;
        }

        Number(r);
        Number(g);
        Number(b);
        Op("RG"u8);
    }

    public void SetFillGray(double gray)
    {
        Number(gray);
        Op("g"u8);
    }

    /// <summary><c>c m y k k</c>: a DeviceCMYK fill.</summary>
    public void SetFillCmyk(double c, double m, double y, double k)
    {
        UsesCmyk = true;
        Number(c);
        Number(m);
        Number(y);
        Number(k);
        Op("k"u8);
    }

    /// <summary><c>c m y k K</c>: a DeviceCMYK stroke.</summary>
    public void SetStrokeCmyk(double c, double m, double y, double k)
    {
        UsesCmyk = true;
        Number(c);
        Number(m);
        Number(y);
        Number(k);
        Op("K"u8);
    }

    /// <summary>
    ///     <c>/Name cs c₁ … scn</c>: a fill in the colour space the resources name, a Separation's tint or an ICC-based space's
    ///     components.
    /// </summary>
    public void SetFillColor(string colourSpace, ReadOnlySpan<double> components)
    {
        Ascii("/" + colourSpace + " ");
        Op("cs"u8);
        foreach (var component in components)
            Number(component);
        Op("scn"u8);
    }

    /// <summary><c>/Name CS c₁ … SCN</c>: a stroke in the colour space the resources name.</summary>
    public void SetStrokeColor(string colourSpace, ReadOnlySpan<double> components)
    {
        Ascii("/" + colourSpace + " ");
        Op("CS"u8);
        foreach (var component in components)
            Number(component);
        Op("SCN"u8);
    }
}
