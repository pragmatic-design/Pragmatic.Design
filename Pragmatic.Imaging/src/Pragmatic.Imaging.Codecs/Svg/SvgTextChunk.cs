namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>A run of characters inside a text element, with the element whose style it takes: the text element or a <c>tspan</c>.</summary>
internal sealed record SvgTextChunk(SvgElement Owner, string Characters);
