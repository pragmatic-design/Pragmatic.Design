namespace Pragmatic.Pdf.Extraction;

/// <summary>Where <see cref="ContentTextCollector" /> sends each piece of text, in content order.</summary>
internal interface ITextSink
{
    void Add(in PositionedText piece);
}
