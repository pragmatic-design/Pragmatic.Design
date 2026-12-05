using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests.Libraries;

/// <summary>
///     Pragmatic.Imaging has no raw-pixel API: an image goes in as a PNG ImageMagick wrote, and comes out as the PNG it
///     writes, read back by ImageMagick, so its pixels are read by another library.
/// </summary>
public static class PragmaticPixels
{
    public const string Name = "Pragmatic.Imaging";

    public static ImagePipeline From(RgbaImage image) => ImagePipeline.Load(MagickPixels.Encode(image, Format.Png));

    public static RgbaImage To(ImagePipeline pipeline) => MagickPixels.Decode(pipeline.Encode(ImageFormat.Png));
}
