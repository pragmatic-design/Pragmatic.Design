using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A document time-stamp (ISO 32000-2 §12.8.5, PAdES B-LTA): an update with a <c>/DocTimeStamp</c> dictionary in a new,
///     invisible signature field, whose value is an RFC 3161 token over the SHA-256 of everything its byte range covers, the
///     file as it stood and the update itself. Nobody signs it: the authority's token is the value.
/// </summary>
internal static class DocumentTimestamper
{
    private const string DefaultName = "DocumentTimestamp";

    /// <summary>The file with the time-stamp, or why it could not be stamped; nothing is changed on a failure.</summary>
    public static (byte[]? Stamped, PdfSignatureError? Error) Stamp(PdfDocumentReader reader, IPdfTimestampAuthority authority, PdfDocumentTimestampOptions options)
    {
        var session = new PdfEditSession(reader);
        var tree = FormTree.Read(session);
        var name = options.FieldName ?? FreeName(tree);
        if (tree.Find(name) is not null)
            return (null, Refused(name, PdfSignatureFailure.AlreadySigned, $"The document has a field named '{name}' already: a time-stamp fills a new one."));

        int room;
        try
        {
            room = options.MeasureTimestampRoom
                ? PdfSigner.MeasuredRoom(Rfc3161.RequestTokenOver(authority, RandomNumberGenerator.GetBytes(32)).Length)
                : options.TimestampRoom;
        }
        catch (TimestampFailedException e)
        {
            return (null, Refused(name, PdfSignatureFailure.TimestampFailed, e.Message));
        }

        var dictionary = PdfSigner.WithRoom(new PdfDictionary()
            .Set("Type", "DocTimeStamp")
            .Set("Filter", "Adobe.PPKLite")
            .Set("SubFilter", "ETSI.RFC3161"), room);
        var value = session.Update.Add(dictionary, PdfCompression.None);
        SignatureField.Place(session, tree, existing: null, new PdfSignatureOptions { FieldName = name }, value, appearance: "", image: null);
        var (bytes, contentsAt, contentsEnd) = PdfSigner.WriteWithRoom(session, reader, room);

        byte[] token;
        try
        {
            token = Rfc3161.RequestTokenOver(authority, CmsOids.Hash(HashAlgorithmName.SHA256, bytes.AsMemory(0, contentsAt), bytes.AsMemory(contentsEnd)));
        }
        catch (TimestampFailedException e)
        {
            return (null, Refused(name, PdfSignatureFailure.TimestampFailed, e.Message));
        }

        if (token.Length > room)
        {
            return (null, Refused(name, PdfSignatureFailure.TimestampFailed,
                $"The time-stamp token is {token.Length} bytes, more than the {room} kept for it: raise {nameof(PdfDocumentTimestampOptions.TimestampRoom)} or set {nameof(PdfDocumentTimestampOptions.MeasureTimestampRoom)}."));
        }

        Encoding.ASCII.GetBytes(Convert.ToHexString(token)).CopyTo(bytes, contentsAt + 1);
        return (bytes, null);
    }

    private static string FreeName(FormTree tree)
    {
        for (var n = 1; ; n++)
        {
            var name = DefaultName + n.ToString(CultureInfo.InvariantCulture);
            if (tree.Find(name) is null)
                return name;
        }
    }

    private static PdfSignatureError Refused(string field, PdfSignatureFailure failure, string reason) => new() { Field = field, Failure = failure, Reason = reason };
}
