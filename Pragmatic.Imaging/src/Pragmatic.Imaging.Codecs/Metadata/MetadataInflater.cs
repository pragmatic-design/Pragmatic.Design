using System.IO.Compression;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>Inflates a zlib stream from a PNG text chunk, refusing one that grows past a limit before it is all read.</summary>
internal static class MetadataInflater
{
    /// <exception cref="MetadataException">The stream inflates past <paramref name="limit" />, or is not zlib.</exception>
    public static byte[] Inflate(ReadOnlySpan<byte> zlib, int limit, string what)
    {
        using var input = new MemoryStream(zlib.ToArray());
        using var inflater = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        try
        {
            int read;
            while ((read = inflater.Read(buffer)) > 0)
            {
                if (output.Length + read > limit)
                    throw new MetadataException($"The compressed {what} inflates past {limit} bytes.", MetadataError.TooLarge);
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException e)
        {
            throw new MetadataException($"The compressed {what} does not inflate: {e.Message}", MetadataError.Malformed);
        }

        return output.ToArray();
    }
}
