using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     The requirements of PDF/X-4 (ISO 15930-7) a file's structure shows, checked here since no open validator checks PDF/X:
///     veraPDF validates PDF/A and PDF/UA only. Each broken rule is returned as a sentence naming the clause's subject.
/// </summary>
/// <remarks>
///     What this cannot see: whether the colours are what the press expects (that is the output intent's job), and the rules
///     on optional content, transparency groups and PostScript, which the renderer does not write.
/// </remarks>
internal static partial class PdfX4Check
{
    private static readonly XNamespace PdfXId = "http://www.npes.org/pdfx/ns/id/";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Xmp = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace Pdf = "http://ns.adobe.com/pdf/1.3/";
    private static readonly XNamespace XmpMM = "http://ns.adobe.com/xap/1.0/mm/";

    public static IReadOnlyList<string> Violations(byte[] file)
    {
        var broken = new List<string>();
        var header = Encoding.ASCII.GetString(file, 0, 8);
        if (!header.StartsWith("%PDF-1.", StringComparison.Ordinal) || header[7] is < '0' or > '6')
            broken.Add($"The header is {header}: PDF/X-4 is PDF 1.6 or earlier.");

        var reader = PdfDocumentReader.Open(file);
        if (reader.Trailer["Encrypt"] is not null)
            broken.Add("The file is encrypted.");
        if (reader.Get<PdfDictionary>(reader.Catalog, "Names")?["EmbeddedFiles"] is not null)
            broken.Add("The file embeds files.");

        OutputIntent(reader, broken);
        var xmp = Metadata(reader, broken);
        Information(reader, xmp, broken);
        for (var i = 0; i < reader.Pages.Count; i++)
            Page(reader, i, broken);

        // DeviceRGB has nothing to be read against when the intent is CMYK: not as an operator, not as a name anywhere.
        var objects = PdfObjectsText.Of(file);
        if (objects.Contains("/DeviceRGB", StringComparison.Ordinal) && !objects.Contains("/DefaultRGB", StringComparison.Ordinal))
            broken.Add("An object names DeviceRGB.");
        return broken;
    }

    private static void OutputIntent(PdfDocumentReader reader, List<string> broken)
    {
        var intents = reader.Get<PdfArray>(reader.Catalog, "OutputIntents");
        var pdfX = new List<PdfDictionary>();
        for (var i = 0; intents is not null && i < intents.Count; i++)
        {
            if (reader.Resolve(intents[i]) is PdfDictionary intent && reader.Get<PdfName>(intent, "S")?.Value == "GTS_PDFX")
                pdfX.Add(intent);
        }

        if (pdfX.Count != 1)
        {
            broken.Add($"The catalog has {pdfX.Count} GTS_PDFX output intents: PDF/X-4 has one.");
            return;
        }

        if (reader.Get<PdfString>(pdfX[0], "OutputConditionIdentifier") is not { Bytes.Length: > 0 })
            broken.Add("The output intent has no OutputConditionIdentifier.");
        if (reader.Resolve(pdfX[0]["DestOutputProfile"]) is not PdfStream profile)
        {
            broken.Add("The output intent has no DestOutputProfile.");
            return;
        }

        var icc = profile.Decode().Span;
        if (icc.Length < 128 || Encoding.ASCII.GetString(icc.Slice(12, 4)) != "prtr" || Encoding.ASCII.GetString(icc.Slice(16, 4)) != "CMYK")
            broken.Add("The output profile is not a CMYK output profile.");
        if (reader.Get<PdfNumber>(profile, "N")?.Value != 4)
            broken.Add("The output profile's N is not 4.");
    }

    private static XDocument? Metadata(PdfDocumentReader reader, List<string> broken)
    {
        if (reader.Resolve(reader.Catalog["Metadata"]) is not PdfStream stream)
        {
            broken.Add("The catalog has no XMP metadata.");
            return null;
        }

        var xmp = XDocument.Parse(Encoding.UTF8.GetString(stream.Decode().Span).TrimStart('﻿'));
        Require(xmp, PdfXId + "GTS_PDFXVersion", "PDF/X-4", broken);
        Require(xmp, Dc + "title", null, broken);
        Require(xmp, Xmp + "CreateDate", null, broken);
        Require(xmp, Xmp + "ModifyDate", null, broken);
        Require(xmp, XmpMM + "DocumentID", null, broken);
        Require(xmp, XmpMM + "VersionID", null, broken);
        Require(xmp, XmpMM + "RenditionClass", null, broken);
        var trapped = xmp.Descendants(Pdf + "Trapped").SingleOrDefault()?.Value;
        if (trapped is not ("True" or "False"))
            broken.Add($"The XMP states pdf:Trapped as '{trapped}': True or False.");
        return xmp;
    }

