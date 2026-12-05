using ImageMagick;
using NetVips;
using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;
using VipsImage = NetVips.Image;

namespace Pragmatic.Imaging.Features.Tests;

/// <summary>
///     The JPEGs the metadata cells start from, and the reads that check what came out, by ImageMagick, or by libvips
///     when ImageMagick is under test, as <see cref="Reference" /> does for pixels.
/// </summary>
public static class MetadataFiles
{
    /// <summary>The sRGB profile ImageMagick ships, the one the profile cells embed and look for.</summary>
    public static byte[] Profile => ColorProfiles.SRGB.ToByteArray();

    /// <summary><see cref="Sources.Photo" /> stored as it is, with EXIF orientation 6: shown turned a quarter clockwise.</summary>
    public static byte[] OrientedJpeg(string underTest)
    {
        if (underTest == MagickPixels.Name)
        {
            using var image = VipsPixels.From(Sources.Photo);
            using var rgb = image.ExtractBand(0, n: 3);
            using var tagged = rgb.Mutate(m => m.Set(GValue.GIntType, "orientation", 6));
            return tagged.JpegsaveBuffer(q: 95);
        }

        using var magick = MagickPixels.From(Sources.Photo);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)6);
        magick.SetProfile(exif);
        // ImageMagick writes the image's own orientation into the EXIF block it saves, over the tag set above.
        magick.Orientation = Orientation.RightTop;
        magick.Quality = 95;
        return magick.ToByteArray(MagickFormat.Jpeg);
    }

    /// <summary><see cref="Sources.Photo" /> as a JPEG carrying <see cref="Profile" /> and an EXIF block.</summary>
    public static byte[] TaggedJpeg(string underTest)
    {
        if (underTest == MagickPixels.Name)
        {
            using var image = VipsPixels.From(Sources.Photo);
            using var rgb = image.ExtractBand(0, n: 3);
            using var tagged = rgb.Mutate(m =>
            {
                m.Set(GValue.BlobType, "icc-profile-data", Profile);
                m.Set(GValue.GStrType, "exif-ifd0-Software", "feature matrix");
            });
            return tagged.JpegsaveBuffer(q: 95);
        }

        using var magick = MagickPixels.From(Sources.Photo);
        magick.SetProfile(ColorProfiles.SRGB);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Software, "feature matrix");
        magick.SetProfile(exif);
        magick.Quality = 95;
        return magick.ToByteArray(MagickFormat.Jpeg);
    }

    /// <summary>The ICC profile the file embeds, read by another library than <paramref name="underTest" />; null if none.</summary>
    public static byte[]? ProfileOf(byte[] file, string underTest)
    {
        if (underTest == MagickPixels.Name)
        {
            using var vips = VipsImage.NewFromBuffer(file);
            return vips.Contains("icc-profile-data") ? (byte[])vips.Get("icc-profile-data") : null;
        }

        using var image = new MagickImage(file);
        return image.GetColorProfile()?.ToByteArray();
    }

    /// <summary>Whether the file carries an EXIF block, read by another library than <paramref name="underTest" />.</summary>
    public static bool HasExif(byte[] file, string underTest)
    {
        if (underTest == MagickPixels.Name)
        {
            using var vips = VipsImage.NewFromBuffer(file);
            return vips.Contains("exif-data");
        }

        using var image = new MagickImage(file);
        return image.GetExifProfile() is not null;
    }

    /// <summary>The pixels still the source's after the metadata went: within the SSIM of a lossy re-encode.</summary>
    public static void StillThePhoto(byte[] file, string underTest, string what) =>
        Expect.Close(Reference.Decode(file, underTest), Sources.Photo, Expect.LossySsim, what);

    public static void ShownTurned(RgbaImage shown, string what) =>
        Expect.Close(shown, Expected.RotateClockwise(Sources.Photo), Expect.LossySsim, what);
}
