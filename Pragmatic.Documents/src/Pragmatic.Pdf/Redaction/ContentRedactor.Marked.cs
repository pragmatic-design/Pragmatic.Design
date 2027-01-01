using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Redaction;

// Marked content (ISO 32000-1 §14.6): a sequence whose properties carry replacement text (/ActualText, /Alt, /E) gives that
// text to any reader in place of its glyphs, so when one of its glyphs is removed the properties are written again without
// it. A sequence marked with an optional content group hidden on opening is hidden-layer content. The identifier of the
// innermost sequence of a page that loses a glyph is kept, for the structure tree's text.
internal sealed partial class ContentRedactor
{
    private readonly List<Mark> _marks = [];
    private int _hiddenMarks;
    private int _overlayMarks;

    /// <summary>Whether the walk is inside content hidden on opening, removed with hidden layers.</summary>
    private bool Hidden => _hiddenMarks > 0;

    /// <summary>Whether a check is inside an overlay this library drew, which it passes over.</summary>
    private bool InOverlay => _context.Checking && _overlayMarks > 0;

    private void MarkedContent(ReadOnlySpan<byte> op, int ordinal)
    {
        if (op.SequenceEqual("EMC"u8))
        {
            if (_marks.Count == 0)
                return;
            var closed = _marks[^1];
            _marks.RemoveAt(_marks.Count - 1);
            if (closed.Hidden)
                _hiddenMarks--;
            if (closed.Overlay)
                _overlayMarks--;
            return;
        }

        var bdc = op.SequenceEqual("BDC"u8);
        var tag = _operands.Name(bdc ? 2 : 1) ?? "";
        // As written, for the optional content's lists, which name groups by reference.
        var written = !bdc ? null : _operands.Object(1) switch
        {
            PdfDictionary inline => inline,
            PdfName name => _reader.Get<PdfDictionary>(_resources, "Properties")?[name.Value],
            _ => null,
        };
        var properties = _reader.Resolve(written) as PdfDictionary;
        var mcid = _marks.Count > 0 ? _marks[^1].Mcid : -1;
        if (_reader.Resolve(properties?["MCID"]) is PdfNumber { Value: >= 0 and <= int.MaxValue } number)
            mcid = (int)number.Value;
        var mark = new Mark(ordinal, tag, properties, mcid)
        {
            HasText = properties is not null && (properties["ActualText"] is not null || properties["Alt"] is not null || properties["E"] is not null),
            Hidden = tag == "OC" && written is not null && _context.Layers?.Hides(written) == true,
            Overlay = _depth == 0 && tag == RedactionContext.OverlayTag,
        };
        if (mark.Hidden)
            _hiddenMarks++;
        if (mark.Overlay)
            _overlayMarks++;
        _marks.Add(mark);
    }

    /// <summary>A glyph or an image was removed inside the marks open now: their replacement text goes, and the page's identifier is kept.</summary>
    private void ContentRemoved()
    {
        foreach (var mark in _marks)
        {
            if (!mark.HasText || mark.Stripped)
                continue;
            var kept = new PdfDictionary();
            foreach (var (key, value) in mark.Properties!.Entries)
            {
                if (key.Value is not ("ActualText" or "Alt" or "E"))
                    kept.Set(key.Value, value);
            }

            using var output = new PooledByteWriter(64);
            new PdfName(mark.Tag).WriteTo(output);
            ContentBytes.Raw(output, " "u8);
            kept.WriteTo(output);
            ContentBytes.Raw(output, " BDC"u8);
            _replacements[mark.Ordinal] = output.WrittenSpan.ToArray();
            mark.Stripped = true;
        }

        if (_depth == 0 && _marks.Count > 0 && _marks[^1].Mcid >= 0)
            _context.Mcids.Add(_marks[^1].Mcid);
    }

    private sealed class Mark(int ordinal, string tag, PdfDictionary? properties, int mcid)
    {
        public int Ordinal { get; } = ordinal;

        public string Tag { get; } = tag;

        public PdfDictionary? Properties { get; } = properties;

        public int Mcid { get; } = mcid;

        public bool HasText { get; init; }

        public bool Hidden { get; init; }

        public bool Overlay { get; init; }

        public bool Stripped { get; set; }
    }
}
