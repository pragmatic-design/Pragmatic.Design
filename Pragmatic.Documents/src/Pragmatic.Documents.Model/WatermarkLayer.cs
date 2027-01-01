namespace Pragmatic.Documents.Model;

/// <summary>Whether a <see cref="Watermark" /> is painted under the page's content or over it.</summary>
public enum WatermarkLayer
{
    /// <summary>Under the content, as a background: text drawn later covers it.</summary>
    BehindContent,

    /// <summary>Over the content, as a stamp.</summary>
    OverContent,
}
