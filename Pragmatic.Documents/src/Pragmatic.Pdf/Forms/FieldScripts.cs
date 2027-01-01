using System.Globalization;
using System.Text;
using System.Text.Unicode;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     The scripts of field actions, read as text and never run: a JavaScript action's text decoded, and the calls to Acrobat's
///     <c>AForm</c> functions this library acts on recognised when a script is that one call and nothing else, with literal
///     arguments. A script that does more is listed and not interpreted.
/// </summary>
internal static class FieldScripts
{
    /// <summary>
    ///     A script's text: a text string as ISO 32000 reads it, except that bytes with no byte order mark that are valid UTF-8
    ///     with characters beyond ASCII are read as UTF-8, as producers that write scripts in UTF-8 (MuPDF among them) mean them.
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        var bom = bytes.Length >= 2 && ((bytes[0] == 0xFE && bytes[1] == 0xFF) || (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF));
        return !bom && bytes.ContainsAnyInRange((byte)0x80, (byte)0xFF) && Utf8.IsValid(bytes)
            ? Encoding.UTF8.GetString(bytes)
            : PdfTextString.Decode(bytes);
    }

    /// <summary>The format a format action's script asks for; null when it is not one call this library recognises.</summary>
    public static PdfFieldFormat? Format(string? script)
    {
        if (!TryCall(script, out var name, out var args))
            return null;
        switch (name)
        {
            case "AFNumber_Format" when args.Count == 6 && Int(args[0]) is { } decimals && Separators(args[1]) is { } separators
                                        && Int(args[2]) is >= 0 and <= 3 && args[4] is string currency && args[5] is bool first:
                return new PdfFieldFormat
                {
                    Kind = PdfFieldFormatKind.Number, Decimals = decimals, Separators = separators, Negative = (PdfNegativeStyle)Int(args[2])!.Value,
                    Currency = currency, CurrencyFirst = first, Script = script!.Trim(),
                };
            case "AFPercent_Format" when args.Count is 2 or 3 && Int(args[0]) is { } decimals && Separators(args[1]) is { } separators
                                         && (args.Count == 2 || args[2] is bool):
                return new PdfFieldFormat
                {
                    Kind = PdfFieldFormatKind.Percent, Decimals = decimals, Separators = separators,
                    PercentFirst = args.Count == 3 && (bool)args[2], Script = script!.Trim(),
                };
            case "AFDate_FormatEx" when args is [string pattern] && FieldFormatter.DotNetPattern(pattern) is not null:
                return new PdfFieldFormat { Kind = PdfFieldFormatKind.Date, DatePattern = pattern, Script = script!.Trim() };
            default:
                return null;
        }
    }

    /// <summary>The bounds a validation action's <c>AFRange_Validate</c> sets, each null when it sets none.</summary>
    public static (double? Minimum, double? Maximum) Range(string? script)
    {
        if (!TryCall(script, out var name, out var args) || name != "AFRange_Validate" || args.Count != 4
            || args[0] is not bool hasMinimum || args[1] is not double minimum || args[2] is not bool hasMaximum || args[3] is not double maximum)
            return (null, null);
        return (hasMinimum ? minimum : null, hasMaximum ? maximum : null);
    }

    private static int? Int(object argument) => argument is double d && d == Math.Floor(d) && d is >= 0 and <= 20 ? (int)d : null;

    private static PdfNumberSeparators? Separators(object argument) => Int(argument) is >= 0 and <= 3 and var style ? (PdfNumberSeparators)style : null;

    /// <summary>Whether the script is <c>name(arguments)</c>, an optional semicolon and nothing else; the arguments as numbers, booleans and strings.</summary>
    private static bool TryCall(string? script, out string name, out List<object> args)
    {
        name = "";
        args = [];
        if (script is null)
            return false;
        var s = script.AsSpan().Trim();
        if (s.EndsWith(";"))
            s = s[..^1].TrimEnd();
        var open = s.IndexOf('(');
        if (open <= 0 || !s.EndsWith(")"))
            return false;
        name = s[..open].Trim().ToString();
        foreach (var c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '_')
                return false;
        }

        var body = s[(open + 1)..^1];
        var i = 0;
        while (true)
        {
            while (i < body.Length && char.IsWhiteSpace(body[i]))
                i++;
            if (i == body.Length)
                return args.Count == 0; // "()" has none; "(a,)" lacks one
            if (!TryArgument(body, ref i, out var argument))
                return false;
            args.Add(argument);
            while (i < body.Length && char.IsWhiteSpace(body[i]))
                i++;
            if (i == body.Length)
                return true;
            if (body[i] != ',')
                return false;
            i++;
        }
    }

    private static bool TryArgument(ReadOnlySpan<char> body, ref int i, out object argument)
    {
        argument = "";
        var c = body[i];
        if (c is '"' or '\'')
        {
            var text = new StringBuilder();
            for (i++; i < body.Length && body[i] != c; i++)
            {
                if (body[i] != '\\')
                {
                    text.Append(body[i]);
                    continue;
                }

                if (++i == body.Length)
                    return false;
                switch (body[i])
                {
                    case 'n': text.Append('\n'); break;
                    case 't': text.Append('\t'); break;
                    case 'u' when i + 4 < body.Length && ushort.TryParse(body.Slice(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code):
                        text.Append((char)code);
                        i += 4;
                        break;
                    default: text.Append(body[i]); break;
                }
            }

            if (i == body.Length)
                return false;
            i++;
            argument = text.ToString();
            return true;
        }

        var start = i;
        while (i < body.Length && body[i] != ',' && !char.IsWhiteSpace(body[i]))
            i++;
        var token = body[start..i];
        if (token is "true" or "false")
        {
            argument = token is "true";
            return true;
        }

        if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number))
        {
            argument = number;
            return true;
        }

        return false;
    }
}
