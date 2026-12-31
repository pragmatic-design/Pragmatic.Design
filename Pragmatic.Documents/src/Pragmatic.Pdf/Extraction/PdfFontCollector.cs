using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The fonts a document's pages can draw with, each listed once, on the first page that holds it: those of the page's
///     resources, of the form XObjects and Type 3 glyphs they hold, and of its annotations' appearances, as <c>pdffonts</c>
///     lists them. A font in the resources and used by no operator is listed too.
/// </summary>
internal static class PdfFontCollector
{
    private const int MaxDepth = 12;

    public static List<PdfFontInfo> Collect(PdfDocumentReader reader, int? onlyPage)
    {
        var result = new List<PdfFontInfo>();
        var seen = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
        var seenReferences = new HashSet<PdfReference>();
        for (var p = 0; p < reader.PageCount; p++)
        {
            if (onlyPage is { } only && only != p + 1)
                continue;
            reader.Budget.CheckTime();
            var visit = new Visit(reader, p + 1, result, seen, seenReferences);
            visit.Resources(reader.Resolve(reader.Pages[p].Attribute("Resources")) as PdfDictionary, 0);
            if (reader.Resolve(reader.Pages[p].Dictionary["Annots"]) is PdfArray annotations)
            {
                for (var i = 0; i < annotations.Count; i++)
                    visit.Appearance(reader.Get<PdfDictionary>(reader.Resolve(annotations[i]) as PdfDictionary, "AP"));
            }
        }

        return result;
    }

    private readonly record struct Visit(
        PdfDocumentReader Reader,
        int Page,
        List<PdfFontInfo> Result,
        HashSet<PdfObject> Seen,
        HashSet<PdfReference> SeenReferences)
    {
        public void Resources(PdfDictionary? resources, int depth)
        {
            if (depth > MaxDepth || resources is null)
                return;
            if (Reader.Get<PdfDictionary>(resources, "Font") is { } fonts)
            {
                foreach (var (_, value) in fonts.Entries)
                {
                    if (!First(value) || Reader.Resolve(value) is not PdfDictionary font)
                        continue;
                    Result.Add(Describe(font));
                    if (Reader.Get<PdfName>(font, "Subtype")?.Value == "Type3")
                        Resources(Reader.Get<PdfDictionary>(font, "Resources"), depth + 1);
                }
            }

            if (Reader.Get<PdfDictionary>(resources, "XObject") is { } xobjects)
            {
                foreach (var (_, value) in xobjects.Entries)
                {
                    if (First(value) && Reader.Resolve(value) is PdfStream form && Reader.Get<PdfName>(form, "Subtype")?.Value == "Form")
                        Resources(Reader.Get<PdfDictionary>(form, "Resources"), depth + 1);
                }
            }
        }

        // An appearance dictionary: normal, rollover and down appearances, each a form or a dictionary of forms by state.
        public void Appearance(PdfDictionary? appearances)
        {
            if (appearances is null)
                return;
            foreach (var (_, value) in appearances.Entries)
            {
                switch (Reader.Resolve(value))
                {
                    case PdfStream form when First(value):
                        Resources(Reader.Get<PdfDictionary>(form, "Resources"), 1);
                        break;
                    case PdfDictionary states:
                        foreach (var (_, state) in states.Entries)
                        {
                            if (First(state) && Reader.Resolve(state) is PdfStream stateForm)
                                Resources(Reader.Get<PdfDictionary>(stateForm, "Resources"), 1);
                        }

                        break;
                }
            }
        }

        // Whether an object is met for the first time: by its reference when it has one, else by identity.
        private bool First(PdfObject value) => value is PdfIndirect indirect ? SeenReferences.Add(indirect.Reference) : Seen.Add(value);

        private PdfFontInfo Describe(PdfDictionary font)
        {
            var subtype = Reader.Get<PdfName>(font, "Subtype")?.Value ?? "";
            var descendant = subtype == "Type0" && Reader.Get<PdfArray>(font, "DescendantFonts") is { Count: > 0 } descendants
                ? Reader.Resolve(descendants[0]) as PdfDictionary
                : null;
            var baseFont = Reader.Get<PdfName>(font, "BaseFont")?.Value ?? (subtype == "Type3" ? Reader.Get<PdfName>(font, "Name")?.Value : null) ?? "";
            var subset = baseFont.Length > 7 && baseFont[6] == '+' && baseFont.AsSpan(0, 6).IndexOfAnyExceptInRange('A', 'Z') < 0;
            var descriptor = Reader.Get<PdfDictionary>(descendant ?? font, "FontDescriptor");
            var (format, program) = Program(descriptor);
            return new PdfFontInfo
            {
                Page = Page,
                Name = subset ? baseFont[7..] : baseFont,
                IsSubset = subset,
                Subtype = subtype,
                DescendantSubtype = descendant is null ? null : Reader.Get<PdfName>(descendant, "Subtype")?.Value,
                Encoding = Encoding(Reader.Resolve(font["Encoding"])),
                HasToUnicode = font["ToUnicode"] is not null,
                ProgramFormat = format,
                Program = program,
            };
        }

        private string? Encoding(PdfObject? encoding) => encoding switch
        {
            PdfName name => name.Value,
            PdfStream cmap => Reader.Get<PdfName>(cmap, "CMapName")?.Value,
            PdfDictionary differences => Reader.Get<PdfName>(differences, "BaseEncoding")?.Value,
            _ => null,
        };

        private (PdfFontProgramFormat?, ReadOnlyMemory<byte>?) Program(PdfDictionary? descriptor)
        {
            if (Reader.Get<PdfStream>(descriptor, "FontFile") is { } type1)
                return (PdfFontProgramFormat.Type1, type1.Decode());
            if (Reader.Get<PdfStream>(descriptor, "FontFile2") is { } trueType)
                return (PdfFontProgramFormat.TrueType, trueType.Decode());
            if (Reader.Get<PdfStream>(descriptor, "FontFile3") is not { } file3)
                return (null, null);
            var format = Reader.Get<PdfName>(file3, "Subtype")?.Value switch
            {
                "CIDFontType0C" => PdfFontProgramFormat.CidCff,
                "OpenType" => PdfFontProgramFormat.OpenType,
                _ => PdfFontProgramFormat.Cff,
            };
            return (format, file3.Decode());
        }
    }
}
