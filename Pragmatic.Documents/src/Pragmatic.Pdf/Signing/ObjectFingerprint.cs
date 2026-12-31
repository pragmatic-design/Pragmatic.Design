using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A digest of what an object holds, followed through its references: two revisions that hold the same content under other
///     object numbers digest alike, and one changed value anywhere below changes it. Keys pointing back up a tree (<c>/Parent</c>,
///     an annotation's or a structure element's <c>/P</c>) are left out, so a page does not digest its whole document; each
///     object is digested once, and a cycle that remains is cut where it closes. A reference to a page, or to an annotation,
///     from anywhere else (a destination, an outline item, a structure element) digests as which one it is, not as what it
///     holds: pages and annotations are judged on their own, and a filled field would otherwise change every outline that
///     points at its page.
/// </summary>
internal sealed class ObjectFingerprint
{
    private const int MaxDepth = 64;

    private readonly PdfEditSession _session;
    private readonly Dictionary<int, int> _pages = []; // object number → page number
    private readonly Dictionary<int, byte[]> _digests = [];
    private readonly HashSet<int> _open = [];
    private readonly ArrayBufferWriter<byte> _scratch = new();

    public ObjectFingerprint(PdfEditSession session)
    {
        _session = session;
        for (var p = 0; p < session.Pages.Count; p++)
            _pages.TryAdd(session.Pages[p].Reference.Number, p + 1);
    }

    /// <summary>The digest of <paramref name="value" />, leaving out the keys named on its own dictionary.</summary>
    public byte[] Of(PdfObject? value, params ReadOnlySpan<string> skip)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Write(hash, value, skip, 0);
        return hash.GetHashAndReset();
    }

    private void Write(IncrementalHash hash, PdfObject? value, ReadOnlySpan<string> skip, int depth)
    {
        _session.Reader.Budget.CheckTime();
        switch (value)
        {
            case PdfIndirect indirect:
                hash.AppendData("R"u8);
                hash.AppendData(Referenced(indirect.Reference, depth));
                break;
            case PdfDictionary dictionary:
                WriteDictionary(hash, dictionary, skip, depth);
                break;
            case PdfArray array:
                hash.AppendData("["u8);
                for (var i = 0; i < array.Count; i++)
                    Write(hash, array[i], [], depth + 1);
                hash.AppendData("]"u8);
                break;
            case null or PdfNull:
                hash.AppendData("null"u8);
                break;
            default:
                _scratch.Clear();
                value.WriteTo(_scratch);
                hash.AppendData(_scratch.WrittenSpan);
                hash.AppendData(" "u8);
                break;
        }
    }

    private byte[] Referenced(PdfReference reference, int depth)
    {
        if (_digests.TryGetValue(reference.Number, out var known))
            return known;
        if (_pages.TryGetValue(reference.Number, out var page))
            return Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"page {page}"));
        if (depth > MaxDepth || !_open.Add(reference.Number))
            return "cycle"u8.ToArray();
        var target = _session.Lookup(reference);
        if (target is PdfDictionary annotation && annotation["Subtype"] is not null && annotation["Rect"] is not null)
        {
            _open.Remove(reference.Number);
            return Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"annotation {reference.Number}"));
        }

        using var inner = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Write(inner, target, [], depth + 1);
        var digest = inner.GetHashAndReset();
        _open.Remove(reference.Number);
        _digests[reference.Number] = digest;
        return digest;
    }

    private void WriteDictionary(IncrementalHash hash, PdfDictionary dictionary, ReadOnlySpan<string> skip, int depth)
    {
        var keys = new List<PdfName>(dictionary.Count);
        foreach (var (key, _) in dictionary.Entries)
        {
            if (key.Value is not ("Parent" or "P") && !Skipped(key.Value, skip))
                keys.Add(key);
        }

        keys.Sort(static (a, b) => string.CompareOrdinal(a.Value, b.Value));
        hash.AppendData("<<"u8);
        foreach (var key in keys)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(key.Value));
            hash.AppendData(" "u8);
            Write(hash, dictionary[key.Value], [], depth + 1);
        }

        hash.AppendData(">>"u8);
        if (dictionary is PdfStream stream)
        {
            hash.AppendData("stream"u8);
            hash.AppendData(stream.Raw.Span);
        }
    }

    private static bool Skipped(string key, ReadOnlySpan<string> skip)
    {
        foreach (var name in skip)
        {
            if (string.Equals(name, key, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
