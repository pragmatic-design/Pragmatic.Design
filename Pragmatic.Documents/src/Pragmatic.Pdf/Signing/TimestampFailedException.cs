namespace Pragmatic.Pdf.Signing;

/// <summary>The time-stamping authority failed the signing: turned into <see cref="PdfSignatureFailure.TimestampFailed" /> before it leaves the library.</summary>
internal sealed class TimestampFailedException(string message, Exception? inner = null) : Exception(message, inner);
