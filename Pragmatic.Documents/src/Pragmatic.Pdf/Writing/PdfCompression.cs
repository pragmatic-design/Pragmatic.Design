using System.Buffers;
using System.Buffers.Text;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Pragmatic.Pdf.Writing;

/// <summary>How a stream's data is encoded in the file.</summary>
internal enum PdfCompression
{
    None,
    Flate,
    FlateFastest,
}
