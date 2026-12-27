using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Result;

namespace Pragmatic.Documents.Pdf.Samples.Samples;

/// <summary>
/// An invoice end to end, rendered and then worked on as a file with <see cref="Pragmatic.Pdf.PdfDocument" />: rendered as
/// PDF/A-3b with its data embedded as XML, opened, given an approval form that is then filled, signed with a visible
/// signature, and read back: the signature checked against the bytes, the fields and the attachment as they were written.
/// </summary>
public static class SignedInvoiceSample
{
    public static void Run(string outputDir)
    {
        Console.WriteLine("--- Signed invoice: PDF/A-3b, attachment, form, signature (Pragmatic.Pdf) ---");

        // 1. Render: an archival file carrying the invoice's data for the machine that reads it (Factur-X style).
        var xml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><invoice number=\"2026-042\"><total currency=\"EUR\">1250.00</total></invoice>");
        var model = new DocumentBuilder()
            .Title("Invoice 2026-042")
            .Author("Pragmatic Design")
            .Page(p => p
                .Heading("Invoice 2026-042", level: 1)
                .Text("Consulting, December 2026.")
                .Table(t => t.Column(width: 110).Column(width: 40, align: TextAlign.Right)
                    .HeaderRow("Item", "Amount")
                    .Row("Architecture review", "750,00")
                    .Row("Workshop", "500,00")
                    .Row("Total", "1.250,00")))
            .Build();
        var rendered = PdfRenderer.Render(model, options: new PdfRenderOptions
        {
            Conformance = PdfConformance.PdfA3b,
            Attachments = [new PdfAttachment { FileName = "invoice.xml", Content = xml, MimeType = "text/xml", Relationship = PdfAttachmentRelationship.Data }],
        });
        Console.WriteLine($"  Rendered               {rendered.Length} bytes, PDF/A-3b, invoice.xml embedded");

        // 2. Open it, add the approval form and fill it.
        var document = Expect(PdfDocument.Open(rendered), "open");
        Expect(document.AddFields(
        [
            new PdfFieldDefinition { Name = "approved_by", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 200, 300, 222) },
            new PdfFieldDefinition { Name = "paid", Type = PdfFieldType.CheckBox, Page = 1, Bounds = new PdfRectangle(320, 200, 336, 216) },
        ]), "add the form");
        Expect(document.FillFields(new Dictionary<string, string?> { ["approved_by"] = "Ada Lovelace", ["paid"] = "Yes" }), "fill the form");
        Console.WriteLine("  Form                   approved_by and paid added and filled");

        // 3. Sign what the form now says, with a visible signature under it. A real signer's certificate comes from a
        //    store or a file; this one is made on the spot.
        using var certificate = SelfSigned("CN=Ada Lovelace, O=Pragmatic Design");
        Expect(document.Sign(certificate, new PdfSignatureOptions
        {
            FieldName = "approval",
            Bounds = new PdfRectangle(72, 120, 300, 180),
            Reason = "Invoice approved",
            Location = "Milan",
        }), "sign");
        var signed = Expect(document.SaveIncremental(), "save");
        var path = Path.Combine(outputDir, "invoice-signed.pdf");
        File.WriteAllBytes(path, signed);
        Console.WriteLine($"  Signed                 {signed.Length} bytes -> {Path.GetFileName(path)}");

        // 4. Read it back as a recipient would.
        var received = Expect(PdfDocument.Open(signed), "open the signed file");
        var signature = Expect(received.ReadSignatures(), "read the signatures").Single();
        Check(signature.IsValid && signature.CoversWholeDocument, $"the signature verifies and covers the file ({signature.Problem ?? "no problem"})");
        var fields = Expect(received.ReadFields(), "read the fields");
        Check(fields.Single(f => f.Name == "approved_by").Value == "Ada Lovelace", "the form says who approved it");
        var attachment = Expect(received.ReadAttachments(), "read the attachments").Single();
        Check(attachment.Content.Span.SequenceEqual(xml), "the invoice data came back as embedded");
        Console.WriteLine($"  Verified               signed by {signature.SignerName}, {signature.Reason}; {fields.Count} fields; {attachment.FileName}");
        Console.WriteLine();
    }

    private static X509Certificate2 SelfSigned(string subject)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    // Each operation returns why it failed as a value; a sample has no better answer than to stop and say it.

    private static PdfDocument Expect(Result<PdfDocument, PdfOpenError> result, string step)
        => result.TryGetValue(out var value) ? value : throw new InvalidOperationException($"Could not {step}: {result.Error.Reason}");

    private static T Expect<T>(Result<T, PdfReadError> result, string step)
        => result.TryGetValue(out var value) ? value : throw new InvalidOperationException($"Could not {step}: {result.Error.Reason}");

    private static void Expect(VoidResult<PdfFieldError, PdfReadError> result, string step)
    {
        if (result.TryGetError1(out var field))
            throw new InvalidOperationException($"Could not {step}: {field.Reason}");
        if (result.TryGetError2(out var read))
            throw new InvalidOperationException($"Could not {step}: {read.Reason}");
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
