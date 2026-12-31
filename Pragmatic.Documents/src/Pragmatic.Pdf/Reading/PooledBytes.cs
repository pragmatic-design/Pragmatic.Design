using System.Buffers;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     Decoded data that may sit in an array rented from the shared pool: disposing returns it, so nothing may keep a view
///     of <see cref="Memory" /> after. Data that is not rented (a stream decoded and kept, an empty one) is left alone.
/// </summary>
internal readonly ref struct PooledBytes(ReadOnlyMemory<byte> memory, byte[]? rented)
{
    public ReadOnlyMemory<byte> Memory { get; } = memory;

    public void Dispose()
    {
        if (rented is not null)
            ArrayPool<byte>.Shared.Return(rented);
    }
}
