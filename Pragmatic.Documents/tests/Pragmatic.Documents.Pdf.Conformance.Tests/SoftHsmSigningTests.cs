using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The PKCS#11 sample (<c>samples/Pragmatic.Documents.Pdf.Pkcs11.Samples</c>) signing with a key SoftHSM made and keeps:
///     the file verifies here, the token says the key cannot leave it, and a wrong key label or PIN stops the sample with the
///     provider's error before anything is signed.
/// </summary>
public class SoftHsmSigningTests(SoftHsmFixture hsm) : IClassFixture<SoftHsmFixture>
{
    private static byte[] Contract()
        => PdfRenderer.Render(new DocumentBuilder().Title("Contract").Page(p => p.Heading("Contract", level: 1).Text("Terms.")).Build());

    [Fact]
    public async Task A_file_signed_with_the_token_key_verifies_intact_and_valid()
    {
        var unsigned = Contract();
        Assert.Empty(Read(unsigned));

        var (exitCode, error, signed) = await hsm.SignAsync(unsigned, SoftHsmFixture.KeyLabel, SoftHsmFixture.Pin);

        Assert.True(exitCode == 0, error);
        var signature = Assert.Single(Read(Assert.IsType<byte[]>(signed)));
        Assert.True(signature.DigestMatches, signature.Problem);
        Assert.True(signature.SignatureValid, signature.Problem);
        Assert.True(signature.CoversWholeDocument);
        Assert.Equal(hsm.Certificate.RawData, signature.Signer?.RawData);
    }

    [Fact]
    public async Task The_token_holds_the_private_key_as_never_extractable()
    {
        var objects = await hsm.ListObjectsAsync();

        var privateKey = objects[objects.IndexOf("Private Key Object", StringComparison.Ordinal)..];
        Assert.Contains("label:      signer", privateKey, StringComparison.Ordinal);
        Assert.Contains("sensitive, always sensitive, never extractable, local", privateKey, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_key_label_stops_with_the_provider_error_and_no_file()
    {
        var (exitCode, error, signed) = await hsm.SignAsync(Contract(), "nobody", SoftHsmFixture.Pin);

        Assert.Equal(1L, exitCode);
        Assert.Contains("PKCS#11: No private key is labelled 'nobody'", error, StringComparison.Ordinal);
        Assert.Null(signed);
    }

    [Fact]
    public async Task A_wrong_pin_stops_with_the_provider_error_and_no_file()
    {
        var (exitCode, error, signed) = await hsm.SignAsync(Contract(), SoftHsmFixture.KeyLabel, "0000");

        Assert.Equal(1L, exitCode);
        Assert.Contains("CKR_PIN_INCORRECT", error, StringComparison.Ordinal);
        Assert.Null(signed);
    }

    private static IReadOnlyList<PdfSignature> Read(byte[] file)
    {
        var opened = PdfDocument.Open(file);
        Assert.True(opened.IsSuccess);
        var signatures = opened.Value.ReadSignatures();
        Assert.True(signatures.IsSuccess);
        return signatures.Value;
    }
}
