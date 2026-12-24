using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     Copies object graphs out of read documents into a file being written, renumbering every
///     reference once and following them breadth-first, so a chain of thousands of outline items does
///     not recurse. The clones stay in memory and mutable until <see cref="Flush" /> writes them: a
///     merge rewires outline items and page parents before they go out. Streams are copied as they
///     are in the source (filters kept, decrypted when the source was encrypted).
/// </summary>
internal sealed class PdfObjectCopier
{
    private readonly PdfFileWriter _target;
    private readonly Dictionary<(PdfDocumentReader Source, int Number), PdfReference> _map = [];
    private readonly Dictionary<PdfReference, (PdfDocumentReader Source, PdfObject Clone)> _clones = [];
    private readonly Queue<(PdfDocumentReader Source, PdfReference Original, PdfReference Target)> _queue = [];
    private readonly HashSet<PdfReference> _external = [];
    private readonly Dictionary<string, PdfReference> _streamsSeen = [];
    private readonly HashSet<(PdfDocumentReader Source, int Number)> _judging = [];

    public PdfObjectCopier(PdfFileWriter target) => _target = target;

    /// <summary>True to deflate streams the source left uncompressed (anything without a filter and longer than a line).</summary>
    public bool RecompressStreams { get; init; }

    /// <summary>True to write identical streams (same dictionary, same bytes: a font or image embedded twice) once, the copies pointing at the first.</summary>
    public bool DeduplicateStreams { get; init; }

    /// <summary>Declares that an object of the source is written by the caller under <paramref name="target" />: references to it map there and it is not copied.</summary>
    public void MapExternally(PdfDocumentReader source, PdfReference original, PdfReference target)
    {
        _map[(source, original.Number)] = target;
        _external.Add(target);
    }

    public bool IsMapped(PdfDocumentReader source, PdfReference original) => _map.ContainsKey((source, original.Number));

    /// <summary>The target reference an object of the source gets; the object is queued for copying the first time.</summary>
    public PdfReference Reference(PdfDocumentReader source, PdfReference original)
    {
        if (_map.TryGetValue((source, original.Number), out var mapped))
            return mapped;
        if (DeduplicateStreams && !_judging.Contains((source, original.Number)) && source.GetObject(original) is PdfStream { Raw.Length: >= 256 } stream)
            return ReferenceStream(source, original, stream);
        var target = _target.Allocate();
        _map[(source, original.Number)] = target;
        _queue.Enqueue((source, original, target));
        return target;
    }

    /// <summary>
    ///     A stream is judged the first time it is asked for, so every referrer gets the first copy's reference: the clones,
    ///     and also a page dictionary the caller writes itself, which a redirect applied at <see cref="Flush" /> cannot reach.
    /// </summary>
    private PdfReference ReferenceStream(PdfDocumentReader source, PdfReference original, PdfStream stream)
    {
        // A stream whose dictionary leads back to it is copied as it is the second time round, not judged again.
        _judging.Add((source, original.Number));
        var clone = (PdfStream)Copy(source, stream);
        _judging.Remove((source, original.Number));
        if (_map.TryGetValue((source, original.Number), out var mapped))
            return mapped; // reached through its own dictionary, and mapped there

        var key = StreamKey(clone);
        if (!_streamsSeen.TryGetValue(key, out var target))
        {
            target = _target.Allocate();
            _streamsSeen[key] = target;
            _clones[target] = (source, clone);
        }

        _map[(source, original.Number)] = target;
        return target;
    }

    /// <summary>A deep copy of a direct object, every reference in it mapped (and queued).</summary>
    public PdfObject Copy(PdfDocumentReader source, PdfObject value)
    {
        switch (value)
        {
            case PdfIndirect indirect:
                return new PdfIndirect(Reference(source, indirect.Reference));
            case PdfArray array:
                var items = new PdfArray(array.Count);
                for (var i = 0; i < array.Count; i++)
                    items.Add(Copy(source, array[i]));
                return items;
            case PdfStream stream:
                var streamDictionary = new PdfDictionary();
                foreach (var (key, entry) in stream.Entries)
                {
                    if (key.Value != "Length")
                        streamDictionary.Set(key.Value, Copy(source, entry));
                }

                return new PdfStream(streamDictionary, stream.Raw, null);
            case PdfDictionary dictionary:
                var copy = new PdfDictionary();
                foreach (var (key, entry) in dictionary.Entries)
                    copy.Set(key.Value, Copy(source, entry));
                return copy;
            default:
                return value; // numbers, names, strings, booleans, null: immutable
        }
    }

    /// <summary>Copies everything queued, and what that reaches, into clones held for writing.</summary>
    public void Drain()
    {
        while (_queue.TryDequeue(out var item))
        {
            var (source, original, target) = item;
            _clones[target] = (source, Copy(source, source.GetObject(original)));
        }
    }

    private static string StreamKey(PdfStream stream)
    {
        var dictionary = new System.Buffers.ArrayBufferWriter<byte>(256);
        stream.WriteTo(dictionary); // the dictionary alone: a PdfStream writes as its dictionary
        var hash = System.Security.Cryptography.SHA256.HashData(stream.Raw.Span);
        return Convert.ToHexString(hash) + "|" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(dictionary.WrittenSpan));
    }

    /// <summary>The clone an object of the source got, after <see cref="Drain" />, to change before it is written.</summary>
    public PdfObject? Clone(PdfDocumentReader source, PdfReference original)
        => _map.TryGetValue((source, original.Number), out var target) && _clones.TryGetValue(target, out var clone) ? clone.Clone : null;

    /// <summary>Writes every clone. Drains first, so nothing queued is left behind.</summary>
    public void Flush()
    {
        Drain();
        foreach (var (reference, (_, clone)) in _clones)
        {
            if (clone is PdfStream stream)
            {
                var recompress = RecompressStreams && stream["Filter"] is null && stream.Raw.Length > 64;
                _target.WriteStream(reference, stream, stream.Raw.Span, recompress ? PdfCompression.Flate : PdfCompression.None);
            }
            else
            {
                _target.Write(reference, clone);
            }
        }

        _clones.Clear();
    }
}
