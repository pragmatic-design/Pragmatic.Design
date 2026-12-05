using NetVips;
using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;
using VipsImage = NetVips.Image;

namespace Pragmatic.Imaging.Features.Tests;

[FeatureLibrary("NetVips")]
public class NetVipsOperations
{
    private const string Library = VipsPixels.Name;

    [Fact, Feature("Operations", "Crop")]
    public void Vips_Crops() =>
        Expect.Same(Run(i => i.Crop(8, 6, 32, 24)), Expected.Crop(Sources.Photo, 8, 6, 32, 24), "crop");

    [Fact, Feature("Operations", "Rotate a quarter turn")]
    public void Vips_RotatesAQuarterTurn() =>
        Expect.Same(Run(i => i.Rot90()), Expected.RotateClockwise(Sources.Photo), "rotate 90");

    [Fact, Feature("Operations", "Flip horizontally")]
    public void Vips_FlipsHorizontally() =>
        Expect.Same(Run(i => i.Flip(Enums.Direction.Horizontal)), Expected.FlipHorizontal(Sources.Photo), "flip");

    [Fact, Feature("Operations", "Resize to half")]
    public void Vips_ResizesToHalf() =>
        Expect.Close(Run(i => i.Resize(0.5, kernel: Enums.Kernel.Lanczos3)), Expected.HalfSize(Sources.Photo), Expect.LossySsim, "resize");

    [Fact, Feature("Operations", "Greyscale")]
    public void Vips_MakesGreyscale()
    {
        var grey = Run(i => i.Colourspace(Enums.Interpretation.Bw));
        Expect.That(Expected.IsGrey(grey), "The greyscale image is not grey.");
        Expect.Close(grey, Expected.Greyscale(Sources.Photo), Expect.LossySsim, "greyscale");
    }

    [Fact, Feature("Operations", "Gaussian blur")]
    public void Vips_BlursGaussian() =>
        Expect.Close(Run(i => i.Gaussblur(2)), Expected.GaussianBlur(Sources.Photo, 2), Expect.LossySsim, "blur");

    [Fact, Feature("Metadata", "EXIF orientation applied on load")]
    public void Vips_AppliesExifOrientation()
    {
        using var image = VipsImage.NewFromBuffer(MetadataFiles.OrientedJpeg(Library));
        using var upright = image.Autorot();
        MetadataFiles.ShownTurned(VipsPixels.To(upright), "orientation");
    }

    [Fact, Feature("Metadata", "ICC profile kept on re-encode")]
    public void Vips_KeepsTheProfile()
    {
        using var image = VipsImage.NewFromBuffer(MetadataFiles.TaggedJpeg(Library));
        var file = image.JpegsaveBuffer(q: 90);
        Expect.That(MetadataFiles.ProfileOf(file, Library) is { } kept && kept.AsSpan().SequenceEqual(MetadataFiles.Profile), "The profile was not kept.");
    }

    [Fact, Feature("Metadata", "EXIF removed")]
    public void Vips_RemovesExif()
    {
        var source = MetadataFiles.TaggedJpeg(Library);
        Expect.That(MetadataFiles.HasExif(source, Library), "The source has no EXIF to remove.");
        using var image = VipsImage.NewFromBuffer(source);
        var file = image.JpegsaveBuffer(q: 90, keep: Enums.ForeignKeep.Icc);
        Expect.That(!MetadataFiles.HasExif(file, Library), "The EXIF block is still there.");
        MetadataFiles.StillThePhoto(file, Library, "after removing EXIF");
    }

    private static RgbaImage Run(Func<VipsImage, VipsImage> operation)
    {
        using var image = VipsPixels.From(Sources.Photo);
        using var result = operation(image);
        return VipsPixels.To(result);
    }
}
