// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The film grain parameters of a key frame: libaom's <c>read_film_grain_params</c>.</summary>
internal static partial class Av1FrameHeaderReader
{
    private static void ReadFilmGrain(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FilmGrain grain)
    {
        grain.ApplyGrain = bits.Flag();
        if (!grain.ApplyGrain)
            return;
        grain.RandomSeed = bits.Literal(16);
        grain.UpdateParameters = true;

        grain.YPoints = bits.Literal(4);
        if (grain.YPoints > 14)
            throw new ImageDecodeException("An AV1 film grain luma scaling function has more than 14 points.");
        ReadScalingPoints(ref bits, grain.ScalingPointsY, grain.YPoints);

        grain.ChromaScalingFromLuma = !sequence.Monochrome && bits.Flag();
        var subsampled420 = sequence.SubsamplingX == 1 && sequence.SubsamplingY == 1;
        if (!sequence.Monochrome && !grain.ChromaScalingFromLuma && !(subsampled420 && grain.YPoints == 0))
        {
            grain.CbPoints = bits.Literal(4);
            if (grain.CbPoints > 10)
                throw new ImageDecodeException("An AV1 film grain cb scaling function has more than 10 points.");
            ReadScalingPoints(ref bits, grain.ScalingPointsCb, grain.CbPoints);
            grain.CrPoints = bits.Literal(4);
            if (grain.CrPoints > 10)
                throw new ImageDecodeException("An AV1 film grain cr scaling function has more than 10 points.");
            ReadScalingPoints(ref bits, grain.ScalingPointsCr, grain.CrPoints);
            if (subsampled420 && (grain.CbPoints == 0) != (grain.CrPoints == 0))
                throw new ImageDecodeException("4:2:0 AV1 film grain applies to both chroma planes or neither.");
        }

        grain.ScalingShift = bits.Literal(2) + 8;
        grain.ArCoeffLag = bits.Literal(2);
        var lumaPositions = 2 * grain.ArCoeffLag * (grain.ArCoeffLag + 1);
        var chromaPositions = lumaPositions + (grain.YPoints > 0 ? 1 : 0);
        if (grain.YPoints > 0)
            ReadArCoefficients(ref bits, grain.ArCoeffsY, lumaPositions);
        if (grain.CbPoints > 0 || grain.ChromaScalingFromLuma)
            ReadArCoefficients(ref bits, grain.ArCoeffsCb, chromaPositions);
        if (grain.CrPoints > 0 || grain.ChromaScalingFromLuma)
            ReadArCoefficients(ref bits, grain.ArCoeffsCr, chromaPositions);
        grain.ArCoeffShift = bits.Literal(2) + 6;
        grain.GrainScaleShift = bits.Literal(2);
        if (grain.CbPoints > 0)
        {
            grain.CbMult = bits.Literal(8);
            grain.CbLumaMult = bits.Literal(8);
            grain.CbOffset = bits.Literal(9);
        }

        if (grain.CrPoints > 0)
        {
            grain.CrMult = bits.Literal(8);
            grain.CrLumaMult = bits.Literal(8);
            grain.CrOffset = bits.Literal(9);
        }

        grain.OverlapFlag = bits.Flag();
        grain.ClipToRestrictedRange = bits.Flag();
    }

    private static void ReadScalingPoints(ref Av1HeaderBits bits, int[,] points, int count)
    {
        for (var i = 0; i < count; i++)
        {
            points[i, 0] = bits.Literal(8);
            if (i > 0 && points[i - 1, 0] >= points[i, 0])
                throw new ImageDecodeException("AV1 film grain scaling points do not increase.");
            points[i, 1] = bits.Literal(8);
        }
    }

    private static void ReadArCoefficients(ref Av1HeaderBits bits, int[] coefficients, int count)
    {
        for (var i = 0; i < count; i++)
            coefficients[i] = bits.Literal(8) - 128;
    }
}
