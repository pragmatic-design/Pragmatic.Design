namespace Pragmatic.Pdf.Rendering;

/// <summary>How a colour space's components become sRGB on a rendered page.</summary>
internal enum RenderColourSpaceKind
{
    /// <summary>One component, 0 black to 1 white: DeviceGray, CalGray, a one-component ICC profile.</summary>
    Gray,

    /// <summary>Three components: DeviceRGB, CalRGB, a three-component ICC profile.</summary>
    Rgb,

    /// <summary>Four inks, 0 none to 1 full: DeviceCMYK, a four-component ICC profile.</summary>
    Cmyk,

    /// <summary>One index into a table of colours in a base space.</summary>
    Indexed,

    /// <summary>Tints of named colorants (Separation, DeviceN), shown as the grey of the darkest tint: the tint transform is not evaluated.</summary>
    Tint,

    /// <summary>CIE L*a*b*, shown as the grey of its lightness: a and b are not converted.</summary>
    Lab,

    /// <summary>A pattern: painting with it draws nothing, since patterns are not drawn.</summary>
    Pattern,
}
