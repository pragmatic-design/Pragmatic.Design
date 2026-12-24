using System.Buffers;
using System.IO.Compression;

namespace Pragmatic.Pdf.Reading;

/// <summary>A file the reader cannot make sense of, even after repair: what was found, where.</summary>
internal sealed class PdfReadException : Exception
{
    public PdfReadException(string message)
        : base(message)
    {
    }

    public PdfReadException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
