using System.Globalization;
using System.Text.Json;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     The text an export writes for a value, in the form the import reads back: numbers invariantly, instants and dates as ISO 8601, an
///     enum by its member's name.
/// </summary>
public static class ExportCell
{
    /// <summary>The value as text, or <c>null</c> for no value.</summary>
    public static string? Text(object? value) => value switch
    {
        null => null,
        string s => s,
        bool b => b ? "true" : "false",
        DateTimeOffset instant => instant.ToString("O", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        Enum member => member.ToString(),
        // A custom field's value (#1135), as its JSON holds it: a string as itself, any other value as its JSON text.
        JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
        JsonElement element => element.GetRawText(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}
