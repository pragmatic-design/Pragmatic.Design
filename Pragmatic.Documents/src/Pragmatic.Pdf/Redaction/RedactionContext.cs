using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     What the walk of one page's content, and of the forms it draws, shares: the areas, where new objects go, what was
///     removed. Without an update it checks instead of redacting: what it would have removed it reports as left over, and
///     content inside an overlay this library drew is not looked at.
/// </summary>
internal sealed class RedactionContext(PdfDocumentReader reader, PdfIncrementalUpdate? update, bool removeHiddenLayers)
{
    /// <summary>The marked-content tag of an overlay, which the check passes over: the fill and the text it draws are meant to be there.</summary>
    public const string OverlayTag = "PragmaticRedactionOverlay";

    private OptionalContent? _layers;

    public PdfDocumentReader Reader { get; } = reader;

    /// <summary>Where redacted images and forms are written; null when checking.</summary>
    public PdfIncrementalUpdate? Update { get; } = update;

    public bool Checking => Update is null;

    /// <summary>The areas of the page being walked.</summary>
    public IReadOnlyList<PdfRedactionArea> Areas { get; private set; } = [];

    /// <summary>The page being walked, from 1.</summary>
    public int Page { get; private set; }

    /// <summary>The optional content the document opens with, when hidden layers are removed; null otherwise.</summary>
    public OptionalContent? Layers => removeHiddenLayers ? _layers ??= OptionalContent.Of(Reader) : null;

    /// <summary>The marked-content identifiers of the page whose content lost a glyph, so the structure tree's text for them goes too.</summary>
    public HashSet<int> Mcids { get; } = [];

    public List<string> Leftovers { get; } = [];

    public int Glyphs { get; set; }

    public int ImagesRedacted { get; set; }

    public int ImagesRemoved { get; set; }

    public int Subpaths { get; set; }

    public int Forms { get; set; }

    /// <summary>Makes <paramref name="page" /> the page walked next, with its areas.</summary>
    public void BeginPage(int page, IReadOnlyList<PdfRedactionArea> areas)
    {
        Page = page;
        Areas = areas;
        Mcids.Clear();
    }

    /// <summary>The area taking a glyph with this box, or null.</summary>
    public PdfRedactionArea? TakingGlyph(in PdfRectangle box)
    {
        foreach (var area in Areas)
        {
            if (RedactionGeometry.TakesGlyph(area.Bounds, box))
                return area;
        }

        return null;
    }

    /// <summary>Whether any area overlaps <paramref name="box" />.</summary>
    public bool Overlapping(in PdfRectangle box)
    {
        foreach (var area in Areas)
        {
            if (RedactionGeometry.Overlaps(area.Bounds, box))
                return true;
        }

        return false;
    }

    /// <summary>Whether an area holds all of <paramref name="box" />.</summary>
    public bool Holding(in PdfRectangle box)
    {
        foreach (var area in Areas)
        {
            if (RedactionGeometry.Inside(area.Bounds, box))
                return true;
        }

        return false;
    }

    public void Leftover(string what) => Leftovers.Add($"page {Page}: {what}");
}
