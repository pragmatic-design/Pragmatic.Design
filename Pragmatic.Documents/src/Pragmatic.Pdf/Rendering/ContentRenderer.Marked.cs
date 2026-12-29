using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    private const int MaxMarkedDepth = 256;

    // The open marked-content sequences (§14.6), each true when it hides what it holds: optional content that is off.
    private readonly Stack<bool> _marked = new();
    private int _hiddenSequences;
    private int _uncountedSequences;
    private OptionalContent? _optional;

    /// <summary>Whether what is painted now is inside optional content that is off, and so not drawn.</summary>
    private bool Hidden => _hiddenSequences > 0;

    private OptionalContent Optional => _optional ??= OptionalContent.Of(reader);

    // BMC, BDC and EMC; MP and DP mark a point and change nothing drawn.
    private bool MarkedOperator(ReadOnlySpan<byte> op, PdfDictionary? resources)
    {
        switch (op)
        {
            case [(byte)'B', (byte)'M', (byte)'C']:
                Open(hides: false);
                return true;
            case [(byte)'B', (byte)'D', (byte)'C']:
                Open(_operands.Count >= 2 && _operands[^2] is PdfName { Value: "OC" } && Optional.Hides(Properties(resources, _operands[^1])));
                return true;
            case [(byte)'E', (byte)'M', (byte)'C']:
                Close();
                return true;
            default:
                return false;
        }
    }

    // The property list of BDC: a name in the resources' /Properties, or the dictionary itself.
    private PdfObject? Properties(PdfDictionary? resources, PdfObject operand) => operand switch
    {
        PdfName name => reader.Get<PdfDictionary>(resources, "Properties")?[name.Value],
        PdfDictionary dictionary => dictionary,
        _ => null,
    };

    private void Open(bool hides)
    {
        if (_marked.Count >= MaxMarkedDepth)
        {
            _uncountedSequences++;
            return;
        }

        _marked.Push(hides);
        if (hides)
            _hiddenSequences++;
    }

    private void Close()
    {
        if (_uncountedSequences > 0)
            _uncountedSequences--;
        else if (_marked.Count > 0 && _marked.Pop())
            _hiddenSequences--;
    }

    /// <summary>Whether an XObject's own <c>/OC</c> entry (§8.11.3.3) hides it.</summary>
    private bool HiddenXObject(PdfDictionary xobject) => xobject["OC"] is { } membership && Optional.Hides(membership);
}
