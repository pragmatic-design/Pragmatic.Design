using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Tests.Signing;
using Pragmatic.Result;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The long-term signatures this library writes, judged by pyHanko with no network: a B-LT file validates with revocation
///     required from the data it stores, now and in a validation simulated years ahead; a B-LTA file passes the ETSI
///     long-term validation with its document time-stamp as the evidence record; and a signature made in two steps verifies
///     as any other. Each check has its control, the same file without the data. The authority is the test's own, at today's date.
/// </summary>
[Collection(PyHankoCollection.Name)]
public class PyHankoSignatureTests(PyHankoFixture pyHanko)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly Uri Responder = new("http://ocsp.test/root");
    private static readonly Uri ListAt = new("http://crl.test/root.crl");
    private static readonly X509Certificate2 Root = TestPki.Root("CN=pyHanko Test Root, O=Pragmatic");
    private static readonly X509Certificate2 Signer = TestPki.IssueWithEndpoints("CN=pyHanko Test Signer, O=Pragmatic", Root, Responder, ListAt);
    private static readonly X509Certificate2 Tsa = TestPki.IssueWithEndpoints("CN=pyHanko Test TSA, O=Pragmatic", Root, Responder, ListAt, "1.3.6.1.5.5.7.3.8");

    private static PdfValidationDataOptions Data => new() { Certificates = [Root], Crls = [TestPki.Crl(Root, Now.AddMinutes(-5), Now.AddDays(7))] };

    [Fact]
    public async Task A_b_lt_file_validates_with_revocation_required_from_its_dss_alone()
    {
        var document = Stamped();
        Ok(document.AddValidationData(Data));

        var verdict = Assert.Single(await pyHanko.ValidateAsync(Saved(document), Root, "lt"));

        Assert.True(verdict.GetProperty("bottom_line").GetBoolean(), verdict.ToString());
    }

    [Fact]
    public async Task Without_its_dss_the_same_signature_does_not_validate_with_revocation_required()
    {
        var verdict = Assert.Single(await pyHanko.ValidateAsync(Saved(Stamped()), Root, "lt"));

        Assert.False(verdict.GetProperty("bottom_line").GetBoolean(), verdict.ToString());
    }

    [Fact]
    public async Task A_b_lt_file_holds_what_a_validation_years_ahead_needs()
    {
        var document = Stamped();
        Ok(document.AddValidationData(Data));

        var verdict = Assert.Single(await pyHanko.ValidateAsync(Saved(document), Root, "future"));

        Assert.True(Passed(verdict), verdict.ToString());
    }

    [Fact]
    public async Task Without_validation_data_a_validation_years_ahead_does_not_pass()
    {
        var verdict = Assert.Single(await pyHanko.ValidateAsync(Saved(Stamped()), Root, "future"));

        Assert.False(Passed(verdict), verdict.ToString());
    }

    [Fact]
    public async Task A_b_lta_file_passes_with_its_document_time_stamp_as_the_evidence_record()
    {
        var document = Stamped();
        Ok(document.AddValidationData(Data));
        Ok(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Now)));
        Ok(document.AddValidationData(Data));

        var verdict = Assert.Single(await pyHanko.ValidateAsync(Saved(document), Root, "ades"));

        Assert.True(Passed(verdict), verdict.ToString());
        Assert.True(verdict.GetProperty("evidence_record").GetBoolean(), verdict.ToString());
    }

    [Fact]
    public async Task Without_a_document_time_stamp_the_etsi_long_term_validation_finds_no_proof_of_existence()
    {
        var document = Stamped();
        Ok(document.AddValidationData(Data));

        var verdict = Assert.Single(await pyHanko.ValidateAsync(Saved(document), Root, "ades"));

        Assert.Equal("NO_POE", verdict.GetProperty("subindication").GetString());
    }

    [Fact]
    public async Task A_signature_made_in_two_steps_verifies_intact_valid_and_trusted()
    {
        var document = PdfDocument.Open(Sheet()).Value;
        var prepared = document.PrepareSignature(X509CertificateLoader.LoadCertificate(Signer.RawData), new PdfSignatureOptions { Timestamp = new InProcessAuthority(Tsa, Now) }).Value;
        using var key = Signer.GetRSAPrivateKey()!;
        Ok(document.EmbedSignature(prepared, key.SignHash(prepared.HashToSign, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));

        var pdf = Saved(document);
        var verdict = Assert.Single(await pyHanko.ValidateAsync(pdf, Root, "basic"));

        var ours = Assert.Single(PdfDocument.Open(pdf).Value.ReadSignatures(new PdfTrustOptions { TrustedRoots = [Root], Crls = Data.Crls }).Value);
        Assert.True(ours.IsValid, ours.Problem);
        Assert.True(ours.Trust?.IsTrusted, ours.Trust?.Problem);
        Assert.True(verdict.GetProperty("intact").GetBoolean(), verdict.ToString());
        Assert.True(verdict.GetProperty("valid").GetBoolean(), verdict.ToString());
        Assert.True(verdict.GetProperty("trusted").GetBoolean(), verdict.ToString());
        Assert.Equal("ENTIRE_FILE", verdict.GetProperty("coverage").GetString());
    }

    private static bool Passed(JsonElement verdict) => verdict.GetProperty("status").GetString() == "PASSED";

    private static PdfDocument Stamped()
    {
        var document = PdfDocument.Open(Sheet()).Value;
        Ok(document.Sign(Signer, new PdfSignatureOptions { Timestamp = new InProcessAuthority(Tsa, Now) }));
        return document;
    }

    private static byte[] Saved(PdfDocument document) => document.SaveIncremental().Value;

    /// <summary>A one-page document from the renderer, so the file pyHanko reads is one this repository writes end to end.</summary>
    private static byte[] Sheet() => PdfRenderer.Render(RichSample.Build(), RichSample.Resources, new PdfRenderOptions { PreferPackagedFonts = true });

    private static void Ok(VoidResult<PdfSignatureError, PdfReadError> result)
    {
        Assert.False(result.TryGetError1(out var refused), refused?.Reason);
        Assert.False(result.TryGetError2(out var read), read?.Reason);
    }
}
