using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Security;

/// <summary>
///     The crypt filters of an encryption dictionary (ISO 32000-1 §7.6.5): the method for streams, strings and embedded files,
///     and every named filter a stream's own <c>/Crypt</c> filter may ask for. Before version 4 there are none, and one method
///     applies to everything.
/// </summary>
internal sealed record CryptFilterSet(CryptMethod Streams, CryptMethod Strings, CryptMethod Embedded, IReadOnlyDictionary<string, CryptMethod> Named, int LengthBits)
{
    /// <summary>
    ///     Reads the filters of <paramref name="encrypt" />; <paramref name="legacy" /> is the method before version 4. The key
    ///     length is the one the filter for streams states, or for strings, or <paramref name="lengthBits" /> without one.
    /// </summary>
    public static CryptFilterSet Read(PdfDocumentReader document, PdfDictionary encrypt, int version, int lengthBits, CryptMethod legacy)
    {
        if (version < 4)
            return new CryptFilterSet(legacy, legacy, legacy, new Dictionary<string, CryptMethod>(), lengthBits);

        var filters = document.Get<PdfDictionary>(encrypt, "CF");
        var named = new Dictionary<string, CryptMethod>();
        if (filters is not null)
        {
            foreach (var (key, _) in filters.Entries)
                named[key.Value] = MethodOf(document, document.Get<PdfDictionary>(filters, key.Value));
        }

        var streamName = document.Get<PdfName>(encrypt, "StmF")?.Value ?? "Identity";
        var stringName = document.Get<PdfName>(encrypt, "StrF")?.Value ?? "Identity";
        var embeddedName = document.Get<PdfName>(encrypt, "EFF")?.Value ?? streamName;
        var keyed = new[] { streamName, stringName, embeddedName }.FirstOrDefault(n => n != "Identity");
        if (keyed is not null && document.Get<PdfNumber>(document.Get<PdfDictionary>(filters, keyed), "Length") is { } length)
            lengthBits = length.Value <= 32 ? (int)length.Value * 8 : (int)length.Value; // the standard counts bytes (5 to 32); pyHanko writes bits
        return new CryptFilterSet(MethodNamed(named, streamName), MethodNamed(named, stringName), MethodNamed(named, embeddedName), named, lengthBits);
    }

    private static CryptMethod MethodNamed(Dictionary<string, CryptMethod> named, string name)
    {
        if (name == "Identity")
            return CryptMethod.None;
        return named.TryGetValue(name, out var method)
            ? method
            : throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"The encryption names the crypt filter /{name}, which its /CF does not define.");
    }

    private static CryptMethod MethodOf(PdfDocumentReader document, PdfDictionary? filter)
    {
        var method = document.Get<PdfName>(filter, "CFM")?.Value ?? "None";
        return method switch
        {
            "V2" => CryptMethod.Rc4,
            "AESV2" => CryptMethod.AesV2,
            "AESV3" => CryptMethod.AesV3,
            "None" => CryptMethod.None,
            _ => throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"Unknown crypt filter method /{method}."),
        };
    }
}
