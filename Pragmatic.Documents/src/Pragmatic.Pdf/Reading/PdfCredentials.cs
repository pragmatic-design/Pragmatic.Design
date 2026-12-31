using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Reading;

/// <summary>What opens an encrypted file: a password for the standard handler, a recipient's certificate for the public-key one.</summary>
internal sealed record PdfCredentials(string? Password = null, X509Certificate2? Certificate = null);
