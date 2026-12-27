using Pragmatic.Imaging.Codecs;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     A file read from a stream into memory, the reader's input, never past <see cref="PdfReadLimits.MaxFileSize" />: a
///     stream that says it is larger is refused before a byte is read, one that does not say is refused at the first byte
///     over.
/// </summary>
internal static class PdfStreamInput
{
    private const int ChunkSize = 81920;

    public static byte[] Read(Stream stream, long maxFileSize)
    {
        RefuseWhenKnownTooLarge(stream, maxFileSize);
        using var output = new PooledOutputStream();
        var buffer = new byte[ChunkSize];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            Append(output, buffer, read, maxFileSize);
        return output.ToArray();
    }

    public static async Task<byte[]> ReadAsync(Stream stream, long maxFileSize, CancellationToken cancellationToken)
    {
        RefuseWhenKnownTooLarge(stream, maxFileSize);
        using var output = new PooledOutputStream();
        var buffer = new byte[ChunkSize];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            Append(output, buffer, read, maxFileSize);
        return output.ToArray();
    }

    private static void RefuseWhenKnownTooLarge(Stream stream, long maxFileSize)
    {
        if (stream.CanSeek && stream.Length - stream.Position > maxFileSize)
            throw TooLarge(stream.Length - stream.Position, maxFileSize);
    }

    private static void Append(PooledOutputStream output, byte[] buffer, int read, long maxFileSize)
    {
        if (output.Length + read > maxFileSize)
            throw TooLarge(output.Length + read, maxFileSize);
        output.Write(buffer, 0, read);
    }

    private static PdfLimitException TooLarge(long size, long maxFileSize)
        => new(PdfReadLimit.FileSize, $"A file of at least {size} bytes, larger than {maxFileSize}.");
}
