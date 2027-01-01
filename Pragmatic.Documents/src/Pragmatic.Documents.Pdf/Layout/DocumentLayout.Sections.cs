using System.Globalization;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     Sections and what is numbered by them: where each section starts, the page labels and the <c>/PageLabels</c> tree a
///     viewer reads them from, and the fields whose value depends on the page a line lands on.
/// </summary>
internal sealed partial class DocumentLayout
{
    /// <summary>The number of each section's first page, in order.</summary>
    private readonly List<int> _sectionFirstPages = [];

    /// <summary>The label ranges: the first page of each labelled section and its label, in order. A section without one continues the range before.</summary>
    private readonly List<(int FirstPage, PageLabel Label)> _labelRanges = [];

    private string? _title;
    private string? _author;

    /// <summary>Records that a section starts on the page just opened, and its label when it sets one.</summary>
    private void BeginSection(DocumentPage section, int firstPage)
    {
        _sectionFirstPages.Add(firstPage);
        if (section.PageLabel is not { } label)
            return;
        if (label.Start < 1)
            throw new PdfRenderException($"A page label starts at 1 or more: section {_sectionFirstPages.Count} asks for {label.Start}.");
        _labelRanges.Add((firstPage, label));
    }

    /// <summary>The index of the section <paramref name="page" /> is in.</summary>
    private int SectionOf(int page)
    {
        var index = _sectionFirstPages.BinarySearch(page);
        return index >= 0 ? index : ~index - 1;
    }

    /// <summary>The page's number within its section, from 1, and the section's page count, known once the document is laid out.</summary>
    private (int Page, int Count) SectionPosition(int page)
    {
        var section = SectionOf(page);
        var first = _sectionFirstPages[section];
        var next = section + 1 < _sectionFirstPages.Count ? _sectionFirstPages[section + 1] : _pageCount + 1;
        return (page - first + 1, next - first);
    }

    /// <summary>The label <paramref name="page" /> shows; null when no section before it sets one, and its number is then plain.</summary>
    private string? LabelOf(int page)
    {
        for (var i = _labelRanges.Count - 1; i >= 0; i--)
        {
            var (first, label) = _labelRanges[i];
            if (first <= page)
                return label.Format(page - first);
        }

        return null;
    }

    /// <summary>The text a page field shows for <paramref name="page" />: its label, or its number.</summary>
    private string PageText(int page) => LabelOf(page) ?? page.ToString(_options.Culture ?? CultureInfo.InvariantCulture);

    /// <summary>
    ///     The number tree of ISO 32000-2 §12.4.2: one range per labelled section, keyed by its first page from 0; when the
    ///     first labelled section is not the first, the pages before it get a decimal range of their own, as they are shown.
    /// </summary>
    private PdfDictionary PageLabels()
    {
        var nums = new PdfArray();
        if (_labelRanges[0].FirstPage > 1)
            nums.Add(0).Add(new PdfDictionary().Set("S", "D"));
        foreach (var (first, label) in _labelRanges)
        {
            var range = new PdfDictionary();
            var style = label.Style switch
            {
                PageLabelStyle.Decimal => "D",
                PageLabelStyle.LowerRoman => "r",
                PageLabelStyle.UpperRoman => "R",
                PageLabelStyle.LowerAlpha => "a",
                PageLabelStyle.UpperAlpha => "A",
                _ => null,
            };
            if (style is not null)
                range.Set("S", style);
            if (!string.IsNullOrEmpty(label.Prefix))
                range.SetText("P", label.Prefix);
            if (label.Start != 1)
                range.Set("St", label.Start);
            nums.Add(first - 1).Add(range);
        }

        return new PdfDictionary().Set("Nums", nums);
    }

    /// <summary>
    ///     A page field in the body, where the line is not placed yet: it lands on this page or the next, so it gets room for
    ///     the wider of the two values, right-aligned; a count gets room for three digits, its value at the left.
    /// </summary>
    private InlineItem LateFieldItem(FieldType type, FieldContext fields, TextStyle style)
    {
        switch (type)
        {
            case FieldType.NumPages:
                return _shaper.ShapeLate(new LateField(LateFieldKind.PageCount, AlignLeft: true), "999", style);
            case FieldType.SectionPages:
                return _shaper.ShapeLate(new LateField(LateFieldKind.SectionPageCount, AlignLeft: true), "999", style);
            case FieldType.SectionPage:
                return _shaper.ShapeLate(new LateField(LateFieldKind.SectionPage), Nines(fields.SectionPage + 1), style);
            default:
                var late = new LateField(LateFieldKind.Page);
                var here = _shaper.ShapeLate(late, LabelOf(fields.Page) ?? Nines(fields.Page), style);
                var next = _shaper.ShapeLate(late, LabelOf(fields.Page + 1) ?? Nines(fields.Page + 1), style);
                return next.Width > here.Width ? next : here;
        }

        // The widest a number of as many digits is: one nine for every digit.
        static string Nines(int number) => new('9', number.ToString(CultureInfo.InvariantCulture).Length);
    }
}
