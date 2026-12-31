using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Signing (ISO 32000-1 §12.8): an update appended with the signature dictionary, the field and its widget; the byte
///     range covers the whole file but the signature value, which goes into room kept for it and is written last. On an
///     encrypted file the update's objects are encrypted under its key, and the signature value stays plain, as the standard
///     requires: it is written raw, and patched in place. Three steps, so the key can be elsewhere: <see cref="Prepare" />
///     writes the file and hands out the hash to sign, <see cref="Complete" /> takes the signature value back,
///     <see cref="Embed" /> takes a whole CMS.
/// </summary>
internal static class PdfSigner
{
    private const string ByteRangePlaceholder = "[0 0000000000 0000000000 0000000000]";

    // A token's size moves by a few bytes from one request to the next (serial number, nonce, time precision).
    private const int MeasuredTokenMargin = 256;

    /// <summary>The file written with room for the signature, or why it could not be; nothing is changed on a failure.</summary>
    /// <exception cref="ArgumentException">The appearance image is neither a PNG nor a JPEG this library reads.</exception>
    public static (PreparedFile? File, PdfSignatureError? Error) Prepare(PdfDocumentReader reader, X509Certificate2 certificate, PdfSignatureOptions options)
    {
        var image = Image(options);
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

        if (Forbidden(session, tree, options) is { } forbidden)
            return (null, forbidden);
        var fieldLock = options.FieldLock
                        ?? (existing is null ? null : SignaturePermissions.ReadLock(session, session.Get<PdfDictionary>(session.Lookup(existing.Reference) as PdfDictionary, "Lock")));

        var time = options.SigningTime ?? DateTimeOffset.UtcNow;
        var name = options.SignerName ?? certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        var longest = CmsBuilder.LongestSignature(certificate);
        int tokenRoom;
        try
        {
            tokenRoom = TokenRoom(options, longest);
        }
        catch (TimestampFailedException e)
        {
            return (null, Refused(options, PdfSignatureFailure.TimestampFailed, e.Message));
        }

        // Room for the CMS: one over a zero digest with the longest value the key gives, a margin, and the token's room.
        var probe = CmsBuilder.Assemble(CmsBuilder.SignedAttributes(new byte[32], certificate, options.Format, time), new byte[longest], certificate, options.Chain, token: null);
        var room = probe.Length + 1024 + tokenRoom;
        var dictionary = WithRoom(new PdfDictionary()
                .Set("Type", "Sig")
                .Set("Filter", "Adobe.PPKLite")
                .Set("SubFilter", options.Format == PdfSignatureFormat.Pades ? "ETSI.CAdES.detached" : "adbe.pkcs7.detached"), room)
            .Set("M",new PdfString(Encoding.ASCII.GetBytes(time.UtcDateTime.ToString("'D:'yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture))))
            .SetText("Name", name);
        if (options.Reason is { } reason)
            dictionary.SetText("Reason", reason);
        if (options.Location is { } location)
            dictionary.SetText("Location", location);
        if (options.ContactInfo is { } contact)
            dictionary.SetText("ContactInfo", contact);
        if (SignaturePermissions.References(options.Certification, fieldLock, reader.Trailer["Root"]) is { } references)
            dictionary.Set("Reference", references);
        var signature = session.Update.Add(dictionary, PdfCompression.None);
        SignatureField.Place(session, tree, existing, options, signature, options.AppearanceText ?? Appearance(name, time, options.Reason), image);
        if (options.Certification is not null)
        {
            // The catalog as the field's placing left it: its /Perms names the certification (§12.8.4).
            var catalog = FormObjects.Copy(session.Catalog);
            catalog.Set("Perms", FormObjects.Copy(session.Get<PdfDictionary>(catalog, "Perms")).Set("DocMDP", signature));
            session.ReplaceCatalog(catalog);
        }

        var (bytes, contentsAt, contentsEnd) = WriteWithRoom(session, reader, room);
        var digest = CmsOids.Hash(HashAlgorithmName.SHA256, bytes.AsMemory(0, contentsAt), bytes.AsMemory(contentsEnd));
        var signedAttributes = CmsBuilder.SignedAttributes(digest, certificate, options.Format, time);
        return (new PreparedFile(bytes, contentsAt, room, digest, signedAttributes, SHA256.HashData(signedAttributes), certificate, options), null);
    }

    /// <summary>
    ///     The file signed with <paramref name="value" />, the signature over <see cref="PreparedFile.HashToSign" />, time-stamped
    ///     when the options ask; or why not.
    /// </summary>
    public static (byte[]? Signed, PdfSignatureError? Error) Complete(PreparedFile file, byte[] value)
    {
        var options = file.Options;
        if (SignatureValue.Check(file.Certificate, file.HashToSign, value) is not { } checkedValue)
        {
            return (null, Refused(options, PdfSignatureFailure.SignatureInvalid,
                "The signature value does not verify over the hash handed out with the certificate's public key."));
        }

        byte[]? token = null;
        if (options.Timestamp is { } authority)
        {
            try
            {
                token = Rfc3161.RequestToken(authority, checkedValue);
            }
            catch (TimestampFailedException e)
            {
                return (null, Refused(options, PdfSignatureFailure.TimestampFailed, e.Message));
            }
        }

        var cms = CmsBuilder.Assemble(file.SignedAttributes, checkedValue, file.Certificate, options.Chain, token);
        if (cms.Length > file.Room && token is not null)
        {
            // Only a token can outgrow the room: the rest of the signature was measured on the probe.
            return (null, Refused(options, PdfSignatureFailure.TimestampFailed,
                $"The signature with its time-stamp token is {cms.Length} bytes, more than the {file.Room} kept for it: raise {nameof(PdfSignatureOptions.TimestampRoom)} or set {nameof(PdfSignatureOptions.MeasureTimestampRoom)}."));
        }

        return Embed(file, cms);
    }

    /// <summary>The file with <paramref name="cms" /> written into its room, unchecked; or why it does not fit.</summary>
    public static (byte[]? Signed, PdfSignatureError? Error) Embed(PreparedFile file, byte[] cms)
    {
        if (cms.Length > file.Room)
        {
            return (null, Refused(file.Options, PdfSignatureFailure.SignatureTooLarge,
                $"The signature is {cms.Length} bytes, more than the {file.Room} kept for it."));
        }

        var bytes = file.Bytes.ToArray();
        Encoding.ASCII.GetBytes(Convert.ToHexString(cms)).CopyTo(bytes, file.ContentsAt + 1);
        return (bytes, null);
    }

    /// <summary>The dictionary with the placeholders of a value <paramref name="room" /> bytes long and of the byte range that covers the rest.</summary>
    public static PdfDictionary WithRoom(PdfDictionary dictionary, int room)
        => dictionary
            .Set("ByteRange", new PdfRaw(Encoding.ASCII.GetBytes(ByteRangePlaceholder)))
            .Set("Contents", new PdfRaw(Encoding.ASCII.GetBytes("<" + new string('0', room * 2) + ">")));

    /// <summary>
    ///     The session's update written after the file, with the byte range patched in: everything but the value, which starts at
    ///     <c>ContentsAt</c> (its '&lt;') and ends before <c>ContentsEnd</c>.
    /// </summary>
    public static (byte[] Bytes, int ContentsAt, int ContentsEnd) WriteWithRoom(PdfEditSession session, PdfDocumentReader reader, int room)
    {
        byte[] bytes;
        using (var buffer = new MemoryStream(reader.Data.Length + room * 2 + 8192))
        {
            session.WriteTo(buffer);
            bytes = buffer.ToArray();
        }

        // Where the placeholders landed: the byte range after the original file, the value after it.
        var byteRangeAt = IndexOf(bytes, Encoding.ASCII.GetBytes(ByteRangePlaceholder), reader.Data.Length);
        var contentsAt = IndexOf(bytes, "/Contents <"u8, byteRangeAt) + "/Contents ".Length;
        var contentsEnd = contentsAt + 2 + room * 2; // '<', the hex digits, '>'
        var byteRange = string.Create(CultureInfo.InvariantCulture, $"[0 {contentsAt:D10} {contentsEnd:D10} {bytes.Length - contentsEnd:D10}]");
        Encoding.ASCII.GetBytes(byteRange).CopyTo(bytes, byteRangeAt);
        return (bytes, contentsAt, contentsEnd);
    }

    /// <summary>A CMS made elsewhere, checked over the bytes the prepared file covers: the digest it signed, and its signature.</summary>
    public static CmsCheck Check(PreparedFile file, byte[] cms)
        => CmsVerifier.Verify(cms, a => CmsOids.Hash(a, file.Bytes.AsMemory(0, file.ContentsAt), file.Bytes.AsMemory(file.ContentsEnd)));

    /// <summary>
    ///     The room for the token: none without an authority; the size of a token asked for over a value as long as the
    ///     signature's when the options ask to measure it; the fixed room otherwise.
    /// </summary>
    /// <exception cref="TimestampFailedException">The authority failed the probe.</exception>
    private static int TokenRoom(PdfSignatureOptions options, int signatureLength)
    {
        if (options.Timestamp is not { } authority)
            return 0;
        if (!options.MeasureTimestampRoom)
            return options.TimestampRoom;
        return MeasuredRoom(Rfc3161.RequestToken(authority, RandomNumberGenerator.GetBytes(signatureLength)).Length);
    }

    /// <summary>
    ///     Why the document's permissions refuse this signature: a certification of a document certified or signed already
    ///     (it must be the first signature, §12.8.2.2.1), or any signature on one certified to permit no change.
    /// </summary>
    private static PdfSignatureError? Forbidden(PdfEditSession session, FormTree tree, PdfSignatureOptions options)
    {
        var certified = SignaturePermissions.DocumentCertification(session);
        if (options.Certification is not null && certified is not null)
            return Refused(options, PdfSignatureFailure.CertificationRefused, "The document is certified already, and a document has one certification.");
        if (options.Certification is not null && SignaturePermissions.AnySigned(session, tree))
            return Refused(options, PdfSignatureFailure.CertificationRefused, "The document is signed already, and a certification must be its first signature.");
        return certified == PdfCertification.NoChanges
            ? Refused(options, PdfSignatureFailure.ChangesNotPermitted, "The document's certification permits no change, and another signature is one.")
            : null;
    }

    /// <summary>The appearance image, opened before anything is written.</summary>
    private static PdfImage? Image(PdfSignatureOptions options)
    {
        if (options.AppearanceImage is not { } bytes)
            return null;
        try
        {
            return PdfImage.Open(bytes.Span);
        }
        catch (PdfImageException e)
        {
            throw new ArgumentException($"The appearance image is neither a PNG nor a JPEG this library reads: {e.Message}", nameof(options), e);
        }
    }

    /// <summary>The lines a visible signature shows by default: who, when, why.</summary>
    private static string Appearance(string name, DateTimeOffset time, string? reason)
        => string.Create(CultureInfo.InvariantCulture, $"Digitally signed by {name}\n{time.UtcDateTime:yyyy-MM-dd HH:mm} UTC") + (reason is null ? "" : "\n" + reason);

    private static PdfSignatureError Refused(PdfSignatureOptions options, PdfSignatureFailure failure, string reason)
        => new() { Field = options.FieldName, Failure = failure, Reason = reason };

    /// <summary>The token room a measured probe asks for: the token's size and a margin for the next one's.</summary>
    public static int MeasuredRoom(int tokenLength) => tokenLength + MeasuredTokenMargin;

    private static int IndexOf(byte[] haystack, ReadOnlySpan<byte> needle, int from)
    {
        var index = haystack.AsSpan(from).IndexOf(needle);
        return index < 0 ? throw new InvalidOperationException("The signature's placeholder was not found in the update written.") : from + index;
    }
}
