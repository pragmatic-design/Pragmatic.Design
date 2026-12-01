namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>The end of a chain of sinks: each row copied into the next row of a buffer.</summary>
internal sealed class BufferRowSink(PixelBuffer destination) : IRowSink
{
    private int _row;

    public void Accept(Span<byte> row) => row[..destination.Row(_row).Length].CopyTo(destination.Row(_row++));
}
