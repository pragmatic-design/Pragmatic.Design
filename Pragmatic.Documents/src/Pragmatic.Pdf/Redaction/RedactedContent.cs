using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Redaction;

/// <summary>A content stream redacted: its operators, and the resources they are drawn under, which name what was written again.</summary>
internal sealed record RedactedContent(byte[] Content, PdfDictionary? Resources);
