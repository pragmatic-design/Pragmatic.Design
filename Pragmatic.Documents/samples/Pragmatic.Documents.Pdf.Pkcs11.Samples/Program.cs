using Pragmatic.Documents.Pdf.Pkcs11.Samples;
using Pragmatic.Pdf;

// Signs a PDF with a key held in a PKCS#11 token. The PIN comes from the environment, not the command line, where other
// users of the machine could read it in the process list.
//
//   PKCS11_PIN=1234 dotnet Pragmatic.Documents.Pdf.Pkcs11.Samples.dll <module> <token label> <key label> <in.pdf> <out.pdf>
//
// With SoftHSM the module is /usr/lib/softhsm/libsofthsm2.so; Pragmatic.Documents.Pdf.Conformance.Tests runs this sample
// against a SoftHSM token in a container. On Linux, Pkcs11Interop 5.3 loads the module through a library named "libdl",
// which glibc 2.34 and later install only with their development files: see that suite's SoftHsm/Dockerfile.

if (args.Length != 5 || Environment.GetEnvironmentVariable("PKCS11_PIN") is not { Length: > 0 } pin)
{
    Console.Error.WriteLine("Usage: PKCS11_PIN=<pin> Pragmatic.Documents.Pdf.Pkcs11.Samples <module> <token label> <key label> <in.pdf> <out.pdf>");
    return 2;
}

var (module, token, key, input, output) = (args[0], args[1], args[2], args[3], args[4]);

var opened = Pkcs11SignatureProvider.Open(module, token, key, pin);
if (!opened.TryGetValue(out var provider))
{
    Console.Error.WriteLine($"PKCS#11: {opened.Error.Reason}");
    return 1;
}

using (provider)
{
    var document = PdfDocument.Open(File.ReadAllBytes(input));
    if (!document.TryGetValue(out var pdf))
    {
        Console.Error.WriteLine($"Could not open {input}: {document.Error.Reason}");
        return 2;
    }

    var signed = pdf.Sign(provider, new PdfSignatureOptions { Reason = "Signed with a key held in a PKCS#11 token" });
    if (signed.TryGetError1(out var refused))
    {
        Console.Error.WriteLine($"Could not sign: {refused.Reason}");
        return 2;
    }

    if (signed.TryGetError2(out var unreadable))
    {
        Console.Error.WriteLine($"Could not sign: {unreadable.Reason}");
        return 2;
    }

    var saved = pdf.SaveIncremental();
    if (!saved.TryGetValue(out var bytes))
    {
        Console.Error.WriteLine($"Could not save: {saved.Error.Reason}");
        return 2;
    }

    File.WriteAllBytes(output, bytes);
    Console.WriteLine($"Signed by {provider.Certificate.Subject} -> {output}");
    return 0;
}
