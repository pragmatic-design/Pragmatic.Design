namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>How a JPEG encoder samples the two chroma planes against luma.</summary>
public enum ChromaSubsampling
{
    /// <summary>
    ///     <see cref="Full" /> from quality 85 up, <see cref="Half" /> below. At the same file size, a 4:2:0 file renders colour
    ///     edges further from the source than a 4:4:4 one from quality 85 up, and is level or closer below it, where its smaller
    ///     file is worth keeping (#1018).
    /// </summary>
    Auto,

    /// <summary>4:4:4: every pixel keeps its own chroma, as the <c>image</c> crate's encoder writes it at every quality.</summary>
    Full,

    /// <summary>4:2:0: chroma averaged over each 2×2 block of pixels, libjpeg's default at every quality.</summary>
    Half,
}