    private static void Require(XDocument xmp, XName name, string? value, List<string> broken)
    {
        var found = xmp.Descendants(name).SingleOrDefault()?.Value.Trim();
        if (string.IsNullOrEmpty(found))
            broken.Add($"The XMP has no {name.LocalName}.");
        else if (value is not null && found != value)
            broken.Add($"The XMP's {name.LocalName} is '{found}', not '{value}'.");
    }

    private static void Information(PdfDocumentReader reader, XDocument? xmp, List<string> broken)
    {
        if (reader.Get<PdfDictionary>(reader.Trailer, "Info") is not { } info)
        {
            broken.Add("The file has no information dictionary.");
            return;
        }

        if (reader.Get<PdfString>(info, "Title") is not { Bytes.Length: > 0 })
            broken.Add("The information dictionary has no Title.");
        if (reader.Get<PdfName>(info, "Trapped")?.Value is not ("True" or "False"))
            broken.Add("The information dictionary's Trapped is not True or False.");
        foreach (var (key, property) in new[] { ("CreationDate", "CreateDate"), ("ModDate", "ModifyDate") })
        {
            var date = reader.Get<PdfString>(info, key);
            if (date is null)
            {
                broken.Add($"The information dictionary has no {key}.");
                continue;
            }

            var written = Encoding.ASCII.GetString(date.Bytes.Span);
            var stated = xmp?.Descendants(Xmp + property).SingleOrDefault()?.Value;
            if (stated is not null && Moment(written) != DateTimeOffset.Parse(stated, CultureInfo.InvariantCulture))
                broken.Add($"The information dictionary's {key} {written} is not the XMP's {property} {stated}.");
        }
    }

    private static void Page(PdfDocumentReader reader, int index, List<string> broken)
    {
        var page = reader.Pages[index];
        var media = Box(reader, page.Attribute("MediaBox"));
        var trim = Box(reader, page.Dictionary["TrimBox"]);
        var art = Box(reader, page.Dictionary["ArtBox"]);
        var bleed = Box(reader, page.Dictionary["BleedBox"]) ?? media;
        if (trim is null == art is null)
            broken.Add($"Page {index + 1} has {(trim is null ? "neither" : "both")} a TrimBox and an ArtBox: PDF/X-4 asks for one.");
        if (trim is { } t && (bleed is not { } b || !Inside(t, b)))
            broken.Add($"Page {index + 1}'s TrimBox is not inside its BleedBox.");
        if (bleed is { } outer && (media is not { } m || !Inside(outer, m)))
            broken.Add($"Page {index + 1}'s BleedBox is not inside its MediaBox.");

        var contents = reader.Get<PdfArray>(page.Dictionary, "Contents");
        for (var i = 0; contents is not null && i < contents.Count; i++)
        {
            var text = Encoding.Latin1.GetString(((PdfStream)reader.Resolve(contents[i])!).Decode().Span);
            if (RgbOperator().IsMatch(text))
                broken.Add($"Page {index + 1} sets a DeviceRGB colour with rg or RG.");
        }
    }

    private static double[]? Box(PdfDocumentReader reader, PdfObject? value)
        => reader.Resolve(value) is PdfArray { Count: 4 } box
            ? [.. Enumerable.Range(0, 4).Select(i => ((PdfNumber)reader.Resolve(box[i])!).Value)]
            : null;

    private static bool Inside(double[] inner, double[] outer)
        => inner[0] >= outer[0] - 0.01 && inner[1] >= outer[1] - 0.01 && inner[2] <= outer[2] + 0.01 && inner[3] <= outer[3] + 0.01;

    /// <summary>A date as the information dictionary writes it, <c>D:YYYYMMDDHHmmSS</c> with <c>Z</c> or <c>±HH'mm'</c>.</summary>
    private static DateTimeOffset Moment(string date)
    {
        var digits = date[2..16];
        var moment = DateTime.ParseExact(digits, "yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var zone = date[16..];
        var offset = zone.StartsWith('Z') ? TimeSpan.Zero
            : new TimeSpan(int.Parse(zone[1..3], CultureInfo.InvariantCulture), int.Parse(zone[4..6], CultureInfo.InvariantCulture), 0) * (zone[0] == '-' ? -1 : 1);
        return new DateTimeOffset(moment, offset);
    }

    [GeneratedRegex(@"(?<![A-Za-z])(rg|RG)\s")]
    private static partial Regex RgbOperator();
}
