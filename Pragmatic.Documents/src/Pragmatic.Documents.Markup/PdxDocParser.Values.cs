using System.Xml.Linq;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templating;

namespace Pragmatic.Documents.Markup;

/// <summary>Reading attribute values: strings, numbers, flags, and the enumerations the markup names.</summary>
public static partial class PdxDocParser
{
    private static TemplateDirectives? ParseDirectives(XElement el)
    {
        var ifExpr = Attr(el, "if");
        var forExpr = Attr(el, "for");
        if (ifExpr is null && forExpr is null) return null;
        return new TemplateDirectives { If = ifExpr, For = forExpr };
    }

    private static string? Attr(XElement el, string name) => el.Attribute(name)?.Value;

    private static int IntAttr(XElement el, string name, int defaultValue)
        => int.TryParse(el.Attribute(name)?.Value, out var v) ? v : defaultValue;

    private static double? DoubleAttr(XElement el, string name)
        => double.TryParse(el.Attribute(name)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    private static bool BoolAttr(XElement el, string name, bool defaultValue)
        => el.Attribute(name)?.Value?.ToLowerInvariant() switch
        {
            "true" or "1" => true,
            "false" or "0" => false,
            _ => defaultValue
        };

    private static PageSize ParsePageSize(string? value) => value?.ToUpperInvariant() switch
    {
        "A3" => PageSize.A3,
        "A5" => PageSize.A5,
        "LETTER" => PageSize.Letter,
        "LEGAL" => PageSize.Legal,
        _ => PageSize.A4
    };

    private static PageOrientation ParseOrientation(string? value) => value?.ToLowerInvariant() switch
    {
        "landscape" => PageOrientation.Landscape,
        _ => PageOrientation.Portrait
    };

    private static Margins ParseMargins(string? value)
    {
        if (value is null) return Margins.Default;
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            1 when double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var u)
                => new Margins { Top = u, Right = u, Bottom = u, Left = u },
            2 when double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var v) &&
                   double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var h)
                => new Margins { Top = v, Right = h, Bottom = v, Left = h },
            4 when double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var t) &&
                   double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var r) &&
                   double.TryParse(parts[2], System.Globalization.CultureInfo.InvariantCulture, out var b) &&
                   double.TryParse(parts[3], System.Globalization.CultureInfo.InvariantCulture, out var l)
                => new Margins { Top = t, Right = r, Bottom = b, Left = l },
            _ => Margins.Default
        };
    }

    private static TextAlign? ParseTextAlign(string? value) => value?.ToLowerInvariant() switch
    {
        "center" => TextAlign.Center,
        "right" => TextAlign.Right,
        "justify" => TextAlign.Justify,
        "left" => TextAlign.Left,
        _ => null
    };

    private static BarcodeType ParseBarcodeType(string? value) => value?.ToLowerInvariant() switch
    {
        "code128" => BarcodeType.Code128,
        "code39" => BarcodeType.Code39,
        "ean13" => BarcodeType.Ean13,
        "ean8" => BarcodeType.Ean8,
        _ => BarcodeType.QrCode
    };
}
