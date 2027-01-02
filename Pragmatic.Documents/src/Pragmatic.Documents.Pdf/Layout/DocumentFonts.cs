using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     The fonts one document uses: resolves a style to a face through the machine's fonts and the
///     fallback list, embeds each face once, and falls back glyph by glyph when the face lacks a
///     character, as Typst does. Written at the end, when every glyph is known.
/// </summary>
internal sealed class DocumentFonts
{
    private readonly SystemFontCollection _system;
    private readonly IPdfObjectWriter _file;
    private readonly bool _preferPackaged;
    private readonly Dictionary<FontFace, EmbeddedFont> _embedded = [];
    private readonly Dictionary<(string? Family, int Weight, bool Italic), FontFace[]> _cascades = [];

    public DocumentFonts(SystemFontCollection system, IPdfObjectWriter file, bool preferPackaged)
    {
        _system = system;
        _file = file;
        _preferPackaged = preferPackaged;
        Resources = file.Allocate();
    }

    /// <summary>The shared resource dictionary every page points at; it names every font when it is written at the end.</summary>
    public PdfReference Resources { get; }

    /// <summary>
    ///     The faces to try for a style, the named family first: the first is the style's font, the rest
    ///     its glyph fallbacks. The machine's fonts come before the packaged ones, so a machine renders as
    ///     today's engine does; with <c>PreferPackagedFonts</c> the packaged ones come first, so every
    ///     machine renders the same.
    /// </summary>
    public FontFace[] Cascade(TextStyle style)
    {
        var key = (style.FontFamily, style.Weight, style.Italic);
        if (_cascades.TryGetValue(key, out var cascade))
            return cascade;

        // The family the style names, wherever it is, before any fallback: a named family the package
        // carries beats a fallback the machine has.
        var faces = new List<FontFace>();
        ReadOnlySpan<FontSource> sources = _preferPackaged ? [FontSource.Packaged, FontSource.System] : [FontSource.System, FontSource.Packaged];
        if (style.FontFamily is { } family)
        {
            foreach (var source in sources)
            {
                if (_system.Find(family, style.Weight, style.Italic, source) is { } named && !faces.Contains(named))
                    faces.Add(named);
            }
        }

        foreach (var source in sources)
        {
            foreach (var fallback in LayoutDefaults.FontFallbacks)
            {
                if (_system.Find(fallback, style.Weight, style.Italic, source) is { } face && !faces.Contains(face))
                    faces.Add(face);
            }
        }

        if (faces.Count == 0)
            throw new PdfRenderException("No usable font was found on this machine: none of " + string.Join(", ", LayoutDefaults.FontFallbacks) + " is installed with TrueType outlines.");

        cascade = [.. faces];
        _cascades[key] = cascade;
        return cascade;
    }

    public EmbeddedFont Embed(FontFace face)
    {
        if (!_embedded.TryGetValue(face, out var embedded))
        {
            embedded = new EmbeddedFont(face.Load(), "F" + (_embedded.Count + 1), _file.Allocate());
            _embedded[face] = embedded;
        }

        return embedded;
    }

    /// <summary>Writes every embedded font and returns the /Font resource dictionary naming them.</summary>
    public PdfDictionary WriteFonts()
    {
        var fonts = new PdfDictionary();
        foreach (var embedded in _embedded.Values)
        {
            embedded.Write(_file);
            fonts.Set(embedded.ResourceName, embedded.Reference);
        }

        return fonts;
    }

    /// <summary>
    ///     Writes every embedded font and the shared resources, with the images' XObjects and the graphics states (the
    ///     watermarks' opacities) and the colour spaces (spot colours, the ICC-based RGB) when there are any.
    /// </summary>
    public void Finish(DocumentImages images, PdfDictionary? graphicsStates, PdfDictionary? colourSpaces = null)
    {
        var resources = new PdfDictionary().Set("Font", WriteFonts());
        if (images.Count > 0)
            resources.Set("XObject", images.Resources());
        if (graphicsStates is not null)
            resources.Set("ExtGState", graphicsStates);
        if (colourSpaces is not null)
            resources.Set("ColorSpace", colourSpaces);
        _file.Write(Resources, resources);
    }
}
