namespace Pragmatic.Pdf;

/// <summary>A page of an opened file, as its page tree describes it: its boxes and its rotation, inherited ones included.</summary>
public sealed record PdfPageInfo
{
    /// <summary>The page's number, from 1.</summary>
    public required int Number { get; init; }

    /// <summary>The media box: the page's full extent. US Letter when the file names none, as readers assume.</summary>
    public required PdfRectangle MediaBox { get; init; }

    /// <summary>The crop box: the region shown and printed. The media box when the file names none; never outside it.</summary>
    public required PdfRectangle CropBox { get; init; }

    /// <summary>How far the page is turned clockwise when shown: 0, 90, 180 or 270.</summary>
    public required int Rotation { get; init; }
}
