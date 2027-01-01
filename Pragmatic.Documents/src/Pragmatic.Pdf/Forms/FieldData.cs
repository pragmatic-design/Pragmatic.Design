using System.Buffers;
using System.Text;
using System.Xml;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     A form's values in FDF (ISO 32000-1 §12.7.8) and XFDF (ISO 19444-1): exported with the fields nested as the field tree
///     nests them, imported from either nesting or full names with dots, and filled as <see cref="FormFiller" /> fills. A
///     check box or radio group is written as the state of its button that is on, <c>Off</c> when none is.
/// </summary>
internal static class FieldData
{
    private const string XfdfNamespace = "http://ns.adobe.com/xfdf/";

    public static byte[] Export(PdfEditSession session, PdfFieldDataFormat format)
    {
        var tree = FormTree.Read(session);
        var root = new FieldDataNode("");
        foreach (var node in tree.Nodes)
        {
            var field = node.Field;
            if (field.Type is not (PdfFieldType.Text or PdfFieldType.ComboBox or PdfFieldType.ListBox or PdfFieldType.CheckBox or PdfFieldType.RadioButton))
                continue;
            var leaf = root;
            foreach (var part in field.Name.Split('.'))
                leaf = leaf.Child(part);
            leaf.HasValue = true;
            leaf.IsState = field.Type is PdfFieldType.CheckBox or PdfFieldType.RadioButton;
            leaf.Value = leaf.IsState ? tree.StateOf(node) ?? "Off" : field.Value;
        }

        return format == PdfFieldDataFormat.Xfdf ? Xfdf(root) : Fdf(root);
    }

    public static PdfFieldError? Import(PdfEditSession session, byte[] data, string? fontFamily)
    {
        ReadOnlySpan<byte> text = data;
        if (text is [0xEF, 0xBB, 0xBF, ..])
            text = text[3..];
        var start = 0;
        while (start < text.Length && text[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            start++;
        var values = text[start..] switch
        {
            var fdf when fdf.StartsWith("%FDF-"u8) => FdfReader.Read(data),
            var xml when xml.StartsWith("<"u8) => ReadXfdf(data),
            _ => null,
        };
        return values is null
            ? new PdfFieldError { Field = "", Failure = PdfFieldFailure.MalformedData, Reason = "The data is not an FDF or XFDF file this library can read." }
            : FormFiller.Fill(session, values, fontFamily);
    }

    private static byte[] Xfdf(FieldDataNode root)
    {
        using var output = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize };
        using (var writer = XmlWriter.Create(output, settings))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("xfdf", XfdfNamespace);
            writer.WriteAttributeString("xml", "space", null, "preserve");
            writer.WriteStartElement("fields", XfdfNamespace);
            foreach (var child in root.Children)
                XfdfField(writer, child);
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return output.ToArray();
    }

    private static void XfdfField(XmlWriter writer, FieldDataNode node)
    {
        writer.WriteStartElement("field", XfdfNamespace);
        writer.WriteAttributeString("name", node.Name);
        foreach (var child in node.Children)
            XfdfField(writer, child);
        if (node.HasValue && node.Value is not null)
            writer.WriteElementString("value", XfdfNamespace, node.Value);
        writer.WriteEndElement();
    }

    private static byte[] Fdf(FieldDataNode root)
    {
        var output = new ArrayBufferWriter<byte>(1024);
        output.Write("%FDF-1.2\n1 0 obj\n<< /FDF << /Fields ["u8);
        foreach (var child in root.Children)
            FdfField(output, child);
        output.Write(" ] >> >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"u8);
        return output.WrittenSpan.ToArray();
    }

    private static void FdfField(ArrayBufferWriter<byte> output, FieldDataNode node)
    {
        output.Write(" << /T "u8);
        FdfText(output, node.Name);
        if (node.Children.Count > 0)
        {
            output.Write(" /Kids ["u8);
            foreach (var child in node.Children)
                FdfField(output, child);
            output.Write(" ]"u8);
        }

        if (node.HasValue && node.Value is not null)
        {
            output.Write(" /V "u8);
            if (node.IsState)
                PdfNames.Of(node.Value).WriteTo(output);
            else
                FdfText(output, node.Value);
        }

        output.Write(" >>"u8);
    }

    /// <summary>A text string: literal when it is printable ASCII, so a person can read the file; a UTF-16 string otherwise.</summary>
    private static void FdfText(ArrayBufferWriter<byte> output, string text)
    {
        if (!text.All(static c => c is >= ' ' and <= '~'))
        {
            PdfString.FromText(text).WriteTo(output);
            return;
        }

        var literal = new StringBuilder(text.Length + 2).Append('(');
        foreach (var c in text)
            literal.Append(c is '(' or ')' or '\\' ? "\\" + c : c.ToString());
        output.Write(Encoding.ASCII.GetBytes(literal.Append(')').ToString()));
    }

    /// <summary>The values an XFDF file gives, by full name; null when it is not an XFDF file.</summary>
    private static Dictionary<string, string?>? ReadXfdf(byte[] data)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(data), settings);
            reader.MoveToContent();
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "xfdf")
                return null;
            var document = new XmlDocument { XmlResolver = null };
            document.Load(reader);
            foreach (var fields in document.DocumentElement!.ChildNodes.OfType<XmlElement>().Where(static e => e.LocalName == "fields"))
            {
                foreach (var field in fields.ChildNodes.OfType<XmlElement>().Where(static e => e.LocalName == "field"))
                    ReadXfdfField(field, "", values);
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return values;
    }

    private static void ReadXfdfField(XmlElement field, string prefix, Dictionary<string, string?> values)
    {
        var name = field.GetAttribute("name");
        var full = prefix.Length == 0 ? name : prefix + "." + name;
        var children = field.ChildNodes.OfType<XmlElement>().Where(static e => e.LocalName == "field").ToList();
        foreach (var child in children)
            ReadXfdfField(child, full, values);
        var value = field.ChildNodes.OfType<XmlElement>().FirstOrDefault(static e => e.LocalName == "value");
        if (value is not null || children.Count == 0)
            values[full] = value?.InnerText;
    }
}
