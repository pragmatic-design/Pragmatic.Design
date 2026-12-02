namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Where the samples of a reduced image sit on one axis of the image it was reduced from (#1086): the reduced image's edge coordinate
///     <c>r</c> is the source's <c>Scale · r + Offset</c>, and the source is <see cref="Length" /> samples long. A resize places its
///     destination over the source's length, not the reduced image's, which an odd side halved, or a JPEG decoded at a DCT reduction, rounds
///     up: measured on its own length, the content moved towards the far edge by up to half a sample of the source on every reduction.
/// </summary>
/// <param name="Length">How many samples the source has on this axis.</param>
/// <param name="Scale">How many source samples one reduced sample spans.</param>
/// <param name="Offset">Where the reduced image's first edge is, in source samples.</param>
internal readonly record struct AxisGeometry(int Length, double Scale, double Offset)
{
    /// <summary>An axis resized as it is.</summary>
    public static AxisGeometry Of(int length) => new(length, 1, 0);

    /// <summary>
    ///     An axis of <paramref name="length" /> source samples decoded at one sample in <paramref name="reduction" />: a JPEG's DCT
    ///     reduction, whose samples start at the source's first edge.
    /// </summary>
    public static AxisGeometry Reduced(int length, int reduction) => new(length, reduction, 0);

    /// <summary>
    ///     This axis after a halving of its <paramref name="reducedLength" /> samples. An even length is halved in pairs, which start at the
    ///     first edge. An odd one is halved by a tent centred on the even samples (<see cref="BoxReduce" />), so its first sample's edge is
    ///     half a reduced sample before the first edge, and its last one's as far past the other: symmetric, so a mirror commutes with it.
    /// </summary>
    public AxisGeometry Halved(int reducedLength) =>
        reducedLength % 2 == 0 ? this with { Scale = Scale * 2 } : new AxisGeometry(Length, Scale * 2, Offset - 0.5 * Scale);

    /// <summary>
    ///     This axis after the reduced image's <paramref name="reducedLength" /> samples are mirrored, as the source is: what a reduction
    ///     rounded up past the far edge is now past the first.
    /// </summary>
    public AxisGeometry Mirrored(int reducedLength) => this with { Offset = Length - Scale * reducedLength - Offset };
}
