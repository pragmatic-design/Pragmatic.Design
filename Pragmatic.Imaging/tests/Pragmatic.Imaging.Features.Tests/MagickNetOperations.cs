using ImageMagick;
using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

[FeatureLibrary("Magick.NET")]
public class MagickNetOperations
{
    private const string Library = MagickPixels.Name;

    [Fact, Feature("Operations", "Crop")]
    public void Magick_Crops() =>
        Expect.Same(Run(i =>
        {
            i.Crop(new MagickGeometry(8, 6, 32, 24));
            i.ResetPage();
        }), Expected.Crop(Sources.Photo, 8, 6, 32, 24), "crop");

    [Fact, Feature("Operations", "Rotate a quarter turn")]
    public void Magick_RotatesAQuarterTurn() =>
        Expect.Same(Run(i => i.Rotate(90)), Expected.RotateClockwise(Sources.Photo), "rotate 90");

    [Fact, Feature("Operations", "Flip horizontally")]
    public void Magick_FlipsHorizontally() =>
        Expect.Same(Run(i => i.Flop()), Expected.FlipHorizontal(Sources.Photo), "flip");

    [Fact, Feature("Operations", "Resize to half")]
    public void Magick_ResizesToHalf() =>
        Expect.Close(Run(i =>
        {
            i.FilterType = FilterType.Lanczos;
            i.Resize(Sources.Width / 2, Sources.Height / 2);
        }), Expected.HalfSize(Sources.Photo), Expect.LossySsim, "resize");

    [Fact, Feature("Operations", "Greyscale")]
    public void Magick_MakesGreyscale()
    {
        var grey = Run(i => i.Grayscale(PixelIntensityMethod.Rec601Luma));
        Expect.That(Expected.IsGrey(grey), "The greyscale image is not grey.");
        Expect.Close(grey, Expected.Greyscale(Sources.Photo), Expect.LossySsim, "greyscale");
    }

    [Fact, Feature("Operations", "Gaussian blur")]
    public void Magick_BlursGaussian() =>
        Expect.Close(Run(i => i.GaussianBlur(0, 2)), Expected.GaussianBlur(Sources.Photo, 2), Expect.LossySsim, "blur");

    [Fact, Feature("Metadata", "EXIF orientation applied on load")]
    public void Magick_AppliesExifOrientation()
    {
        using var image = new MagickImage(MetadataFiles.OrientedJpeg(Library));
        image.AutoOrient();
        MetadataFiles.ShownTurned(MagickPixels.To(image), "orientation");
    }

    [Fact, Feature("Metadata", "ICC profile kept on re-encode")]
    public void Magick_KeepsTheProfile()
    {
        using var image = new MagickImage(MetadataFiles.TaggedJpeg(Library));
        var file = image.ToByteArray(MagickFormat.Jpeg);
        Expect.That(MetadataFiles.ProfileOf(file, Library) is { } kept && kept.AsSpan().SequenceEqual(MetadataFiles.Profile), "The profile was not kept.");
    }

    [Fact, Feature("Metadata", "EXIF removed")]
    public void Magick_RemovesExif()
    {
        var source = MetadataFiles.TaggedJpeg(Library);
        Expect.That(MetadataFiles.HasExif(source, Library), "The source has no EXIF to remove.");
        using var image = new MagickImage(source);
        image.RemoveProfile("exif");
        var file = image.ToByteArray(MagickFormat.Jpeg);
        Expect.That(!MetadataFiles.HasExif(file, Library), "The EXIF block is still there.");
        MetadataFiles.StillThePhoto(file, Library, "after removing EXIF");
    }

    private static RgbaImage Run(Action<MagickImage> operation)
    {
        using var image = MagickPixels.From(Sources.Photo);
        operation(image);
        return MagickPixels.To(image);
    }
}
