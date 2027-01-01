using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     The appearance streams of form fields (ISO 32000-1 §12.7.3.3): a form XObject the size of the widget, with the background
///     and border its <c>/MK</c> asks for, and the value drawn in an embedded font at the size the default appearance asks for,
///     or sized to the box when it asks for 0. A multi-line field wraps at the box's width; a single line too wide for an
///     auto-sized box shrinks. A check box gets a vector check mark. The fonts are written once, by <see cref="Finish" />.
/// </summary>
internal sealed partial class FieldAppearances(PdfEditSession session, string? fontFamily)
{
    private const double Padding = 2;
    private const double LineHeight = 1.2;
    private const double Ascent = 0.9;
    private const double CapHeight = 0.7;
    private const double AutoMultilineSize = 12;

    private readonly StampText _text = new(session.Update, "PragmaticFieldFont");

    /// <summary>A text or combo box's appearance showing <paramref name="value" />.</summary>
    public PdfReference Text(PdfDictionary widget, PdfRectangle rect, string value, DefaultAppearance da, int quadding, bool multiline)
    {
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);
        using var content = new ContentStreamBuilder(512);
        var border = Frame(content, widget, width, height, background: null);
        var padding = border + Padding;
        var available = Math.Max(1, width - 2 * padding);
        var size = da.Size;
        List<StampLine> lines;
        if (multiline)
        {
            if (size <= 0)
                size = AutoMultilineSize;
            lines = Wrap(value, size, available);
        }
        else
        {
            var line = value.ReplaceLineEndings(" ");
            var auto = size <= 0;
            if (auto)
                size = Math.Clamp((height - 2 * padding) / LineHeight, 4, 48);
            lines = _text.Shape(line, fontFamily, size);
            if (auto && lines[0].Width > available)
            {
                size = Math.Max(4, size * available / lines[0].Width);
                lines = _text.Shape(line, fontFamily, size);
            }
        }

        content.BeginMarkedContent("Tx");
        content.SaveState();
        content.Rectangle(border, border, width - 2 * border, height - 2 * border);
        content.Clip();
        content.SetFillColor(da.R, da.G, da.B);
        content.BeginText();
        for (var i = 0; i < lines.Count; i++)
        {
            var x = quadding switch
            {
                1 => (width - lines[i].Width) / 2,
                2 => width - padding - lines[i].Width,
                _ => padding,
            };
            var y = multiline ? height - padding - (Ascent + i * LineHeight) * size : (height - CapHeight * size) / 2;
            content.SetTextPosition(x, y);
            Show(content, lines[i], size);
        }

