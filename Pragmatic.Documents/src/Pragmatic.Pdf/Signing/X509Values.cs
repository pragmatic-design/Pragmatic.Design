using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>Values revocation data compares certificates by: times as RFC 5280 writes them, and serial numbers as numbers.</summary>
internal static class X509Values
{
    /// <summary>A <c>Time</c> (RFC 5280 §4.1.2.5): UTCTime or GeneralizedTime.</summary>
    public static DateTimeOffset ReadTime(AsnReader reader)
        => reader.PeekTag() == Asn1Tag.UtcTime ? reader.ReadUtcTime() : reader.ReadGeneralizedTime();

    /// <summary>Whether the next element is a <c>Time</c>.</summary>
    public static bool IsTime(Asn1Tag tag) => tag == Asn1Tag.UtcTime || tag == Asn1Tag.GeneralizedTime;

    /// <summary>A serial number as hex digits without the sign byte DER may lead with, so the same number reads the same wherever it is written.</summary>
    public static string Serial(ReadOnlySpan<byte> integer)
    {
        while (integer.Length > 1 && integer[0] == 0)
            integer = integer[1..];
        return Convert.ToHexString(integer);
    }

    public static string Serial(X509Certificate2 certificate) => Serial(certificate.SerialNumberBytes.Span);

    /// <summary>A time as a problem message states it: UTC, sortable, the same in every culture.</summary>
    public static string Format(DateTimeOffset time) => time.UtcDateTime.ToString("u", CultureInfo.InvariantCulture);

    /// <summary>Whether <paramref name="certificate" />'s issuer is <paramref name="issuer" /> by name, as DER bytes.</summary>
    public static bool IssuedBy(X509Certificate2 certificate, X509Certificate2 issuer)
        => certificate.IssuerName.RawData.AsSpan().SequenceEqual(issuer.SubjectName.RawData);
}
