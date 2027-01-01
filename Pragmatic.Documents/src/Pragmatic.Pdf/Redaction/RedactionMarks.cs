using System.Globalization;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     Areas to redact marked as redaction annotations (ISO 32000-1 §12.5.6.23), which other tools show and apply too: the
///     area as the rectangle and its quadrilateral, the fill as the interior colour, the overlay text and its colour. Marks
///     another tool made are read the same way, each quadrilateral an area.
/// </summary>
internal static class RedactionMarks
{
    private const int FlagPrint = 4;

    public static void Add(PdfEditSession session, IReadOnlyList<PdfRedactionArea> areas)
    {
        var count = session.Pages.Count;
        foreach (var area in areas)
        {
            ArgumentNullException.ThrowIfNull(area, nameof(areas));
            if (area.Page < 1 || area.Page > count)
                throw new ArgumentOutOfRangeException(nameof(areas), area.Page, $"The document has {count} pages.");
            var b = area.Bounds;
            if (!double.IsFinite(b.Left) || !double.IsFinite(b.Bottom) || !double.IsFinite(b.Right) || !double.IsFinite(b.Top) || !(b.Width > 0) || !(b.Height > 0))
                throw new ArgumentException($"An area to redact needs a finite size, not {b}.", nameof(areas));
        }

        var lists = new Dictionary<int, PdfArray>();
        foreach (var area in areas)
        {
            var page = session.Pages[area.Page - 1];
            if (!lists.TryGetValue(area.Page, out var annots))
            {
                annots = new PdfArray();
                if (session.Get<PdfArray>(page.Dictionary, "Annots") is { } existing)
                {
                    for (var i = 0; i < existing.Count; i++)
                        annots.Add(existing[i]);
                }

                lists[area.Page] = annots;
            }

            annots.Add(session.Update.Add(Dictionary(area, page)));
        }

        foreach (var (number, annots) in lists)
        {
            var page = session.Pages[number - 1];
            page.Dictionary.Set("Annots", annots);
            session.Changed(page);
        }
    }

    /// <summary>The areas every page's redaction annotations mark, in page order.</summary>
    public static List<PdfRedactionArea> Read(PdfEditSession session)
    {
        var areas = new List<PdfRedactionArea>();
        for (var p = 0; p < session.Pages.Count; p++)
        {
            if (session.Get<PdfArray>(session.Pages[p].Dictionary, "Annots") is not { } annots)
                continue;
            for (var a = 0; a < annots.Count; a++)
            {
                if (session.Resolve(annots[a]) is PdfDictionary annotation && IsMark(session, annotation))
                    AddAreas(session, annotation, p + 1, areas);
            }
        }

        return areas;
    }

    public static bool IsMark(PdfEditSession session, PdfDictionary annotation) => session.Get<PdfName>(annotation, "Subtype")?.Value == "Redact";

