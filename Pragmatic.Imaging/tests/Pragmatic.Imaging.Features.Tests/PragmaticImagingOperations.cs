using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

[FeatureLibrary("Pragmatic.Imaging")]
public class PragmaticImagingOperations
{
    private const string Library = PragmaticPixels.Name;

    [Fact, Feature("Operations", "Crop")]
    public void Pragmatic_Crops() =>
        Expect.Same(Run(p => p.Crop(8, 6, 32, 24)), Expected.Crop(Sources.Photo, 8, 6, 32, 24), "crop");

    [Fact, Feature("Operations", "Rotate a quarter turn")]
    public void Pragmatic_RotatesAQuarterTurn() =>
        Expect.Same(Run(p => p.Rotate(90)), Expected.RotateClockwise(Sources.Photo), "rotate 90");

    [Fact, Feature("Operations", "Flip horizontally")]
    public void Pragmatic_FlipsHorizontally() =>
        Expect.Same(Run(p => p.FlipHorizontal()), Expected.FlipHorizontal(Sources.Photo), "flip");

    [Fact, Feature("Operations", "Resize to half")]
    public void Pragmatic_ResizesToHalf() =>
        Expect.Close(Run(p => p.Resize(Sources.Width / 2, Sources.Height / 2)), Expected.HalfSize(Sources.Photo), Expect.LossySsim, "resize");

    [Fact, Feature("Operations", "Greyscale")]
    public void Pragmatic_MakesGreyscale()
    {
        var grey = Run(p => p.Grayscale());
        Expect.That(Expected.IsGrey(grey), "The greyscale image is not grey.");
        Expect.Close(grey, Expected.Greyscale(Sources.Photo), Expect.LossySsim, "greyscale");
    }

    [Fact, Feature("Operations", "Gaussian blur")]
    public void Pragmatic_BlursGaussian() =>
        Expect.Close(Run(p => p.Blur(2f)), Expected.GaussianBlur(Sources.Photo, 2), Expect.LossySsim, "blur");

    [Fact, Feature("Metadata", "EXIF orientation applied on load")]
    public void Pragmatic_AppliesExifOrientation()
    {
        using var pipeline = ImagePipeline.Load(MetadataFiles.OrientedJpeg(Library));
        MetadataFiles.ShownTurned(PragmaticPixels.To(pipeline), "orientation");
    }

    [Fact, Feature("Metadata", "ICC profile kept on re-encode")]
    public void Pragmatic_KeepsTheProfile()
    {
        using var pipeline = ImagePipeline.Load(MetadataFiles.TaggedJpeg(Library), new ImagingOptions { ColorProfile = ColorProfileHandling.Keep });
        var file = pipeline.Encode(ImageFormat.Jpeg, 90);
        Expect.That(MetadataFiles.ProfileOf(file, Library) is { } kept && kept.AsSpan().SequenceEqual(MetadataFiles.Profile), "The profile was not kept.");
    }

    [Fact, Feature("Metadata", "EXIF removed")]
    public void Pragmatic_RemovesExif()
    {
        var source = MetadataFiles.TaggedJpeg(Library);
        Expect.That(MetadataFiles.HasExif(source, Library), "The source has no EXIF to remove.");
        var file = ImageConverter.StripExif(source);
        Expect.That(!MetadataFiles.HasExif(file, Library), "The EXIF block is still there.");
        MetadataFiles.StillThePhoto(file, Library, "after removing EXIF");
    }

    private static RgbaImage Run(Func<ImagePipeline, ImagePipeline> operation)
    {
        using var pipeline = PragmaticPixels.From(Sources.Photo);
        return PragmaticPixels.To(operation(pipeline));
    }
}
