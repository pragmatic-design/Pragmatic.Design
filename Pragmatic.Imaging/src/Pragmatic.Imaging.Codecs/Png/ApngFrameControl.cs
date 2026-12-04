using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Png;

/// <summary>An APNG <c>fcTL</c> chunk: where a frame sits on the canvas, how long it is shown, and how it is drawn and disposed.</summary>
internal readonly record struct ApngFrameControl(int Width, int Height, int Left, int Top, TimeSpan Delay, int Dispose, int Blend)
{
    public const int DisposeNone = 0;
    public const int DisposeBackground = 1;
    public const int DisposePrevious = 2;
    public const int BlendSource = 0;
    public const int BlendOver = 1;

    /// <exception cref="ImageDecodeException">The chunk is not 26 bytes, or the frame does not fit the canvas.</exception>
    public static ApngFrameControl Parse(ReadOnlySpan<byte> data, int canvasWidth, int canvasHeight)
    {
        if (data.Length != 26)
            throw new ImageDecodeException($"APNG: an fcTL chunk is {data.Length} bytes, not 26.");
        var width = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        var left = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
        var top = BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
        if (width == 0 || height == 0 || left + (ulong)width > (ulong)canvasWidth || top + (ulong)height > (ulong)canvasHeight)
            throw new ImageDecodeException($"APNG: a {width} x {height} frame at {left},{top} does not fit the {canvasWidth} x {canvasHeight} canvas.");

        // A denominator of 0 means hundredths of a second.
        var numerator = BinaryPrimitives.ReadUInt16BigEndian(data[20..]);
        var denominator = BinaryPrimitives.ReadUInt16BigEndian(data[22..]);
        var delay = TimeSpan.FromTicks(numerator * TimeSpan.TicksPerSecond / (denominator == 0 ? 100 : denominator));
        var dispose = data[24];
        var blend = data[25];
        if (dispose > DisposePrevious || blend > BlendOver)
            throw new ImageDecodeException($"APNG: dispose {dispose} or blend {blend} is not one the format defines.");
        return new ApngFrameControl((int)width, (int)height, (int)left, (int)top, delay, dispose, blend);
    }
}