    private static PdfDictionary Dictionary(PdfRedactionArea area, PdfPageEntry page)
    {
        var r = area.Bounds;
        var dictionary = new PdfDictionary()
            .Set("Type", "Annot")
            .Set("Subtype", "Redact")
            .Set("Rect", PdfArray.OfNumbers(r.Left, r.Bottom, r.Right, r.Top))
            .Set("QuadPoints", PdfArray.OfNumbers(r.Left, r.Top, r.Right, r.Top, r.Left, r.Bottom, r.Right, r.Bottom))
            .Set("P", page.Reference)
            .Set("F", FlagPrint)
            .Set("C", PdfArray.OfNumbers(1, 0, 0)); // the outline a viewer shows the mark with before it is applied
        if (area.Fill is { } fill)
            dictionary.Set("IC", PdfArray.OfNumbers(fill.R, fill.G, fill.B));
        if (area.OverlayText is { } text)
        {
            var c = area.OverlayTextColor;
            dictionary.SetText("OverlayText", text)
                .Set("DA", new PdfString(System.Text.Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"/Helv 0 Tf {c.R:0.###} {c.G:0.###} {c.B:0.###} rg"))));
        }

        return dictionary;
    }

    private static void AddAreas(PdfEditSession session, PdfDictionary annotation, int page, List<PdfRedactionArea> areas)
    {
        var fill = Colour(session, session.Get<PdfArray>(annotation, "IC"));
        var text = session.Get<PdfString>(annotation, "OverlayText") is { } overlay ? PdfTextString.Decode(overlay.Bytes.Span) : null;
        var textColor = TextColour(session.Get<PdfString>(annotation, "DA")) ?? new PdfColor(255, 255, 255);
        var numbers = Numbers(session, session.Get<PdfArray>(annotation, "QuadPoints"));
        var bounds = new List<PdfRectangle>();
        for (var i = 0; i + 8 <= numbers.Count; i += 8)
        {
            var quad = numbers.GetRange(i, 8);
            bounds.Add(new PdfRectangle(Min(quad, 0), Min(quad, 1), Max(quad, 0), Max(quad, 1)));
        }

        if (bounds.Count == 0 && Numbers(session, session.Get<PdfArray>(annotation, "Rect")) is { Count: 4 } rect)
            bounds.Add(PdfRectangle.FromCorners(rect[0], rect[1], rect[2], rect[3]));
        foreach (var b in bounds)
        {
            if (b.Width > 0 && b.Height > 0)
                areas.Add(new PdfRedactionArea(page, b) { Fill = fill, OverlayText = text, OverlayTextColor = textColor });
        }
    }

    private static List<double> Numbers(PdfEditSession session, PdfArray? array)
    {
        var numbers = new List<double>();
        for (var i = 0; array is not null && i < array.Count; i++)
        {
            if (session.Resolve(array[i]) is PdfNumber n && double.IsFinite(n.Value))
                numbers.Add(n.Value);
        }

        return numbers;
    }

    private static double Min(List<double> quad, int axis) => Math.Min(Math.Min(quad[axis], quad[axis + 2]), Math.Min(quad[axis + 4], quad[axis + 6]));

    private static double Max(List<double> quad, int axis) => Math.Max(Math.Max(quad[axis], quad[axis + 2]), Math.Max(quad[axis + 4], quad[axis + 6]));

    /// <summary>An interior colour: gray, RGB or CMYK components from 0 to 1; none when absent or empty, which leaves the area unpainted.</summary>
    private static PdfColor? Colour(PdfEditSession session, PdfArray? array)
    {
        var c = Numbers(session, array);
        static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return c.Count switch
        {
            1 => new PdfColor(B(c[0]), B(c[0]), B(c[0])),
            3 => new PdfColor(B(c[0]), B(c[1]), B(c[2])),
            4 => new PdfColor(B((1 - c[0]) * (1 - c[3])), B((1 - c[1]) * (1 - c[3])), B((1 - c[2]) * (1 - c[3]))),
            _ => null,
        };
    }

    /// <summary>The fill colour an appearance string sets last with <c>rg</c> or <c>g</c>; null when it sets none.</summary>
    private static PdfColor? TextColour(PdfString? appearance)
    {
        if (appearance is null)
            return null;
        var tokens = System.Text.Encoding.ASCII.GetString(appearance.Bytes.Span).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        PdfColor? colour = null;
        for (var i = 0; i < tokens.Length; i++)
        {
            static bool N(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
            if (tokens[i] == "rg" && i >= 3 && N(tokens[i - 3], out var r) && N(tokens[i - 2], out var g) && N(tokens[i - 1], out var b))
                colour = new PdfColor(B(r), B(g), B(b));
            else if (tokens[i] == "g" && i >= 1 && N(tokens[i - 1], out var gray))
                colour = new PdfColor(B(gray), B(gray), B(gray));
        }

        return colour;
    }
}
