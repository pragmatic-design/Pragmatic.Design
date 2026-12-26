namespace Pragmatic.Pdf;

/// <summary>
///     The bounds a file is read within, so that a hostile one costs bounded memory and time. A file that goes past one is
///     refused with <see cref="PdfOpenFailure.LimitExceeded" /> naming it, never by a hang or an out-of-memory crash. The
///     defaults admit every ordinary document; raise one for a file known to be larger.
/// </summary>
public sealed record PdfReadLimits
{
    /// <summary>The bounds used when none are given.</summary>
    public static PdfReadLimits Default { get; } = new();

    /// <summary>The largest file, in bytes. Default 512 MiB.</summary>
    public long MaxFileSize
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 512L * 1024 * 1024;

    /// <summary>How deep arrays and dictionaries may nest inside one object. Default 256.</summary>
    public int MaxObjectDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 256;

    /// <summary>The longest stream, in bytes as the file holds them (compressed). Default 256 MiB.</summary>
    public long MaxStreamLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 256L * 1024 * 1024;

    /// <summary>
    ///     The most bytes one stream may decode to, which is what stops a decompression bomb: a few kilobytes of Flate data
    ///     can expand to gigabytes. Default 512 MiB, an uncompressed 11,585-pixel square RGBA image.
    /// </summary>
    public long MaxDecodedLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 512L * 1024 * 1024;

    /// <summary>The most pages the page tree may hold. Default 100,000.</summary>
    public int MaxPageCount
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 100_000;

    /// <summary>
    ///     How long one operation on the file may take, opening included: the clock starts when the operation does and
    ///     stops when it returns. <see cref="Timeout.InfiniteTimeSpan" /> for none. Default 30 seconds.
    /// </summary>
    public TimeSpan Timeout
    {
        get;
        init
        {
            if (value < TimeSpan.Zero && value != System.Threading.Timeout.InfiniteTimeSpan)
                throw new ArgumentOutOfRangeException(nameof(value), value, "A timeout is zero or more, or Timeout.InfiniteTimeSpan.");
            field = value;
        }
    } = TimeSpan.FromSeconds(30);
}
