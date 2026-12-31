namespace Pragmatic.Pdf;

/// <summary>The order the lines of a page's text come in.</summary>
public enum PdfReadingOrder
{
    /// <summary>The order the page's content shows them: what the producer wrote first comes first.</summary>
    Content = 0,

    /// <summary>
    ///     Column by column (XY-cut): the page cut recursively along its blank bands, at the vertical ones that run through a
    ///     part (column gutters) read left to right, else at the horizontal ones read top to bottom, a part with neither read
    ///     top to bottom and left to right. For multi-column pages whose producer wrote the columns interleaved.
    /// </summary>
    Columns = 1,
}
