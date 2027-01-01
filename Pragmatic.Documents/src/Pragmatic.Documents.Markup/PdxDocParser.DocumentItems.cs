using System.Globalization;
using System.Xml.Linq;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templates;
using Pragmatic.Documents.Templating;
using Pragmatic.Documents.Templates.Nodes;

namespace Pragmatic.Documents.Markup;

/// <summary>
///     The markup for what a document carries besides its content: pagination attributes on a block, <c>&lt;field&gt;</c>,
///     <c>&lt;watermark&gt;</c> on the document or a page, a page's label, and <c>&lt;attachment&gt;</c>. A value that is not
///     one is refused, not read as the default.
/// </summary>
public static partial class PdxDocParser
{
    /// <summary>The pagination attributes a block element takes.</summary>
    private static readonly string[] PaginationAttributes = ["keep-together", "keep-with-next", "page-break-before", "orphans", "widows"];

    /// <summary>The elements that take the pagination attributes: the blocks that can move or break.</summary>
    private static bool TakesPagination(string element) => element is "text" or "heading" or "paragraph" or "image" or "table" or "list" or "hr" or "container" or "barcode" or "field";

    /// <summary>The attributes of <c>&lt;page&gt;</c>.</summary>
    private static readonly string[] PageAttributes = ["label-style", "label-prefix", "label-start"];

    /// <summary>The elements of <c>&lt;document&gt;</c> that are not content.</summary>
    private static bool IsDocumentItem(XElement element) => element.Name.LocalName is "watermark" or "attachment";

    /// <summary>The style the pagination attributes set; null when there are none.</summary>
    private static NodeStyle? ParsePagination(XElement el)
    {
        var keepTogether = StrictBool(el, "keep-together");
        var keepWithNext = StrictBool(el, "keep-with-next");
        var pageBreakBefore = StrictBool(el, "page-break-before");
        var orphans = StrictInt(el, "orphans", 1);
        var widows = StrictInt(el, "widows", 1);
        if (keepTogether is null && keepWithNext is null && pageBreakBefore is null && orphans is null && widows is null)
            return null;
        return new NodeStyle { KeepTogether = keepTogether, KeepWithNext = keepWithNext, PageBreakBefore = pageBreakBefore, Orphans = orphans, Widows = widows };
    }

    private static FieldTemplate ParseField(XElement el, TemplateDirectives? directives) => new()
    {
        Type = Attr(el, "type")?.ToLowerInvariant() switch
        {
            "page" => FieldType.Page,
            "num-pages" => FieldType.NumPages,
            "date" => FieldType.Date,
            "time" => FieldType.Time,
            "file-name" => FieldType.FileName,
            "section-page" => FieldType.SectionPage,
            "section-pages" => FieldType.SectionPages,
            "title" => FieldType.Title,
            "author" => FieldType.Author,
            null => throw new MarkupParseException("<field> requires a 'type' attribute."),
            var other => throw new MarkupParseException($"<field type=\"{other}\"> is not a field. Known: page, num-pages, date, time, file-name, section-page, section-pages, title, author."),
        },
        Format = Attr(el, "format"),
        Directives = directives,
    };

    /// <summary>The <c>&lt;watermark&gt;</c> among <paramref name="parent" />'s children; null when there is none, refused when there are two.</summary>
    private static Watermark? ParseWatermark(XElement parent)
    {
        var elements = parent.Elements().Where(e => e.Name.LocalName == "watermark").ToList();
        if (elements.Count == 0)
            return null;
        if (elements.Count > 1)
            throw new MarkupParseException($"<{parent.Name.LocalName}> has {elements.Count} <watermark> elements: it takes one.");

        var el = elements[0];
        MarkupVocabulary.RequireKnownAttributes(el, "text", "image", "opacity", "rotation", "anchor", "size", "color", "layer");
        if (el.HasElements)
            throw MarkupVocabulary.UnknownElement(el.Elements().First(), "<watermark>");
        var text = Attr(el, "text");
        var image = Attr(el, "image");
        if (text is null == image is null)
            throw new MarkupParseException("<watermark> takes exactly one of 'text' and 'image'.");

        var defaults = new Watermark();
        return new Watermark
        {
            Text = text,
            Image = image,
            Opacity = StrictDouble(el, "opacity") ?? defaults.Opacity,
            Rotation = StrictDouble(el, "rotation") ?? defaults.Rotation,
            Size = StrictDouble(el, "size"),
            Color = Attr(el, "color"),
            Anchor = Attr(el, "anchor")?.ToLowerInvariant() switch
            {
                null or "center" => WatermarkAnchor.Center,
                "top" => WatermarkAnchor.Top,
                "bottom" => WatermarkAnchor.Bottom,
                "left" => WatermarkAnchor.Left,
                "right" => WatermarkAnchor.Right,
                "top-left" => WatermarkAnchor.TopLeft,
                "top-right" => WatermarkAnchor.TopRight,
                "bottom-left" => WatermarkAnchor.BottomLeft,
                "bottom-right" => WatermarkAnchor.BottomRight,
                var other => throw new MarkupParseException($"<watermark anchor=\"{other}\"> is not an anchor. Known: center, top, bottom, left, right, top-left, top-right, bottom-left, bottom-right."),
            },
            Layer = Attr(el, "layer")?.ToLowerInvariant() switch
            {
                null or "behind" => WatermarkLayer.BehindContent,
                "over" => WatermarkLayer.OverContent,
                var other => throw new MarkupParseException($"<watermark layer=\"{other}\"> is not a layer. Known: behind, over."),
            },
        };
    }