        content.EndText();
        content.RestoreState();
        content.EndMarkedContent();
        return Write(content, width, height, StampText.Resources(lines));
    }

    /// <summary>
    ///     A comb field's appearance: the box split into <paramref name="cells" /> equal cells, a character centred in each from
    ///     the left, and the lines between the cells in the border's colour when the widget has a border.
    /// </summary>
    public PdfReference Comb(PdfDictionary widget, PdfRectangle rect, string value, DefaultAppearance da, int cells)
    {
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);
        var cell = width / cells;
        using var content = new ContentStreamBuilder(512);
        var border = Frame(content, widget, width, height, background: null);
        if (border > 0)
        {
            // The frame left the stroke colour and width of the border set.
            for (var i = 1; i < cells; i++)
            {
                content.MoveTo(cell * i, 0);
                content.LineTo(cell * i, height);
            }

            content.Stroke();
        }

        var size = da.Size > 0 ? da.Size : Math.Clamp(Math.Min((height - 2 * (border + Padding)) / LineHeight, cell - 2 * Padding), 4, 48);
        var all = new List<StampLine>();
        content.BeginMarkedContent("Tx");
        content.SaveState();
        content.Rectangle(border, border, width - 2 * border, height - 2 * border);
        content.Clip();
        content.SetFillColor(da.R, da.G, da.B);
        content.BeginText();
        var characters = System.Globalization.StringInfo.GetTextElementEnumerator(value.ReplaceLineEndings(" "));
        for (var i = 0; i < cells && characters.MoveNext(); i++)
        {
            var line = _text.Shape(characters.GetTextElement(), fontFamily, size)[0];
            all.Add(line);
            content.SetTextPosition(cell * i + (cell - line.Width) / 2, (height - CapHeight * size) / 2);
            Show(content, line, size);
        }

        content.EndText();
        content.RestoreState();
        content.EndMarkedContent();
        return Write(content, width, height, StampText.Resources(all));
    }

    /// <summary>
    ///     A signature's appearance with an image: the image at the left, as tall as the box allows and at most two fifths of
    ///     its width, its proportions kept; the lines wrapped in the rest. With no text the image is centred in the whole box.
    /// </summary>
    public PdfReference Signature(PdfDictionary widget, PdfRectangle rect, string text, PdfImage image, DefaultAppearance da)
    {
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);
        using var content = new ContentStreamBuilder(512);
        var border = Frame(content, widget, width, height, background: null);
        var padding = border + Padding;
        var innerWidth = Math.Max(1, width - 2 * padding);
        var innerHeight = Math.Max(1, height - 2 * padding);
        var hasText = text.Length > 0;
        var ratio = image.Width / (double)image.Height;
        var imageHeight = Math.Min(innerHeight, (hasText ? innerWidth * 0.4 : innerWidth) / ratio);
        var imageWidth = imageHeight * ratio;
        var imageX = hasText ? padding : (width - imageWidth) / 2;
        content.DrawImage("Im0", imageX, (height - imageHeight) / 2, imageWidth, imageHeight);

        List<StampLine> lines = [];
        if (hasText)
        {
            var textX = padding + imageWidth + Padding;
            lines = Wrap(text, da.Size, Math.Max(1, width - padding - textX));
            content.SaveState();
            content.Rectangle(border, border, width - 2 * border, height - 2 * border);
            content.Clip();
            content.SetFillColor(da.R, da.G, da.B);
            content.BeginText();
            for (var i = 0; i < lines.Count; i++)
            {
                content.SetTextPosition(textX, height - padding - (Ascent + i * LineHeight) * da.Size);
                Show(content, lines[i], da.Size);
            }

            content.EndText();
            content.RestoreState();
        }

        var resources = new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im0", image.Write(session.Update)));
        if (lines.Count > 0)
            resources.Set("Font", StampText.Resources(lines));
        return session.Update.AddStream(new PdfDictionary()
            .Set("Type", "XObject")
            .Set("Subtype", "Form")
            .Set("BBox", PdfArray.OfNumbers(0, 0, width, height))
            .Set("Resources", resources), content.Written.ToArray());
    }

    /// <summary>A list box's appearance: its options from the top, the one chosen on a highlight.</summary>
    public PdfReference List(PdfDictionary widget, PdfRectangle rect, IReadOnlyList<string> options, string? chosen, DefaultAppearance da)
    {
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);
        var size = da.Size > 0 ? da.Size : AutoMultilineSize;
        using var content = new ContentStreamBuilder(512);
        var border = Frame(content, widget, width, height, background: null);
        var padding = border + Padding;
        var all = new List<StampLine>(options.Count);

        content.BeginMarkedContent("Tx");
        content.SaveState();
        content.Rectangle(border, border, width - 2 * border, height - 2 * border);
        content.Clip();
        for (var i = 0; i < options.Count; i++)
        {
            var top = height - border - i * size * LineHeight;
            if (top < 0)
                break; // the rest is below the box
            var lines = _text.Shape(options[i].ReplaceLineEndings(" "), fontFamily, size);
            all.AddRange(lines);
            var selected = string.Equals(options[i], chosen, StringComparison.Ordinal);
            if (selected)
            {
                // The highlight viewers draw for a selected row.
                content.SetFillColor(0.6, 0.75, 0.85);
                content.Rectangle(border, top - size * LineHeight, width - 2 * border, size * LineHeight);
                content.Fill();
            }

            content.SetFillColor(da.R, da.G, da.B);
            content.BeginText();
            content.SetTextPosition(padding, top - Ascent * size - (LineHeight - 1) * size / 2);
            Show(content, lines[0], size);
            content.EndText();
        }

        content.RestoreState();
        content.EndMarkedContent();
        return Write(content, width, height, StampText.Resources(all));
    }

    /// <summary>Writes the fonts the appearances used, subset to the glyphs drawn; call once, after the last appearance.</summary>
    public void Finish() => _text.Finish();

    /// <summary>The paragraphs of <paramref name="value" />, each broken into lines at spaces to fit <paramref name="width" />.</summary>
    private List<StampLine> Wrap(string value, double size, double width)
    {
        var space = _text.Shape(" ", fontFamily, size)[0].Width;
        var lines = new List<StampLine>();
        foreach (var paragraph in value.ReplaceLineEndings("\n").Split('\n'))
        {
            var words = paragraph.Split(' ');
            var start = 0;
            var used = 0.0;
            for (var i = 0; i < words.Length; i++)
            {
                var word = _text.Shape(words[i], fontFamily, size)[0].Width;
                if (i > start && used + space + word > width)
                {
                    lines.Add(_text.Shape(string.Join(' ', words, start, i - start), fontFamily, size)[0]);
                    start = i;
                    used = word;
                }
                else
                {
                    used += (i > start ? space : 0) + word;
                }
            }

            lines.Add(_text.Shape(string.Join(' ', words, start, words.Length - start), fontFamily, size)[0]);
        }

        return lines;
    }

    private static void Show(ContentStreamBuilder content, StampLine line, double size)
    {
        foreach (var run in line.Runs)
        {
            content.SetFont(run.Font.ResourceName, size);
            content.ShowGlyphs(run.Glyphs, run.Adjustments);
        }
    }

    /// <summary>Paints the background and border the widget's <c>/MK</c> asks for, or the gray given; returns the border width.</summary>
    private double Frame(ContentStreamBuilder content, PdfDictionary widget, double width, double height, double? background)
    {
        var mk = session.Get<PdfDictionary>(widget, "MK");
        if (MarkColor(mk, "BG") is { } bg)
        {
            content.SetFillColor(bg.R, bg.G, bg.B);
            content.Rectangle(0, 0, width, height);
            content.Fill();
        }
        else if (background is { } gray)
        {
            content.SetFillGray(gray);
            content.Rectangle(0, 0, width, height);
            content.Fill();
        }

        var borderWidth = session.Get<PdfNumber>(session.Get<PdfDictionary>(widget, "BS"), "W") is { } w && double.IsFinite(w.Value)
            ? Math.Clamp(w.Value, 0, Math.Min(width, height) / 4)
            : 1;
        if (MarkColor(mk, "BC") is not { } border || borderWidth <= 0)
            return 0;
        content.SetStrokeColor(border.R, border.G, border.B);
        content.SetLineWidth(borderWidth);
        content.Rectangle(borderWidth / 2, borderWidth / 2, width - borderWidth, height - borderWidth);
        content.Stroke();
        return borderWidth;
    }

    /// <summary>The colour an <c>/MK</c> entry gives: gray, RGB or CMYK by its length; null when absent or empty.</summary>
    private (double R, double G, double B)? MarkColor(PdfDictionary? mk, string key)
    {
        if (session.Get<PdfArray>(mk, key) is not { Count: 1 or 3 or 4 } array)
            return null;
        Span<double> v = stackalloc double[array.Count];
        for (var i = 0; i < v.Length; i++)
            v[i] = session.Resolve(array[i]) is PdfNumber n && double.IsFinite(n.Value) ? Math.Clamp(n.Value, 0, 1) : 0;
        return v.Length switch
        {
            1 => (v[0], v[0], v[0]),
            3 => (v[0], v[1], v[2]),
            _ => ((1 - v[0]) * (1 - v[3]), (1 - v[1]) * (1 - v[3]), (1 - v[2]) * (1 - v[3])),
        };
    }

    private PdfReference Write(ContentStreamBuilder content, double width, double height, PdfDictionary? fonts)
    {
        var dictionary = new PdfDictionary()
            .Set("Type", "XObject")
            .Set("Subtype", "Form")
            .Set("BBox", PdfArray.OfNumbers(0, 0, width, height));
        if (fonts is { Count: > 0 })
            dictionary.Set("Resources", new PdfDictionary().Set("Font", fonts));
        return session.Update.AddStream(dictionary, content.Written.ToArray());
    }
}
