namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>How a LUT's output numbers, 0 to 1, stand for the connection space.</summary>
internal enum IccLutEncoding
{
    /// <summary>XYZ as u1Fixed15: 1.0 at 0x8000 of 0xFFFF.</summary>
    Xyz,

    /// <summary>The 16-bit Lab of version 2 and of every <c>lut16Type</c>: L 100 at 0xFF00, a and b 0 at 0x8000.</summary>
    LabLegacy16,

    /// <summary>The Lab of version 4 and of <c>lut8Type</c>: L 0 to 100 and a, b -128 to 127 over the whole range.</summary>
    Lab,
}
