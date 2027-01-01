using System.Globalization;
using System.Xml;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Docx.Internal.Nodes;

/// <summary>
///     Renders a FieldNode as a Word field: its code, and the value shown until Word updates it. A page number is numbered
///     against the section being written (<see cref="DocxRenderContext.Section" />): a label's prefix goes before it as text,
///     and the section's own page number is the page number where the section starts its numbering again.
/// </summary>
internal static class FieldNodeRenderer
{
    /// <summary>Render as a full paragraph.</summary>
    internal static void Render(XmlWriter w, FieldNode node, DocxRenderContext ctx)
    {
        w.WriteStartElement("w", "p", Ns.W);
        DocxStyleMap.WriteParagraphProperties(w, node.Style);
        RenderInline(w, node, ctx);
        w.WriteEndElement();
    }

    /// <summary>Render as an inline field.</summary>
    internal static void RenderInline(XmlWriter w, FieldNode node, DocxRenderContext ctx)
    {
        var now = ctx.RenderTimestamp;
        switch (node.FieldType)
        {
            case FieldType.Page:
                var label = ctx.Labels.Count > ctx.Section ? ctx.Labels[ctx.Section] : null;
                if (label?.Prefix is { Length: > 0 } prefix)
                    WriteText(w, prefix, preserve: true);
                if (label?.Style != PageLabelStyle.None)
                    WriteField(w, "PAGE", "1");
                break;
            case FieldType.SectionPage:
                // DocxModelCheck has refused a section that continues the numbering before it, so this one restarts.
                var offset = (ctx.Restarts.Count > ctx.Section ? ctx.Restarts[ctx.Section] ?? 1 : 1) - 1;
                if (offset == 0)
                    WriteField(w, "PAGE \\* Arabic", "1");
                else
                    WriteDifference(w, "PAGE \\* Arabic", offset);
                break;
            case FieldType.NumPages:
                WriteField(w, "NUMPAGES", "1");
                break;
            case FieldType.SectionPages:
                WriteField(w, "SECTIONPAGES", "1");
                break;
            // Strip embedded double-quotes from the format picture: an unescaped '"' would close the
            // \@ switch and let attacker-controlled Format inject arbitrary field-code instructions.
            case FieldType.Date:
                // Placeholder text only — Word recalculates DATE/TIME via the field code on open.
                // Sourced from the render context so the value is consistent and injectable (tests,
                // reproducible builds) rather than coupled to the wall clock at render time.
                WriteField(w, node.Format is not null ? $"DATE \\@ \"{node.Format.Replace("\"", "")}\"" : "DATE", now.LocalDateTime.ToShortDateString());
                break;
            case FieldType.Time:
                WriteField(w, "TIME", now.LocalDateTime.ToShortTimeString());
                break;
            case FieldType.FileName:
                WriteField(w, "FILENAME", "");
                break;
            case FieldType.Title:
                WriteField(w, "TITLE", ctx.Title ?? "");
                break;
            case FieldType.Author:
                WriteField(w, "AUTHOR", ctx.Author ?? "");
                break;
            default:
                throw new DocxRenderException($"A field of type {node.FieldType} has no Word field.");
        }
    }

    /// <summary>A simple field: its code, then the value shown until Word updates it.</summary>
    private static void WriteField(XmlWriter w, string code, string shown)
    {
        WriteFieldChar(w, "begin");
        WriteInstruction(w, code);
        WriteFieldChar(w, "separate");
        WriteText(w, shown);
        WriteFieldChar(w, "end");
    }

    /// <summary>A formula field that subtracts <paramref name="offset" /> from the field <paramref name="code" /> nested in it.</summary>
    private static void WriteDifference(XmlWriter w, string code, int offset)
    {
        WriteFieldChar(w, "begin");
        WriteInstruction(w, "=");
        WriteField(w, code, "1");
        WriteInstruction(w, "- " + offset.ToString(CultureInfo.InvariantCulture));
        WriteFieldChar(w, "separate");
        WriteText(w, "1");
        WriteFieldChar(w, "end");
    }

    private static void WriteFieldChar(XmlWriter w, string type)
    {
        w.WriteStartElement("w", "r", Ns.W);
        w.WriteStartElement("w", "fldChar", Ns.W);
        w.WriteAttributeString("w", "fldCharType", Ns.W, type);
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static void WriteInstruction(XmlWriter w, string code)
    {
        w.WriteStartElement("w", "r", Ns.W);
        w.WriteStartElement("w", "instrText", Ns.W);
        w.WriteAttributeString("xml", "space", null, "preserve");
        w.WriteString($" {code} ");
        w.WriteEndElement();
        w.WriteEndElement();
    }

    /// <summary>A run of text: a field's shown value as it always was, a label's prefix with its spaces kept.</summary>
    private static void WriteText(XmlWriter w, string text, bool preserve = false)
    {
        w.WriteStartElement("w", "r", Ns.W);
        w.WriteStartElement("w", "t", Ns.W);
        if (preserve)
            w.WriteAttributeString("xml", "space", null, "preserve");
        w.WriteString(text);
        w.WriteEndElement();
        w.WriteEndElement();
    }
}
