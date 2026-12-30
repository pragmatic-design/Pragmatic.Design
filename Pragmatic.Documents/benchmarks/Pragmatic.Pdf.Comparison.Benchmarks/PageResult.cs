namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>One page of the corpus: its SSIM against MuPDF's drawing and the time it took, or why it was not drawn.</summary>
internal sealed record PageResult(string File, int Page, double Ssim, TimeSpan Time, string? Failure)
{
    public static PageResult Failed(string file, int page, string failure) => new(file, page, double.NaN, TimeSpan.Zero, failure);
}
