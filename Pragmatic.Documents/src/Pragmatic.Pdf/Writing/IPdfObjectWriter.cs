using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     Where indirect objects go: a new file, or an update appended to an existing one. Fonts,
///     images and appearance streams write themselves through this and need not know which.
/// </summary>
internal interface IPdfObjectWriter
{
    /// <summary>Reserves an object number, to be written later.</summary>
    PdfReference Allocate();

    /// <summary>Writes an object allocated earlier.</summary>
    void Write(PdfReference reference, PdfObject value);

    /// <summary>Allocates and writes an object in one step.</summary>
    PdfReference Write(PdfObject value);

    /// <summary>Writes a stream object: the dictionary gets its length and, when compressed, its filter.</summary>
    void WriteStream(PdfReference reference, PdfDictionary dictionary, ReadOnlySpan<byte> data, PdfCompression compression = PdfCompression.Flate);

    PdfReference WriteStream(PdfDictionary dictionary, ReadOnlySpan<byte> data, PdfCompression compression = PdfCompression.Flate);
}
