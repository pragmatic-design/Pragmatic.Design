using System.Text;
using System.Xml;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     The XFA form of a document (ISO 32000-1 §12.7.8, XFA 3.3): the form's <c>/XFA</c> entry, an array of packet names and
///     streams or one stream holding the whole XDP document, and the catalog's <c>/NeedsRendering</c>. The packets are read as
///     XML text and never laid out; removing them leaves the AcroForm.
/// </summary>
internal static class XfaForms
{
    private const int MaxPackets = 64;

    public static PdfXfaForm Read(PdfEditSession session)
    {
        var form = session.Get<PdfDictionary>(session.Catalog, "AcroForm");
        var packets = new List<string>();
        string? datasets = null;
        switch (session.Resolve(form?["XFA"]))
        {
            case PdfArray array:
                for (var i = 0; i + 1 < array.Count && packets.Count < MaxPackets; i += 2)
                {
                    if (session.Resolve(array[i]) is not PdfString name)
                        continue;
                    var packet = PdfTextString.Decode(name.Bytes.Span);
                    packets.Add(packet);
                    if (packet == "datasets" && session.Resolve(array[i + 1]) is PdfStream stream)
                        datasets = Encoding.UTF8.GetString(stream.Decode().Span);
                }

                break;
            case PdfStream whole:
                var xdp = Encoding.UTF8.GetString(whole.Decode().Span);
                packets.AddRange(TopElements(xdp));
                datasets = Element(xdp, "datasets");
                break;
        }

        return new PdfXfaForm
        {
            Dynamic = packets.Count > 0 && session.Resolve(session.Catalog["NeedsRendering"]) is PdfBoolean { Value: true },
            HasAcroFormFallback = packets.Count > 0 && FormTree.Read(session).Nodes.Count > 0,
            Packets = packets,
            Datasets = datasets,
        };
    }

    public static void Remove(PdfEditSession session)
    {
        var catalog = session.Catalog;
        var form = session.Get<PdfDictionary>(catalog, "AcroForm");
        var hasXfa = form?["XFA"] is not null;
        if (!hasXfa && catalog["NeedsRendering"] is null)
            return;

        var newCatalog = FormObjects.Copy(catalog);
        newCatalog.Remove("NeedsRendering");
        if (hasXfa)
        {
            var copy = FormObjects.Copy(form);
            copy.Remove("XFA");
            if (catalog["AcroForm"] is PdfIndirect indirect)
                session.Update.Set(indirect.Reference, copy);
            else
                newCatalog.Set("AcroForm", copy);
        }

        session.ReplaceCatalog(newCatalog);
    }

    /// <summary>The local names of the elements under the XDP document's root: its packets.</summary>
    private static List<string> TopElements(string xdp)
    {
        var names = new List<string>();
        using var reader = XmlReader.Create(new StringReader(xdp), Settings);
        if (!Safely(reader.MoveToContent) || reader.NodeType != XmlNodeType.Element || reader.IsEmptyElement)
            return names;
        var depth = reader.Depth;
        while (Safely(reader.Read) && reader.Depth > depth && names.Count < MaxPackets)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == depth + 1)
            {
                names.Add(reader.LocalName);
                if (!reader.IsEmptyElement)
                    Safely(reader.Skip);
            }
        }

        return names;
    }

    /// <summary>The element of that local name among the root's children, as the XDP document writes it; null when there is none.</summary>
    private static string? Element(string xdp, string localName)
    {
        using var reader = XmlReader.Create(new StringReader(xdp), Settings);
        if (!Safely(reader.MoveToContent) || reader.NodeType != XmlNodeType.Element || reader.IsEmptyElement)
            return null;
        var depth = reader.Depth;
        while (Safely(reader.Read) && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == depth + 1 && reader.LocalName == localName)
                return reader.ReadOuterXml();
        }

        return null;
    }

    private static XmlReaderSettings Settings => new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true };

    /// <summary>Runs a step of the reader; false when the XML is not well formed from there on, so what was read before stands.</summary>
    private static bool Safely(Func<bool> step)
    {
        try
        {
            return step();
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static bool Safely(Action step) => Safely(() =>
    {
        step();
        return true;
    });

    private static bool Safely(Func<XmlNodeType> step) => Safely(() => step() != XmlNodeType.None);
}
