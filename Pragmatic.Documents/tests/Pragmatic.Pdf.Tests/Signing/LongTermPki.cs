using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     The authority the long-term tests sign under: a root, and a signer and a time-stamping authority that name its OCSP
///     responder and its revocation list. The signature is time-stamped at <see cref="SignatureFiles.Noon" />, and judged on
///     <see cref="Today" />.
/// </summary>
internal static class LongTermPki
{
    public static readonly DateTimeOffset Today = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    public static readonly Uri Responder = new("http://ocsp.test/root");
    public static readonly Uri ListAt = new("http://crl.test/root.crl");
    public static readonly X509Certificate2 Root = TestPki.Root("CN=Long Term Root CA, O=Pragmatic");
    public static readonly X509Certificate2 Signer = TestPki.IssueWithEndpoints("CN=Long Term Signer, O=Pragmatic", Root, Responder, ListAt);
    public static readonly X509Certificate2 Tsa = TestPki.IssueWithEndpoints("CN=Long Term TSA, O=Pragmatic", Root, Responder, ListAt, "1.3.6.1.5.5.7.3.8");
    public static readonly PdfTrustOptions Roots = new() { TrustedRoots = [Root], Now = Today };

    /// <summary>The root's list, issued after the time-stamp: it speaks for the time the signature is judged at.</summary>
    public static byte[] RootCrl(params (X509Certificate2, DateTimeOffset)[] revoked) => TestPki.Crl(Root, Noon.AddHours(1), Noon.AddDays(7), revoked);

    public static PdfValidationDataOptions Supplied => new() { Certificates = [Root], Crls = [RootCrl()] };

    /// <summary>A one-page document signed by <see cref="Signer" />, time-stamped by <see cref="Tsa" /> at noon.</summary>
    public static PdfDocument Stamped(PdfCertification? certification = null)
    {
        var document = Open(Sheets(1));
        Signed(document.Sign(Signer, new PdfSignatureOptions { Timestamp = new InProcessAuthority(Tsa, Noon), Certification = certification }));
        return document;
    }

    /// <summary>The key a DSS gives the nth signature's VRI entry: the SHA-1 of its /Contents string, padding included, in upper-case hex.</summary>
    public static string VriKey(byte[] pdf, int index = 0)
    {
        var r = ByteRange(pdf, index);
        var contents = Convert.FromHexString(Encoding.ASCII.GetString(pdf, (int)r[1] + 1, (int)(r[2] - r[1] - 2)));
        return Convert.ToHexString(SHA1.HashData(contents));
    }

    public static bool Holds(byte[] pdf, string text) => Encoding.Latin1.GetString(pdf).Contains(text, StringComparison.Ordinal);
}
