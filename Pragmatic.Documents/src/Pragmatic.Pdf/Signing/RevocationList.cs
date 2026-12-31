using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A certificate revocation list (RFC 5280 §5): who issued it, the period it speaks for, the certificates it lists and when
///     each was revoked. An entry removed from the list (reason <c>removeFromCRL</c>, a delta list's) is not a revocation. A
///     list speaks for its issuer's certificates only: indirect lists and delegated list signers are not read.
/// </summary>
internal sealed class RevocationList
{
    private const string ReasonCode = "2.5.29.21";
    private const int RemoveFromCrl = 8;

    private readonly ReadOnlyMemory<byte> _issuer;
    private readonly Dictionary<string, DateTimeOffset> _revoked;
    private readonly SignedStructure _signed;

    private RevocationList(SignedStructure signed, ReadOnlyMemory<byte> issuer, DateTimeOffset thisUpdate, DateTimeOffset? nextUpdate, Dictionary<string, DateTimeOffset> revoked)
    {
        _signed = signed;
        _issuer = issuer;
        ThisUpdate = thisUpdate;
        NextUpdate = nextUpdate;
        _revoked = revoked;
    }

    public DateTimeOffset ThisUpdate { get; }

    public DateTimeOffset? NextUpdate { get; }

    /// <summary>The list in <paramref name="der" />; null when the bytes are not one.</summary>
    public static RevocationList? Read(byte[] der)
    {
        try
        {
            var outer = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
            var signed = SignedStructure.Read(outer);
            var tbs = new AsnReader(signed.Signed, AsnEncodingRules.DER).ReadSequence();
            if (tbs.PeekTag() == Asn1Tag.Integer)
                tbs.ReadInteger(); // version
            tbs.ReadSequence(); // signature algorithm, repeated
            var issuer = tbs.ReadEncodedValue();
            var thisUpdate = X509Values.ReadTime(tbs);
            DateTimeOffset? nextUpdate = tbs.HasData && X509Values.IsTime(tbs.PeekTag()) ? X509Values.ReadTime(tbs) : null;
            var revoked = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
            if (tbs.HasData && tbs.PeekTag() == Asn1Tag.Sequence)
            {
                var entries = tbs.ReadSequence();
                while (entries.HasData)
                {
                    var entry = entries.ReadSequence();
                    var serial = X509Values.Serial(entry.ReadIntegerBytes().Span);
                    var at = X509Values.ReadTime(entry);
                    if (!(entry.HasData && Removed(entry.ReadSequence())))
                        revoked[serial] = at;
                }
            }

            return new RevocationList(signed, issuer, thisUpdate, nextUpdate, revoked);
        }
        catch (Exception e) when (e is AsnContentException or CryptographicException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Whether the list is <paramref name="issuer" />'s: named after it, and signed with its key.</summary>
    public bool IsFrom(X509Certificate2 issuer)
        => _issuer.Span.SequenceEqual(issuer.SubjectName.RawData) && _signed.VerifiesWith(issuer);

    /// <summary>When the list says <paramref name="certificate" /> was revoked; null when it does not list it.</summary>
    public DateTimeOffset? RevokedAt(X509Certificate2 certificate) => _revoked.TryGetValue(X509Values.Serial(certificate), out var at) ? at : null;

    private static bool Removed(AsnReader extensions)
    {
        while (extensions.HasData)
        {
            var extension = extensions.ReadSequence();
            if (extension.ReadObjectIdentifier() != ReasonCode)
                continue;
            if (extension.PeekTag() == Asn1Tag.Boolean)
                extension.ReadBoolean();
            var value = new AsnReader(extension.ReadOctetString(), AsnEncodingRules.DER);
            return value.ReadEnumeratedBytes().Span is [RemoveFromCrl];
        }

        return false;
    }
}
