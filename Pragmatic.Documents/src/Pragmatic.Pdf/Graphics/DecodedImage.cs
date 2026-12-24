using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Pdf.Graphics;

/// <summary>Decoded RGBA pixels as a PDF image: RGB samples the writer deflates, and the alpha as a soft mask when any pixel is not opaque.</summary>
internal sealed class DecodedImage : PdfImage
{
    public DecodedImage(PixelBuffer image)
        : base(image.Width, image.Height)
    {
        var pixels = image.Pixels;
        var count = image.Width * image.Height;
        var color = new byte[count * 3];
        var alpha = new byte[count];
        var translucent = false;
        for (var i = 0; i < count; i++)
        {
            color[i * 3] = pixels[i * 4];
            color[i * 3 + 1] = pixels[i * 4 + 1];
            color[i * 3 + 2] = pixels[i * 4 + 2];
            alpha[i] = pixels[i * 4 + 3];
            translucent |= alpha[i] != 255;
        }

        Data = color;
        if (translucent)
            SoftMask = alpha;
    }
}
