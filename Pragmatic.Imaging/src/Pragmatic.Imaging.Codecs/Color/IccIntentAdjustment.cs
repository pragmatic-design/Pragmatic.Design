namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     The connection-space adjustment an intent and black-point compensation make between a source profile and sRGB, as
///     LittleCMS 2 makes them toward its built-in sRGB (<c>cmscnvrt.c</c>, <c>cmssamp.c</c>):
///     <list type="bullet">
///         <item>absolute colorimetric scales XYZ by the source's media white over D50, the destination's;</item>
///         <item>
///             black-point compensation maps the source's black point to sRGB's, zero, with D50 kept in place. It applies to
///             the relative intent when asked for, and always to the perceptual and saturation intents, because LittleCMS
///             forces it toward a version 4 profile, as its sRGB is;
///         </item>
///         <item>
///             the source's black point is the perceptual reference black for a version 4 LUT profile in the perceptual or
///             saturation intent, and otherwise the device's black through the profile with the intent, made neutral.
///         </item>
///     </list>
/// </summary>
internal static class IccIntentAdjustment
{
    private const double D50X = 0.9642, D50Y = 1.0, D50Z = 0.8249;

    // ICC's perceptual reference medium black, version 4 (cmsPERCEPTUAL_BLACK_X/Y/Z).
    private const double PerceptualBlackX = 0.00336, PerceptualBlackY = 0.0034731, PerceptualBlackZ = 0.00287;

    public static PcsAdjustment For(IccProfile profile, IccRenderingIntent intent, bool blackPointCompensation)
    {
        if (intent == IccRenderingIntent.AbsoluteColorimetric)
        {
            var (x, y, z) = profile.MediaWhite();
            // LittleCMS drops a layer whose matrix is within 0.002 of the identity (IsEmptyLayer), so a white that is D50
            // to s15Fixed16's rounding scales nothing.
            var (sx, sy, sz) = (x / D50X, y / D50Y, z / D50Z);
            return Math.Abs(sx - 1) + Math.Abs(sy - 1) + Math.Abs(sz - 1) < 0.002
                ? PcsAdjustment.Identity
                : new PcsAdjustment(sx, sy, sz, 0, 0, 0);
        }

        var compensate = intent is IccRenderingIntent.Perceptual or IccRenderingIntent.Saturation || blackPointCompensation;
        if (!compensate)
            return PcsAdjustment.Identity;
        var (bx, by, bz) = BlackPoint(profile, intent);
        if (bx == 0 && by == 0 && bz == 0)
            return PcsAdjustment.Identity;

        // [a] x black + offset = 0 and [a] x D50 + offset = D50.
        var (ax, ay, az) = (D50X / (D50X - bx), D50Y / (D50Y - by), D50Z / (D50Z - bz));
        return new PcsAdjustment(ax, ay, az, D50X * (1 - ax), D50Y * (1 - ay), D50Z * (1 - az));
    }

    // cmsDetectBlackPoint, for an input profile.
    private static (double X, double Y, double Z) BlackPoint(IccProfile profile, IccRenderingIntent intent)
    {
        if (profile.MajorVersion >= 4 && intent is IccRenderingIntent.Perceptual or IccRenderingIntent.Saturation)
        {
            // A matrix/TRC profile shares one transform for every intent; any other's perceptual black is fixed.
            return profile.MatrixShaper is not null
                ? DarkerColorant(profile, IccRenderingIntent.RelativeColorimetric)
                : (PerceptualBlackX, PerceptualBlackY, PerceptualBlackZ);
        }

        // A printer's CMYK profile in the relative intent: LittleCMS takes the black a perceptual round trip gives, Lab 0
        // through the profile's B2A0 and back (BlackPointUsingPerceptualBlack). Without a B2A0 there is no round trip, and the
        // black is zero.
        if (intent == IccRenderingIntent.RelativeColorimetric && profile.DeviceClass == "prtr" && profile.ColorSpace == "CMYK")
        {
            if (!profile.HasTag("B2A0"))
                return (0, 0, 0);
            // TODO(#1095): the engine reads no B2A0, so it takes the device's black instead, the darkest the
            // perceptual table gives. LittleCMS's round trip stops at the profile's ink limit and is a little lighter.
            return DarkerColorant(profile, IccRenderingIntent.Perceptual);
        }

        return DarkerColorant(profile, intent);
    }

    // BlackPointAsDarkerColorant: the device's black (RGB 0, 0, 0, grey 0, or CMYK all four inks at their most) through the
    // profile with the intent, as Lab, made neutral, L* kept only between 0 and 50. Zero when the profile does not support
    // the intent: a LUT profile without that intent's own table and without a matrix/TRC model (cmsIsIntentSupported).
    private static (double X, double Y, double Z) DarkerColorant(IccProfile profile, IccRenderingIntent intent)
    {
        Span<double> xyz = stackalloc double[3];
        if (profile.HasLookupTable)
        {
            if (!profile.HasTableOf(intent) && profile.MatrixShaper is null)
                return (0, 0, 0);
            // On words, as LittleCMS's 16-bit transform to Lab evaluates the table.
            var table = profile.Table(intent)!;
            if (table.Inputs == 4)
                table.Evaluate(1, 1, 1, 1, xyz, onWords: true);
            else
                table.Evaluate(0, 0, 0, xyz, onWords: true);
        }
        else if (profile.MatrixShaper is { } shaper)
        {
            var colorants = shaper.Colorants;
            var (r, g, b) = (shaper.Red.Evaluate(0), shaper.Green.Evaluate(0), shaper.Blue.Evaluate(0));
            for (var i = 0; i < 3; i++)
                xyz[i] = colorants[i] * r + colorants[3 + i] * g + colorants[6 + i] * b;
        }
        else if (profile.GrayTrc is { } grey)
        {
            var luminance = grey.Evaluate(0);
            (xyz[0], xyz[1], xyz[2]) = (D50X * luminance, D50Y * luminance, D50Z * luminance);
        }
        else
        {
            return (0, 0, 0);
        }

        // LittleCMS 2.18 and later keep a* and b* and clip only L*: above 95 or below 0 is no black (0), above 50 is 50.
        // (2.17 made the black neutral.) Within 0 to 50, that is the device black's own XYZ.
        var (fx, fy, fz) = (F(xyz[0] / D50X), F(xyz[1] / D50Y), F(xyz[2] / D50Z));
        var l = 116 * fy - 16;
        if (l is >= 0 and <= 50)
            return (xyz[0], xyz[1], xyz[2]);
        if (l is < 0 or > 95)
            return (0, 0, 0);
        // L* above 50: the same a* and b* at L* 50.
        var (labA, labB) = (500 * (fx - fy), 200 * (fy - fz));
        var f = (50.0 + 16) / 116;
        return (D50X * Inverse(f + labA / 500), D50Y * Inverse(f), D50Z * Inverse(f - labB / 200));
    }

    private static double F(double t) => t > 216.0 / 24389.0 ? Math.Cbrt(t) : (24389.0 / 27.0 * t + 16) / 116;

    private static double Inverse(double f) => f > 6.0 / 29.0 ? f * f * f : (116 * f - 16) * 27.0 / 24389.0;
}
