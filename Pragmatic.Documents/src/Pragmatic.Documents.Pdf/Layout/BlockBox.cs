using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     A block's own spacing from its style, in points, as CSS lays a box out: margins outside (the top
///     and bottom ones replace the default spacing when set, and collapse with each other), a border,
///     padding inside it, a background under it all. Null margins mean the block's default spacing.
/// </summary>
internal readonly record struct BlockBox(
    double? MarginTop,
    double? MarginBottom,
    double MarginLeft,
    double MarginRight,
    double PaddingTop,
    double PaddingBottom,
    double PaddingLeft,
    double PaddingRight,
    double BorderWidth,
    BorderStyle BorderStyle,
    Paint BorderColor,
    Paint? Background)
{
    public static readonly BlockBox None = new(null, null, 0, 0, 0, 0, 0, 0, 0, BorderStyle.None, Paint.Black, null);

    public static BlockBox From(NodeStyle? style)
    {
        if (style is null)
            return None;
        var borderWidth = style.BorderWidth is { } w && w > 0 ? Units.Pt(w) : 0;
        var borderStyle = style.BorderStyle ?? (borderWidth > 0 || style.BorderColor is not null ? BorderStyle.Solid : BorderStyle.None);
        if (borderStyle != BorderStyle.None && borderWidth == 0 && style.BorderWidth is null)
            borderWidth = LayoutDefaults.TableStroke; // a border asked for by style or colour alone is one point wide
        return new BlockBox(
            Mm(style.MarginTop), Mm(style.MarginBottom), Mm(style.MarginLeft) ?? 0, Mm(style.MarginRight) ?? 0,
            Mm(style.PaddingTop) ?? 0, Mm(style.PaddingBottom) ?? 0, Mm(style.PaddingLeft) ?? 0, Mm(style.PaddingRight) ?? 0,
            borderWidth, borderStyle,
            style.BorderColor is { } color ? Paint.Parse(color) : Paint.Black,
            style.BackgroundColor is { } background ? Paint.Parse(background) : null);

        static double? Mm(double? value) => value is { } mm && double.IsFinite(mm) ? Units.Pt(mm) : null;
    }

    /// <summary>Whether anything is painted around the content: a background, or a visible border.</summary>
    public bool HasFrame => Background is not null || HasBorder;

    public bool HasBorder => BorderWidth > 0 && BorderStyle != BorderStyle.None;

    private double Border => HasBorder ? BorderWidth : 0;

    /// <summary>From the box's outer edge to the content: border and padding.</summary>
    public double Top => Border + PaddingTop;

    public double Bottom => Border + PaddingBottom;

    public double Left => Border + PaddingLeft;

    public double Right => Border + PaddingRight;
}
