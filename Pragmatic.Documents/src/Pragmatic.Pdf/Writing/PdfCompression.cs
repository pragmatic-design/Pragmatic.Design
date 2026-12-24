namespace Pragmatic.Pdf.Writing;

/// <summary>How a stream's data is encoded in the file.</summary>
public enum PdfCompression
{
    /// <summary>Written as it is: the largest file, readable in a text editor.</summary>
    None,

    /// <summary>Deflate at the default level: the size most files want.</summary>
    Flate,

    /// <summary>Deflate at its fastest level: a larger file, written sooner.</summary>
    FlateFastest,
}
