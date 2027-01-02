using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     An existing file written again as PDF/A-2b, best effort: first everything is inspected and what no conversion can fix
///     is named; only when nothing is, the file is rewritten (as <c>Save</c> does, keeping what the catalog reaches) with
///     the fixes applied to the copies before they are written. The annotations and actions it touches are in
///     <see cref="ArchiveInteractive" />.
/// </summary>
internal sealed class PdfArchiveConverter
{
    private const string Producer = "Pragmatic.Pdf";

    private readonly PdfDocumentReader _reader;
    private readonly PdfArchiveOptions _options;
    private readonly List<string> _changed = [];
    private readonly List<string> _blocked = [];
    private readonly ArchiveFonts _fonts;

    private PdfArchiveConverter(PdfDocumentReader reader, PdfArchiveOptions options)
    {
        _reader = reader;
        _options = options;
        _fonts = new ArchiveFonts(reader);
    }

    public static PdfArchiveReport Convert(PdfDocumentReader reader, bool encrypted, bool canRemoveEncryption, PdfArchiveOptions options)
    {
        var converter = new PdfArchiveConverter(reader, options);
        if (encrypted && !canRemoveEncryption)
            converter._blocked.Add("The file is encrypted, and was not opened with its owner password: PDF/A allows no encryption, and removing it would grant every permission the file withholds.");
        else if (encrypted)
            converter._changed.Add("Removed the encryption: PDF/A allows none.");

        var scan = ArchiveScan.Of(reader);
        var substitutes = converter.InspectFonts(scan);
        var intent = converter.InspectIntent(scan);
        var interactive = new ArchiveInteractive(reader, converter._changed, converter._blocked);
        interactive.Inspect();
        if (reader.Get<PdfDictionary>(reader.Get<PdfDictionary>(reader.Catalog, "Names"), "EmbeddedFiles") is not null)
            converter._blocked.Add("The file embeds files: PDF/A-2 allows only PDF/A files embedded, which is not checked here. Use PDF/A-3 for a file with attachments, or remove them.");
        if (scan.FirstLzwPage > 0)
            converter._blocked.Add($"Page {scan.FirstLzwPage} has a stream compressed with LZW, which PDF/A-2 forbids.");

        if (converter._blocked.Count > 0)
            return new PdfArchiveReport { Changed = converter._changed, Blocked = converter._blocked };

        using var output = new MemoryStream(reader.Data.Length + 4096);
        converter.Write(output, substitutes, intent, interactive);
        return new PdfArchiveReport { File = output.ToArray(), Changed = converter._changed, Blocked = [] };
    }

    private Dictionary<PdfReference, Imaging.Codecs.Fonts.TrueTypeFont> InspectFonts(ArchiveScan scan)
    {
        var substitutes = new Dictionary<PdfReference, Imaging.Codecs.Fonts.TrueTypeFont>();
        foreach (var (reference, page) in scan.Fonts)
        {
            if (_reader.Resolve(new PdfIndirect(reference)) is not PdfDictionary font)
                continue;
            var substitute = _fonts.Substitute(font, out var blocked);
            var name = _reader.Get<PdfName>(font, "BaseFont")?.Value ?? "(unnamed)";
            if (blocked is not null)
                _blocked.Add($"The font '{name}' (object {reference.Number}, first on page {page}) {blocked}.");
            else if (substitute is not null)
            {
                substitutes[reference] = substitute;
                _changed.Add($"Embedded {substitute.PostScriptName} for the font '{name}' (object {reference.Number}), which the file did not embed.");
            }
        }

        foreach (var (font, page) in scan.InlineFonts)
        {
            if (_fonts.Substitute(font, out _) is not null)
                _blocked.Add($"A font written inline in the resources of page {page} ('{_reader.Get<PdfName>(font, "BaseFont")?.Value}') is not embedded, and an inline font is not replaced here.");
        }

        return substitutes;
    }

    /// <summary>The PDF/A output intent the file keeps or gets, with its profile's components; what the pages paint checked against it.</summary>
    private (PdfObject? Kept, byte[]? Profile, int Components, string Identifier) InspectIntent(ArchiveScan scan)
    {
        PdfObject? kept = null;
        var components = 3;
        byte[]? profile = null;
        var identifier = SrgbProfile.Description;
        if (_reader.Get<PdfArray>(_reader.Catalog, "OutputIntents") is { } intents)
        {
            for (var i = 0; i < intents.Count; i++)
            {
                if (_reader.Resolve(intents[i]) is PdfDictionary intent && _reader.Get<PdfName>(intent, "S")?.Value == "GTS_PDFA1"
                    && _reader.Get<PdfStream>(intent, "DestOutputProfile") is { } destination)
                {
                    kept = intents[i];
                    components = (int)(_reader.Get<PdfNumber>(destination, "N")?.Value ?? 3);
                    break;
                }
            }

            if (kept is null || intents.Count > 1)
                _changed.Add("Removed the output intents other than PDF/A's: PDF/A-2 asks every intent to share one profile.");
        }

        if (kept is null)
        {
            if (_options.OutputIntent is { } given)
            {
                profile = given.Profile;
                identifier = given.Identifier;
                components = System.Text.Encoding.ASCII.GetString(given.Profile, 16, 4) switch { "CMYK" => 4, "GRAY" => 1, _ => 3 };
            }
            else
            {
                profile = SrgbProfile.Bytes;
            }

            _changed.Add($"Added the output intent '{identifier}', which PDF/A reads the device colours against.");
        }

        var intentName = components switch { 4 => "a CMYK", 1 => "a grey", _ => "an RGB" };
        if (scan.FirstCmykPage > 0 && components != 4)
            _blocked.Add($"Page {scan.FirstCmykPage} paints in DeviceCMYK, and the output intent is {intentName} one: give the conversion a CMYK output intent, or convert the colours.");
        if (scan.FirstRgbPage > 0 && components != 3)
            _blocked.Add($"Page {scan.FirstRgbPage} paints in DeviceRGB, and the output intent is {intentName} one: give the conversion an RGB output intent, or convert the colours.");
        return (kept, profile, components, identifier);
    }

