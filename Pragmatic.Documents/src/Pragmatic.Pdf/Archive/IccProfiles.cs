namespace Pragmatic.Pdf.Archive;

/// <summary>What the header of an ICC profile (ICC.1 §7.2) says about the device it describes.</summary>
internal static class IccProfiles
{
    /// <summary>
    ///     Whether the profile describes a CMYK output device: <c>acsp</c> at byte 36, the output class <c>prtr</c> at byte 12,
    ///     and the colour space <c>CMYK</c> at byte 16. What a PDF/X output intent needs.
    /// </summary>
    public static bool IsCmykOutput(ReadOnlySpan<byte> profile)
        => profile.Length >= 128
           && profile.Slice(36, 4).SequenceEqual("acsp"u8)
           && profile.Slice(12, 4).SequenceEqual("prtr"u8)
           && profile.Slice(16, 4).SequenceEqual("CMYK"u8);
}
