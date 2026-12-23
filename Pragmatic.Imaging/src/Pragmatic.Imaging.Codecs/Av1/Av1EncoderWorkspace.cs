using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     What the AV1 encoder works in, kept from one encode to the next on the thread that ran it, so that an encode
///     allocates nothing but the file it returns: the native encoder's own encode allocates only that, as far as the managed
///     heap can see. What depends on the image (the planes, the block maps, the tile's bytes, the payload) still comes from
///     the shared array pool each time and goes back at the end.
/// </summary>
internal sealed class Av1EncoderWorkspace
{
    [ThreadStatic]
    private static Av1EncoderWorkspace? _idle;

    private byte[] _payload = [];
    private byte[] _alphaPayload = [];

    private Av1EncoderWorkspace()
    {
    }

    public Av1Planes Source { get; } = new();

    public Av1Planes Reconstruction { get; } = new();

    public Av1FrameEncoder Encoder { get; } = new();

    /// <summary>The thread's idle workspace, or a new one if it has none.</summary>
    public static Av1EncoderWorkspace Take()
    {
        var workspace = _idle ?? new Av1EncoderWorkspace();
        _idle = null;
        return workspace;
    }

    /// <summary>
    ///     Gives the image's buffers back to the pool and keeps <paramref name="workspace" /> for the thread's next encode.
    ///     An encode that throws does not give its workspace back: the next one starts from a new one rather than from state
    ///     left halfway.
    /// </summary>
    public static void Give(Av1EncoderWorkspace workspace)
    {
        workspace.Source.Release();
        workspace.Reconstruction.Release();
        workspace.Encoder.Release();
        Return(ref workspace._payload);
        Return(ref workspace._alphaPayload);
        _idle = workspace;
    }

    /// <summary>
    ///     A payload buffer of at least <paramref name="length" /> bytes, from the pool until <see cref="Give" />: the colour
    ///     picture's, or the <paramref name="alpha" /> plane's, which the colour's outlives.
    /// </summary>
    public Span<byte> Payload(int length, bool alpha = false)
    {
        ref var buffer = ref alpha ? ref _alphaPayload : ref _payload;
        Return(ref buffer);
        buffer = ArrayPool<byte>.Shared.Rent(length);
        return buffer.AsSpan(0, length);
    }

    private static void Return(ref byte[] buffer)
    {
        if (buffer.Length > 0)
            ArrayPool<byte>.Shared.Return(buffer);
        buffer = [];
    }
}
