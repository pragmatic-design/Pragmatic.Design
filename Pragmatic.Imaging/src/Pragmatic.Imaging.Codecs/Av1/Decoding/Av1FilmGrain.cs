namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The film grain parameters of a frame (section 5.9.30), as libaom's <c>aom_film_grain_t</c> holds them.</summary>
internal sealed class Av1FilmGrain
{
    public bool ApplyGrain { get; set; }
    public int RandomSeed { get; set; }
    public bool UpdateParameters { get; set; }
    public int YPoints { get; set; }
    public int[,] ScalingPointsY { get; } = new int[14, 2];
    public bool ChromaScalingFromLuma { get; set; }
    public int CbPoints { get; set; }
    public int[,] ScalingPointsCb { get; } = new int[10, 2];
    public int CrPoints { get; set; }
    public int[,] ScalingPointsCr { get; } = new int[10, 2];
    public int ScalingShift { get; set; }
    public int ArCoeffLag { get; set; }
    public int[] ArCoeffsY { get; } = new int[24];
    public int[] ArCoeffsCb { get; } = new int[25];
    public int[] ArCoeffsCr { get; } = new int[25];
    public int ArCoeffShift { get; set; }
    public int GrainScaleShift { get; set; }
    public int CbMult { get; set; }
    public int CbLumaMult { get; set; }
    public int CbOffset { get; set; }
    public int CrMult { get; set; }
    public int CrLumaMult { get; set; }
    public int CrOffset { get; set; }
    public bool OverlapFlag { get; set; }
    public bool ClipToRestrictedRange { get; set; }
}
