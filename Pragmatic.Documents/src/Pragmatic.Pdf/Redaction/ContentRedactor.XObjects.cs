using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Redaction;

// What Do and inline images draw. An image under an area is written again with the pixels under it overwritten, and drawn
// in its place under a new name; one whose samples cannot be decoded goes whole. A form is redacted with its matrix and
// resources, and when anything in it changes a copy is written for this place, so another page drawing the form is left
// as it was. Images and forms in a hidden layer go when hidden layers are removed.
internal sealed partial class ContentRedactor
{
    private static readonly string[] StreamOnlyKeys = ["Length", "Filter", "DecodeParms", "F", "FFilter", "FDecodeParms", "DL"];

    private readonly HashSet<string> _replacedXObjects = [];
    private readonly HashSet<string> _keptXObjects = [];

    private void DrawXObject(string name, int ordinal)
    {
        if (_reader.Get<PdfDictionary>(_resources, "XObject") is not { } xobjects || _reader.Resolve(xobjects[name]) is not PdfStream xobject)
            return;
        if (Hidden || (_context.Layers is { } layers && xobject["OC"] is { } group && layers.Hides(group)))
        {
            if (!_context.Checking)
                _replacements[ordinal] = [];
        }
        else
        {
            switch (_reader.Get<PdfName>(xobject, "Subtype")?.Value)
            {
                case "Image":
                    Image(ordinal, xobject, inline: false);
                    break;
                case "Form":
                    Form(ordinal, xobject, xobjects[name] is PdfIndirect indirect ? indirect.Reference : default);
                    break;
            }
        }

        // A name every draw of which was replaced leaves the resources, or the original would stay in the file through them.
        (_replacements.ContainsKey(ordinal) ? _replacedXObjects : _keptXObjects).Add(name);
    }

    private void InlineImage(int ordinal, PdfStream image)
    {
        if (Hidden)
        {
            if (!_context.Checking)
                _replacements[ordinal] = [];
            return;
        }

        Image(ordinal, image, inline: true);
    }

    private void Image(int ordinal, PdfStream image, bool inline)
    {
        // An image fills the unit square of the space it is drawn in.
        var placed = RedactionGeometry.Map(_ctm, new PdfRectangle(0, 0, 1, 1));
        if (InOverlay || !_context.Overlapping(placed))
            return;
        if (_context.Checking)
        {
            ImageRedactor.Check(_context, image, _resources, inline, _ctm);
            return;
        }

        ContentRemoved();
        if (ImageRedactor.Redact(_context, image, _resources, inline, _ctm) is not { } redacted)
        {
            _context.ImagesRemoved++;
            _replacements[ordinal] = [];
            return;
        }

        _context.ImagesRedacted++;
        _replacements[ordinal] = Bytes("/" + AddXObject(redacted) + " Do");
    }

    private void Form(int ordinal, PdfStream form, PdfReference reference)
    {
        if (_depth >= MaxFormDepth || (reference != default && !_forms.Add(reference)))
            return; // too deep, or a form drawing itself
        var matrix = PdfMatrix.Identity;
        if (_reader.Get<PdfArray>(form, "Matrix") is { Count: 6 } m)
        {
            Span<double> v = stackalloc double[6];
            for (var i = 0; i < 6; i++)
                v[i] = _reader.Resolve(m[i]) is PdfNumber n ? n.Value : (i is 0 or 3 ? 1 : 0);
            matrix = new PdfMatrix(v[0], v[1], v[2], v[3], v[4], v[5]);
        }

        var resources = _reader.Get<PdfDictionary>(form, "Resources") ?? _resources;
        var result = Run(_context, form.Decode(), resources, matrix.Multiply(_ctm), _depth + 1, _forms);
        if (reference != default)
            _forms.Remove(reference);
        if (result is null)
            return;

        var dictionary = new PdfDictionary();
        foreach (var (key, value) in form.Entries)
        {
            if (Array.IndexOf(StreamOnlyKeys, key.Value) < 0)
                dictionary.Set(key.Value, value);
        }

        if (result.Resources is { } redactedResources)
            dictionary.Set("Resources", redactedResources);
        var copy = _context.Update!.AddStream(dictionary, result.Content);
        _context.Forms++;
        _replacements[ordinal] = Bytes("/" + AddXObject(copy) + " Do");
    }
}
