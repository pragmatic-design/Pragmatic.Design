using System.Globalization;
using System.Text.Json;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     The readers of a filter's JSON value (<see cref="ReportParse{T}" />), one per type a reportable member's read is typed to. The generated
///     catalog names the one its member needs.
/// </summary>
public static class ReportValues
{
    /// <summary>A string.</summary>
    public static bool Text(JsonElement element, out string? value)
    {
        value = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
        return value is not null;
    }

    /// <summary>An integer, written as a JSON number.</summary>
    public static bool Integer(JsonElement element, out long? value)
    {
        value = element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var number) ? number : null;
        return value is not null;
    }

    /// <summary>A number, written as a JSON number.</summary>
    public static bool Decimal(JsonElement element, out decimal? value)
    {
        value = element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out var number) ? number : null;
        return value is not null;
    }

    /// <summary>A boolean.</summary>
    public static bool Boolean(JsonElement element, out bool? value)
    {
        value = element.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
        return value is not null;
    }

    /// <summary>A <c>Guid</c>, written as a string.</summary>
    public static bool Identifier(JsonElement element, out Guid? value)
    {
        value = element.ValueKind == JsonValueKind.String && element.TryGetGuid(out var id) ? id : null;
        return value is not null;
    }

    /// <summary>A date and time, written as an ISO 8601 string.</summary>
    public static bool DateTime(JsonElement element, out DateTime? value)
    {
        value = element.ValueKind == JsonValueKind.String && element.TryGetDateTime(out var instant) ? instant : null;
        return value is not null;
    }

    /// <summary>A date and time with its offset, written as an ISO 8601 string.</summary>
    public static bool DateTimeOffset(JsonElement element, out DateTimeOffset? value)
    {
        value = element.ValueKind == JsonValueKind.String && element.TryGetDateTimeOffset(out var instant) ? instant : null;
        return value is not null;
    }

    /// <summary>A date, written as <c>yyyy-MM-dd</c>.</summary>
    public static bool DateOnly(JsonElement element, out DateOnly? value)
    {
        value = element.ValueKind == JsonValueKind.String
                && System.DateOnly.TryParseExact(element.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;
        return value is not null;
    }

    /// <summary>An enum, written by its name (case ignored) or its number; read as its number, which is what the database holds.</summary>
    public static bool Enum<TEnum>(JsonElement element, out long? value) where TEnum : struct, Enum
    {
        value = null;
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var number))
            value = number;
        else if (element.ValueKind == JsonValueKind.String && System.Enum.TryParse<TEnum>(element.GetString(), true, out var named)
                                                          && System.Enum.IsDefined(named))
            value = Convert.ToInt64(named, CultureInfo.InvariantCulture);
        return value is not null;
    }
}
