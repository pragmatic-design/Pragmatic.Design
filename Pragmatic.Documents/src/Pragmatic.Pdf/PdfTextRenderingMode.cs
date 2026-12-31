namespace Pragmatic.Pdf;

/// <summary>How a character's glyph is painted (ISO 32000-1 §9.3.6, the <c>Tr</c> operator).</summary>
public enum PdfTextRenderingMode
{
    /// <summary>Filled: ordinary text.</summary>
    Fill = 0,

    /// <summary>Stroked: outlined text.</summary>
    Stroke = 1,

    /// <summary>Filled, then stroked.</summary>
    FillStroke = 2,

    /// <summary>Not painted: the text layer an OCR tool lays over a scanned image.</summary>
    Invisible = 3,

    /// <summary>Filled, and added to the clipping path.</summary>
    FillClip = 4,

    /// <summary>Stroked, and added to the clipping path.</summary>
    StrokeClip = 5,

    /// <summary>Filled, stroked, and added to the clipping path.</summary>
    FillStrokeClip = 6,

    /// <summary>Not painted, only added to the clipping path.</summary>
    Clip = 7,
}
