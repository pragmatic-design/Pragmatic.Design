namespace Pragmatic.Pdf;

/// <summary>
///     The printing condition a PDF/X file is made for (ISO 15930-7): the ICC profile of the press, and the name the
///     registry gives the condition, such as <c>FOGRA39</c> or <c>GRACoL2013</c>.
/// </summary>
public sealed record PdfOutputIntent
{
    /// <summary>The output profile: an ICC profile of the CMYK output device class, its bytes as the file holds them.</summary>
    public required byte[] Profile { get; init; }

    /// <summary>The printing condition's identifier in its registry: <c>FOGRA39</c>, <c>CGATS TR 006</c>.</summary>
    public required string Identifier { get; init; }

    /// <summary>A description a person reads, such as <c>Coated FOGRA39 (ISO 12647-2:2004)</c>; the identifier when null.</summary>
    public string? Condition { get; init; }

    /// <summary>The registry the identifier is from. Default: the ICC's, <c>http://www.color.org</c>.</summary>
    public string RegistryName { get; init; } = "http://www.color.org";
}