    private void Write(Stream output, Dictionary<PdfReference, Imaging.Codecs.Fonts.TrueTypeFont> substitutes,
        (PdfObject? Kept, byte[]? Profile, int Components, string Identifier) intent, ArchiveInteractive interactive)
    {
        using var writer = new PdfDocumentWriter(output);
        var copier = new PdfObjectCopier(writer.File) { RecompressStreams = true, DeduplicateStreams = true };
        copier.Reserve(_reader.HighestObjectNumber);

        var pages = new List<(PdfReference Target, PdfDictionary Source, PdfDictionary Copy)>(_reader.PageCount);
        foreach (var page in _reader.Pages)
        {
            var target = writer.File.Allocate();
            copier.MapExternally(_reader, page.Reference, target);
            pages.Add((target, page.Flattened(), null!));
        }

        for (var i = 0; i < pages.Count; i++)
        {
            var source = pages[i].Source;
            source.Remove("Parent");
            pages[i] = pages[i] with { Copy = (PdfDictionary)copier.Copy(_reader, source) };
        }

        foreach (var (key, value) in _reader.Catalog.Entries)
        {
            if (key.Value is "Type" or "Pages" or "Metadata" or "OutputIntents")
                continue;
            writer.Catalog.Set(key.Value, copier.Copy(_reader, value));
        }

        var info = _reader.Info;
        copier.Drain();

        foreach (var (reference, substitute) in substitutes)
        {
            if (copier.Clone(_reader, reference) is PdfDictionary copy && _reader.Resolve(new PdfIndirect(reference)) is PdfDictionary original)
                _fonts.Embed(copy, original, substitute, writer.File);
        }

        interactive.Fix(writer.Catalog, pages.Select(p => (p.Source, p.Copy)).ToList(), copier);
        foreach (var (target, _, copy) in pages)
            writer.AddPage(target, copy);

        if (intent.Kept is { } kept)
            writer.Catalog.Set("OutputIntents", new PdfArray().Add(copier.Copy(_reader, kept)));
        else
            writer.Catalog.Set("OutputIntents", new PdfArray().Add(OutputIntent(writer.File, intent.Profile!, intent.Components, intent.Identifier)));

        writer.Catalog.Set("Metadata", Metadata(writer.File, info, out var newInfo));
        copier.Flush();
        writer.Finish(newInfo);
    }

    private static PdfReference OutputIntent(IPdfObjectWriter file, byte[] profile, int components, string identifier)
    {
        var stream = file.WriteStream(new PdfDictionary().Set("N", components), profile);
        return file.Write(new PdfDictionary()
            .Set("Type", "OutputIntent")
            .Set("S", "GTS_PDFA1")
            .SetText("OutputConditionIdentifier", identifier)
            .SetText("Info", identifier)
            .Set("DestOutputProfile", stream));
    }

    /// <summary>
    ///     The XMP identifying the file as PDF/A-2b, written from the information dictionary, and that dictionary written again
    ///     with the same values, so the two agree as PDF/A asks: the keys with an XMP counterpart, dates in one form.
    /// </summary>
    private PdfReference Metadata(IPdfObjectWriter file, PdfDictionary? info, out PdfDictionary newInfo)
    {
        string? Text(string key) => _reader.Get<PdfString>(info, key) is { } value ? PdfTextString.Decode(value.Bytes.Span) : null;

        var title = Text("Title");
        var author = Text("Author");
        var subject = Text("Subject");
        var keywords = Text("Keywords");
        var creator = Text("Creator");
        var producer = Text("Producer") ?? Producer;
        var created = PdfDate.Parse(Text("CreationDate"));
        var modified = _options.Now ?? DateTimeOffset.UtcNow;

        newInfo = new PdfDictionary();
        foreach (var (key, value) in new[] { ("Title", title), ("Author", author), ("Subject", subject), ("Keywords", keywords), ("Creator", creator), ("Producer", producer) })
        {
            if (value is not null)
                newInfo.SetText(key, value);
        }

        if (created is { } date)
            newInfo.Set("CreationDate", new PdfString(System.Text.Encoding.ASCII.GetBytes(EmbeddedFiles.FormatDate(date))));
        newInfo.Set("ModDate", new PdfString(System.Text.Encoding.ASCII.GetBytes(EmbeddedFiles.FormatDate(modified))));
        _changed.Add("Wrote the XMP metadata identifying the file as PDF/A-2b, and the information dictionary to agree with it.");
        return XmpMetadata.Write(file, title, author, subject, keywords, created, producer, pdfAPart: 2, pdfALevel: "B", modified: modified, creatorTool: creator);
    }
}
