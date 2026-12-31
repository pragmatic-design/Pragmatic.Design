using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Result;

namespace Pragmatic.Documents.Pdf.Samples.Samples;

/// <summary>
/// Signing with a key the process does not hold. First a provider (<see cref="IPdfSignatureProvider" />) that is handed a
/// hash and answers with the signature, the shape of a PKCS#11 token or a key vault; then the two steps a service that
/// answers later needs: the hash goes out, the document waits, the value comes back. The "remote" key here is a software key
/// behind a class that never gives it out.
/// </summary>
public static class ExternalSigningSample
{
    public static void Run(string outputDir)
    {
        Console.WriteLine("--- External signing: a provider, then prepare and embed (Pragmatic.Pdf) ---");
        using var remote = new RemoteKey("CN=Remote Signer, O=Pragmatic Design");
        var rendered = PdfRenderer.Render(new DocumentBuilder().Title("Contract").Page(p => p.Heading("Contract", level: 1).Text("Terms.")).Build());

        // 1. A provider: one call, the library asks for the signature of one SHA-256 hash and checks the answer.
        var document = Expect(PdfDocument.Open(rendered), "open");
        Expect(document.Sign(remote, new PdfSignatureOptions { FieldName = "provider", Reason = "Signed by a provider" }), "sign with the provider");
        var first = Expect(document.SaveIncremental(), "save");
        Console.WriteLine($"  Provider               signed, the key asked {remote.Requests} time(s)");

        // 2. Two steps: prepare hands out the hash; the value can come back later, from another machine.
        var reopened = Expect(PdfDocument.Open(first), "open the signed file");
        var prepared = Expect(reopened.PrepareSignature(remote.Certificate, new PdfSignatureOptions { FieldName = "countersign", Reason = "Countersigned" }), "prepare");
        var value = remote.SignHash(prepared.HashToSign); // what the remote service returns
        Expect(reopened.EmbedSignature(prepared, value), "embed the signature");
        var signed = Expect(reopened.SaveIncremental(), "save");
        var path = Path.Combine(outputDir, "contract-external.pdf");
        File.WriteAllBytes(path, signed);

        var signatures = Expect(Expect(PdfDocument.Open(signed), "open").ReadSignatures(), "read the signatures");
        Check(signatures.Count == 2 && signatures.All(s => s.IsValid), "both signatures verify");
        Check(signatures[^1].CoversWholeDocument, "the countersignature covers the whole file");
        Console.WriteLine($"  Two steps              {signatures.Count} valid signatures -> {Path.GetFileName(path)}");
        Console.WriteLine();
    }

    // Each operation returns why it failed as a value; a sample has no better answer than to stop and say it.

    private static PdfDocument Expect(Result<PdfDocument, PdfOpenError> result, string step)
        => result.TryGetValue(out var value) ? value : throw new InvalidOperationException($"Could not {step}: {result.Error.Reason}");

    private static T Expect<T>(Result<T, PdfReadError> result, string step)
        => result.TryGetValue(out var value) ? value : throw new InvalidOperationException($"Could not {step}: {result.Error.Reason}");

    private static PdfPreparedSignature Expect(Result<PdfPreparedSignature, PdfSignatureError, PdfReadError> result, string step)
    {
        if (result.TryGetError1(out var signature))
            throw new InvalidOperationException($"Could not {step}: {signature.Reason}");
        if (result.TryGetError2(out var read))
            throw new InvalidOperationException($"Could not {step}: {read.Reason}");
        return result.Value;
    }

    private static void Expect(VoidResult<PdfSignatureError, PdfReadError> result, string step)
    {
        if (result.TryGetError1(out var signature))
            throw new InvalidOperationException($"Could not {step}: {signature.Reason}");
        if (result.TryGetError2(out var read))
            throw new InvalidOperationException($"Could not {step}: {read.Reason}");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new InvalidOperationException($"Expected: {what}.");
    }
}
