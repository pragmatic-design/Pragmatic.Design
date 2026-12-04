using System.Text;
using System.Xml;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     Reads an SVG file into a tree of <see cref="SvgElement" />s: the elements of the SVG namespace, an element of any
///     other namespace dropped with everything inside it, and the text of every <c>style</c> element.
/// </summary>
/// <remarks>
///     Nothing outside the bytes is read: the reader has no resolver, so an external entity or DTD is never fetched. An
///     internal entity is expanded, up to a million characters in all, so a file of nested entities cannot grow without
///     bound.
/// </remarks>
internal static class SvgXmlReader
{
    public const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string XLinkNamespace = "http://www.w3.org/1999/xlink";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    /// <exception cref="ImageDecodeException">The bytes are not well-formed XML, or the root is not an SVG <c>svg</c> element.</exception>
    public static (SvgElement Root, List<string> StyleSheets) Read(ReadOnlySpan<byte> data)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            MaxCharactersFromEntities = 1_000_000,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };

        try
        {
            if (CodePage(data) is { } encoding)
            {
                using var text = new StringReader(encoding.GetString(data));
                using var decoded = XmlReader.Create(text, settings);
                return Read(decoded);
            }

            using var stream = new MemoryStream(data.ToArray(), writable: false);
            using var reader = XmlReader.Create(stream, settings);
            return Read(reader);
        }
        catch (XmlException e)
        {
            throw new ImageDecodeException($"SVG is not well-formed XML: {e.Message}", e);
        }
    }

    private static (SvgElement Root, List<string> StyleSheets) Read(XmlReader reader)
    {
        SvgElement? root = null;
        SvgElement? current = null;
        var sheets = new List<string>();
        StringBuilder? style = null;
        // Elements of another namespace, and what is inside them, are skipped: how deep inside one the reader is.
        var foreign = 0;

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                {
                    var empty = reader.IsEmptyElement;
                    if (foreign > 0 || reader.NamespaceURI != SvgNamespace)
                    {
                        if (root is null)
                            throw new ImageDecodeException("SVG: the root element is not in the SVG namespace.");
                        if (!empty)
                            foreign++;
                        break;
                    }

                    var element = new SvgElement(reader.LocalName, current);
                    ReadAttributes(reader, element);
                    if (current is null)
                    {
                        if (element.Name != "svg")
                            throw new ImageDecodeException($"SVG: the root element is <{element.Name}>, not <svg>.");
                        root = element;
                    }
                    else
                    {
                        current.Children.Add(element);
                    }

                    if (element.Name == "style")
                        style = new StringBuilder();
                    if (!empty)
                        current = element;
                    else if (element.Name == "style")
                        style = null;
                    break;
                }

                case XmlNodeType.EndElement:
                    if (foreign > 0)
                    {
                        foreign--;
                        break;
                    }

                    if (current is { Name: "style" } && style is not null)
                    {
                        if (IsCss(current))
                            sheets.Add(style.ToString());
                        style = null;
                    }

                    current = current?.Parent;
                    break;

                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    if (foreign > 0 || current is null)
                        break;
                    if (style is not null)
                        style.Append(reader.Value);
                    else if (TextOwner(current) is { } text)
                        text.Text.Add(new SvgTextChunk(current, reader.Value));
                    break;
            }
        }

        return root is null ? throw new ImageDecodeException("SVG: the file has no root element.") : (root, sheets);
    }

    /// <summary>
    ///     The encoding the XML declaration names when it is a Windows or ISO code page, which XmlReader reads only once the
    ///     process registers the code pages; taken from their provider here, so reading a file registers nothing. Null for
    ///     no declaration, no encoding, or one XmlReader reads itself.
    /// </summary>
    private static Encoding? CodePage(ReadOnlySpan<byte> data)
    {
        var head = Encoding.ASCII.GetString(data[..Math.Min(data.Length, 200)]);
        var end = head.IndexOf("?>", StringComparison.Ordinal);
        if (!head.StartsWith("<?xml", StringComparison.Ordinal) || end < 0)
            return null;
        var declaration = head[..end];
        var at = declaration.IndexOf("encoding", StringComparison.Ordinal);
        if (at < 0)
            return null;
        var quote = declaration.IndexOfAny(['"', '\''], at);
        var close = quote < 0 ? -1 : declaration.IndexOf(declaration[quote], quote + 1);
        if (close < 0)
            return null;
        // The provider has only the code pages the runtime lacks: for UTF-8 or UTF-16 it has none.
        return CodePagesEncodingProvider.Instance.GetEncoding(declaration[(quote + 1)..close]);
    }

    private static void ReadAttributes(XmlReader reader, SvgElement element)
    {
        if (!reader.MoveToFirstAttribute())
            return;
        do
        {
            var key = reader.NamespaceURI switch
            {
                "" => reader.LocalName,
                XLinkNamespace => reader.LocalName,
                XmlNamespace => "xml:" + reader.LocalName,
                _ => null,
            };
            // An xlink:href and a plain href on one element: SVG 2 takes the plain one.
            if (key is not null && !(key == "href" && reader.NamespaceURI == XLinkNamespace && element.Attributes.ContainsKey("href")))
                element.Attributes[key] = reader.Value;
        } while (reader.MoveToNextAttribute());

        reader.MoveToElement();
    }

    // A style element is CSS unless its type says otherwise.
    private static bool IsCss(SvgElement style) =>
        style.Attribute("type") is not { } type || type.Trim().Length == 0 || type.Trim().Equals("text/css", StringComparison.OrdinalIgnoreCase);

    // The text element a run of characters belongs to: the element itself, or the text element a tspan is inside.
    private static SvgElement? TextOwner(SvgElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e.Name == "text")
                return e;
            if (e.Name != "tspan" && e.Name != "a")
                return null;
        }

        return null;
    }
}
