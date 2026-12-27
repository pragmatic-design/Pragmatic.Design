using System.Buffers;
using System.IO.Compression;

namespace Pragmatic.Pdf.Reading;

/// <summary>A file the reader cannot make sense of, even after repair: what was found, where, and which kind of failure it is.</summary>
internal sealed class PdfReadException : Exception
{
    public PdfReadException(string message)
        : this(PdfOpenFailure.Damaged, message)
    {
    }

    public PdfReadException(PdfOpenFailure failure, string message)
        : base(message) => Failure = failure;

    public PdfReadException(string message, Exception inner)
        : base(message, inner) => Failure = PdfOpenFailure.Damaged;

    public PdfOpenFailure Failure { get; }
}
