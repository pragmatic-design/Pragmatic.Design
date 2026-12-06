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
///             saturation intent; for a printer's CMYK profile in the relative intent, the black of a perceptual round trip
///             through its <c>B2A0</c> and back, which stops at its ink limit; and otherwise the device's black through the
///             profile with the intent.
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

        // A printer's CMYK profile in the relative intent: the black a perceptual round trip gives, which discounts the
        // profile's ink limit.
        if (intent == IccRenderingIntent.RelativeColorimetric && profile.DeviceClass == "prtr" && profile.ColorSpace == "CMYK")
            return PerceptualBlack(profile);

        return DarkerColorant(profile, intent);
    }

    // BlackPointUsingPerceptualBlack: Lab 0 through the profile's B2A0 to inks, the inks back through its relative table
    // (A2B1, or A2B0), L* kept at most 50 and a* and b* made zero. LittleCMS runs it as a floating-point transform, whose
    // 16-bit stages work on words. Zero when the profile has no A2B0, which LittleCMS asks for (cmsIsIntentSupported with the
    // perceptual intent, as input), or no B2A0, without which the round trip cannot be built.
    //
    // The transform links a Lab profile to this one in the perceptual intent, and LittleCMS forces black-point compensation
    // on a version 4 profile in that intent (_cmsLinkProfiles): the Lab profile's black, zero, goes to this one's perceptual
    // black, ICC's reference black. So a version 4 profile's B2A0 is asked for that black, L* 3.1, not for Lab 0.
    private static (double X, double Y, double Z) PerceptualBlack(IccProfile profile)
    {
        if (!profile.HasTableOf(IccRenderingIntent.Perceptual) || profile.PerceptualPcsToDevice() is not { } toDevice)
            return (0, 0, 0);
        Span<float> inks = stackalloc float[4];
        if (profile.MajorVersion >= 4)
        {
            var (fx, fy, fz) = (F(PerceptualBlackX / D50X), F(PerceptualBlackY / D50Y), F(PerceptualBlackZ / D50Z));
            toDevice.Evaluate(116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz), inks);
        }
        else
        {
            toDevice.Evaluate(0, 0, 0, inks);
        }

        Span<double> xyz = stackalloc double[3];
        profile.DeviceToPcs!.Evaluate(inks[0], inks[1], inks[2], inks[3], xyz, onWords: true);

        var l = Math.Min(116 * F(xyz[1] / D50Y) - 16, 50);
        var luminance = Inverse((l + 16) / 116);
        return (D50X * luminance, D50Y * luminance, D50Z * luminance);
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
