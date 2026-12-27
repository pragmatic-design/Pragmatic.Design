using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Signing (ISO 32000-1 §12.8): an update appended with the signature dictionary, the field and its widget; the byte
///     range covers the whole file but the signature value, which goes into room kept for it and is written last. On an
///     encrypted file the update's objects are encrypted under its key, and the signature value stays plain, as the standard
///     requires: it is written raw, and patched in place.
/// </summary>
internal static class PdfSigner
{
    private const string ByteRangePlaceholder = "[0 0000000000 0000000000 0000000000]";

    /// <summary>The file signed, or why it could not be; nothing is changed on a failure.</summary>
    public static (byte[]? Signed, PdfSignatureError? Error) Sign(PdfDocumentReader reader, X509Certificate2 certificate, PdfSignatureOptions options)
    {
        var session = new PdfEditSession(reader);
        var tree = FormTree.Read(session);
        var existing = tree.Find(options.FieldName);
        if (existing is not null)
        {
            if (existing.Field.Type != PdfFieldType.Signature)
                return (null, Refused(options, PdfSignatureFailure.NotASignatureField, $"The field '{options.FieldName}' is a {existing.Field.Type} field, not a signature field."));
            if (session.Get<PdfDictionary>(session.Lookup(existing.Reference) as PdfDictionary, "V") is not null)
                return (null, Refused(options, PdfSignatureFailure.AlreadySigned, $"The signature field '{options.FieldName}' is signed already."));
        }

        var time = options.SigningTime ?? DateTimeOffset.UtcNow;
        var name = options.SignerName ?? certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);

        // Room for the CMS: the real one over a zero digest, plus a margin for the signature's own size, plus the token's.
        var probe = CmsBuilder.Sign(new byte[32], certificate, options.Chain, options.Format, time, stamp: null);
        var room = probe.Length + 1024 + (options.Timestamp is null ? 0 : options.TimestampRoom);
        var dictionary = new PdfDictionary()
            .Set("Type", "Sig")
            .Set("Filter", "Adobe.PPKLite")
            .Set("SubFilter", options.Format == PdfSignatureFormat.Pades ? "ETSI.CAdES.detached" : "adbe.pkcs7.detached")
            .Set("ByteRange", new PdfRaw(Encoding.ASCII.GetBytes(ByteRangePlaceholder)))
            .Set("Contents", new PdfRaw(Encoding.ASCII.GetBytes("<" + new string('0', room * 2) + ">")))
            .Set("M", new PdfString(Encoding.ASCII.GetBytes(time.UtcDateTime.ToString("'D:'yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture))))
            .SetText("Name", name);
        if (options.Reason is { } reason)
            dictionary.SetText("Reason", reason);
        if (options.Location is { } location)
            dictionary.SetText("Location", location);
        if (options.ContactInfo is { } contact)
            dictionary.SetText("ContactInfo", contact);
        var signature = session.Update.Add(dictionary, PdfCompression.None);
        SignatureField.Place(session, tree, existing, options, signature, options.AppearanceText ?? Appearance(name, time, options.Reason));

        byte[] bytes;
        using (var buffer = new MemoryStream(reader.Data.Length + room * 2 + 8192))
        {
            session.WriteTo(buffer);
            bytes = buffer.ToArray();
        }

        // Where the placeholders landed: the byte range after the original file, the signature value after it.
        var byteRangeAt = IndexOf(bytes, Encoding.ASCII.GetBytes(ByteRangePlaceholder), reader.Data.Length);
        var contentsAt = IndexOf(bytes, "/Contents <"u8, byteRangeAt) + "/Contents ".Length;
        var contentsEnd = contentsAt + 2 + room * 2; // '<', the hex digits, '>'
        var byteRange = string.Create(CultureInfo.InvariantCulture, $"[0 {contentsAt:D10} {contentsEnd:D10} {bytes.Length - contentsEnd:D10}]");
        Encoding.ASCII.GetBytes(byteRange).CopyTo(bytes, byteRangeAt);

        var digest = CmsOids.Hash(HashAlgorithmName.SHA256, bytes.AsMemory(0, contentsAt), bytes.AsMemory(contentsEnd));
        byte[] cms;
        try
        {
            cms = CmsBuilder.Sign(digest, certificate, options.Chain, options.Format, time, options.Timestamp is { } authority ? s => Rfc3161.RequestToken(authority, s) : null);
        }
        catch (TimestampFailedException e)
        {
            return (null, Refused(options, PdfSignatureFailure.TimestampFailed, e.Message));
        }

        if (cms.Length > room)
        {
            // Only a token can outgrow the room: the rest of the signature was measured on the probe.
            return (null, Refused(options, PdfSignatureFailure.TimestampFailed,
                $"The signature with its time-stamp token is {cms.Length} bytes, more than the {room} kept for it: raise {nameof(PdfSignatureOptions.TimestampRoom)}."));
        }

        Encoding.ASCII.GetBytes(Convert.ToHexString(cms)).CopyTo(bytes, contentsAt + 1);
        return (bytes, null);
    }

    /// <summary>The lines a visible signature shows by default: who, when, why.</summary>
    private static string Appearance(string name, DateTimeOffset time, string? reason)
        => string.Create(CultureInfo.InvariantCulture, $"Digitally signed by {name}\n{time.UtcDateTime:yyyy-MM-dd HH:mm} UTC") + (reason is null ? "" : "\n" + reason);

    private static PdfSignatureError Refused(PdfSignatureOptions options, PdfSignatureFailure failure, string reason)
        => new() { Field = options.FieldName, Failure = failure, Reason = reason };

    private static int IndexOf(byte[] haystack, ReadOnlySpan<byte> needle, int from)
    {
        var index = haystack.AsSpan(from).IndexOf(needle);
        return index < 0 ? throw new InvalidOperationException("The signature's placeholder was not found in the update written.") : from + index;
    }
}
