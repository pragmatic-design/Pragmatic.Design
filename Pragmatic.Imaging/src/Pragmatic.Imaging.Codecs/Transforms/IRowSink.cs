namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Takes an image a row at a time, top to bottom, every row exactly once: what lets a decoder hand its output to a resize without
///     the whole image existing at once (#988). A sink knows the image's size from its construction, so it finishes on the last row
///     without being told. The row is the caller's until the call returns: a sink that needs it later copies it, and may change it in
///     place before passing it on.
/// </summary>
internal interface IRowSink
{
    void Accept(Span<byte> row);
}