    /// <summary>The label a <c>&lt;page&gt;</c>'s attributes set; null when it sets none.</summary>
    private static PageLabel? ParsePageLabel(XElement page)
    {
        var style = Attr(page, "label-style");
        var prefix = Attr(page, "label-prefix");
        var start = StrictInt(page, "label-start", 1);
        if (style is null && prefix is null && start is null)
            return null;
        return new PageLabel
        {
            Style = style?.ToLowerInvariant() switch
            {
                null or "decimal" => PageLabelStyle.Decimal,
                "lower-roman" => PageLabelStyle.LowerRoman,
                "upper-roman" => PageLabelStyle.UpperRoman,
                "lower-alpha" => PageLabelStyle.LowerAlpha,
                "upper-alpha" => PageLabelStyle.UpperAlpha,
                "none" => PageLabelStyle.None,
                var other => throw new MarkupParseException($"<page label-style=\"{other}\"> is not a label style. Known: decimal, lower-roman, upper-roman, lower-alpha, upper-alpha, none."),
            },
            Prefix = prefix,
            Start = start ?? 1,
        };
    }

    private static List<AttachmentTemplate> ParseAttachments(XElement root)
    {
        var attachments = new List<AttachmentTemplate>();
        foreach (var el in root.Elements().Where(e => e.Name.LocalName == "attachment"))
        {
            MarkupVocabulary.RequireKnownAttributes(el, "name", "mime", "source", "content", "description", "relationship");
            if (el.HasElements)
                throw MarkupVocabulary.UnknownElement(el.Elements().First(), "<attachment>");
            var source = Attr(el, "source");
            var content = Attr(el, "content");
            if (source is null == content is null)
                throw new MarkupParseException("<attachment> takes exactly one of 'source' (a data path) and 'content' (text).");
            attachments.Add(new AttachmentTemplate
            {
                FileName = Attr(el, "name") ?? throw new MarkupParseException("<attachment> requires a 'name' attribute."),
                MimeType = Attr(el, "mime") ?? "application/octet-stream",
                Source = source,
                Content = content,
                Description = Attr(el, "description"),
                Relationship = Attr(el, "relationship")?.ToLowerInvariant() switch
                {
                    null or "unspecified" => AttachmentRelationship.Unspecified,
                    "source" => AttachmentRelationship.Source,
                    "data" => AttachmentRelationship.Data,
                    "alternative" => AttachmentRelationship.Alternative,
                    "supplement" => AttachmentRelationship.Supplement,
                    var other => throw new MarkupParseException($"<attachment relationship=\"{other}\"> is not a relationship. Known: unspecified, source, data, alternative, supplement."),
                },
            });
        }

        return attachments;
    }

    private static bool? StrictBool(XElement el, string name) => Attr(el, name)?.ToLowerInvariant() switch
    {
        null => null,
        "true" or "1" => true,
        "false" or "0" => false,
        var other => throw new MarkupParseException($"<{el.Name.LocalName} {name}=\"{other}\"> is not true or false."),
    };

    private static int? StrictInt(XElement el, string name, int minimum)
    {
        if (Attr(el, name) is not { } text)
            return null;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < minimum)
            throw new MarkupParseException($"<{el.Name.LocalName} {name}=\"{text}\"> is not a whole number of at least {minimum}.");
        return value;
    }

    private static double? StrictDouble(XElement el, string name)
    {
        if (Attr(el, name) is not { } text)
            return null;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new MarkupParseException($"<{el.Name.LocalName} {name}=\"{text}\"> is not a number.");
        return value;
    }
}
