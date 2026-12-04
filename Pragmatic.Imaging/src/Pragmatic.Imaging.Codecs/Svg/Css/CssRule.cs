namespace Pragmatic.Imaging.Codecs.Svg.Css;

/// <summary>One selector and the declarations of its block, with its place in the document's rules for ties of specificity.</summary>
internal sealed record CssRule(CssSelector Selector, List<CssDeclaration> Declarations, int Order);
