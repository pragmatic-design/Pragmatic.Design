namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     The conditional attributes: an element is drawn only when each it carries holds. <c>systemLanguage</c> holds when
///     one of its languages is English, the renderer's language; <c>requiredExtensions</c> never holds, since no extension
///     is supported and an empty list is false; <c>requiredFeatures</c> always holds, as SVG 2 says.
/// </summary>
internal static class SvgConditions
{
    public static bool Pass(SvgElement element)
    {
        if (element.Attribute("requiredExtensions") is not null)
            return false;
        if (element.Attribute("systemLanguage") is not { } languages)
            return true;
        foreach (var language in languages.Split(','))
        {
            var tag = language.Trim();
            if (tag.Equals("en", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("en-", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
