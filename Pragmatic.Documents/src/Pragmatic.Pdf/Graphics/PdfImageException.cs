using System.Buffers.Binary;

namespace Pragmatic.Pdf.Graphics;

/// <summary>An image file the layout cannot take: not a PNG or JPEG, or one of a kind not handled yet.</summary>
internal sealed class PdfImageException : Exception
{
    public PdfImageException(string message)
        : base(message)
    {
    }
}
